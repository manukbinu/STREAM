using System.Globalization;
using System.Text.Json;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Organization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The copy of the financial calendar for future services (the kit and the transport: no service stores the copy yet). Every change of a financial year or period is written to the
/// outbox in the same save as the change, as an <c>OrgChangedEvent</c>, but only to the destinations that subscribe to that kind of record. Identity, which keeps a copy of
/// companies and branches only, does not: it is never sent a year or a period. A destination is made to subscribe here by naming the records it wants in its configuration.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialOrgEventsTests(PlatformFixture platform)
{
    private const string Subscriber = "calendar-copy-test";

    private static readonly string[] YearFields =
        ["eventId", "occurredAt", "entity", "change", "id", "companyId", "code", "name", "isActive", "isDeleted", "changedBy", "startDate", "endDate", "status"];

    private static readonly string[] PeriodFields = [.. YearFields, "sequenceNumber", "financialYearId"];

    /// <summary>Runs a test with a destination that subscribes to the records named, as a service that keeps a copy of the periods would be configured, and takes it away afterwards.</summary>
    private async Task WithSubscriberAsync(string[] entities, Func<Task> test)
    {
        var options = platform.Administration.Services.GetRequiredService<IOptions<OutboxOptions>>().Value;
        options.Destinations[Subscriber] = new OutboxDestinationOptions
        {
            BaseUrl = "http://localhost:7399",
            Path = "/internal/v1/org-replica",
            ApiKey = ServiceFactory<AdministrationApi>.InternalKey,
            Entities = entities,
        };

        try
        {
            await test();
        }
        finally
        {
            // Before anything delivers: a destination nobody answers for must not be left configured, and what it was queued is of no use to anyone.
            options.Destinations.Remove(Subscriber);
            await AdminDb.ExecuteAsync("DELETE FROM administration.outbox_messages WHERE destination = @destination", ("destination", Subscriber));
        }
    }

    private static async Task<List<JsonElement>> QueuedForAsync(string destination, string entity, long id)
    {
        var rows = await AdminDb.RowsAsync(
            "SELECT payload::text FROM administration.outbox_messages WHERE destination = @destination AND payload ->> 'entity' = @entity AND (payload ->> 'id')::bigint = @id ORDER BY id",
            ("destination", destination),
            ("entity", entity),
            ("id", id));

        return [.. rows.Select(row => JsonDocument.Parse(row[0]).RootElement.Clone())];
    }

    private static string[] Changes(IEnumerable<JsonElement> events) => [.. events.Select(evt => evt.StringProperty("change")!)];

    // --- Identity is not sent them -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Identitys_destination_is_never_sent_a_year_or_a_period_though_it_is_still_sent_the_company_and_the_branch()
    {
        var (admin, company) = await FinancialKit.WorkingAsync(platform);
        var branch = await admin.MakeBranchAsync(company.Id());
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), year);
        await admin.DoAsync(YearUrl(year.Id()), "close", company.Id());
        await admin.DoAsync(YearUrl(year.Id()), "lock", company.Id());
        (await admin.DeleteAsync(YearUrl((await admin.MakeYearAsync(company.Id(), 2030, "none")).Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await AdminDb.OrgEventsOfAsync("company", company.Id())).ShouldNotBeEmpty("a company is still told to Identity");
        (await AdminDb.OrgEventsOfAsync("branch", branch.Id())).ShouldNotBeEmpty("so is a branch");
        (await AdminDb.OrgEventsOfAsync("financial-year", year.Id())).ShouldBeEmpty();
        foreach (var periodId in year.PeriodIds())
        {
            (await AdminDb.OrgEventsOfAsync("financial-period", periodId)).ShouldBeEmpty();
        }

        (await AdminDb.RowsAsync(
            "SELECT count(*) FROM administration.outbox_messages WHERE destination = 'identity' AND payload ->> 'entity' IN ('financial-year', 'financial-period') AND (payload ->> 'companyId')::bigint = @company",
            ("company", company.Id())))[0][0].ShouldBe("0", "nothing about this company's calendar was queued for Identity, whatever was done to it");
        (await AdminDb.RowsAsync(
            "SELECT count(*) FROM administration.outbox_messages WHERE payload ->> 'entity' IN ('financial-year', 'financial-period') AND (payload ->> 'companyId')::bigint = @company",
            ("company", company.Id())))[0][0].ShouldBe("0", "and nobody else subscribes, so nothing was queued at all");
    }

    [Fact]
    public async Task Identity_would_refuse_a_year_or_a_period_if_it_were_sent_one_which_is_why_it_is_not()
    {
        var evt = new
        {
            eventId = Guid.NewGuid(),
            occurredAt = TimeProvider.System.GetUtcNow(),
            entity = "financial-year",
            change = "Created",
            id = TestAccounts.NewOrgId(),
            companyId = TestAccounts.NewOrgId(),
            code = "FY2026",
            name = "2026",
            isActive = true,
            isDeleted = false,
            changedBy = 1,
            startDate = "2026-01-01",
            endDate = "2026-12-31",
            status = "Draft",
        };

        using var response = await TestAccounts.PostOrgEventsAsync(platform, new { events = new object[] { evt } });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var batch = JsonSerializer.Deserialize<ActivityEventBatchResult>(await response.Content.ReadAsStringAsync(Ct), ActivityJson.Options)!;
        batch.Results.ShouldHaveSingleItem().Status.ShouldBe(ActivityEventStatus.Rejected);
        batch.Results[0].Reason.ShouldStartWith("entity must be");
    }

    // --- a destination that subscribes is -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_destination_that_subscribes_gets_one_event_for_the_year_and_one_for_each_period_made_with_it_each_with_its_days_status_and_the_year_it_belongs_to()
    {
        await WithSubscriberAsync(["financial-year", "financial-period"], async () =>
        {
            var (admin, company) = await FinancialKit.WorkingAsync(platform);

            var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");

            var yearEvent = (await QueuedForAsync(Subscriber, "financial-year", year.Id())).ShouldHaveSingleItem();
            yearEvent.PropertyNames().ShouldBe(YearFields, ignoreOrder: true);
            yearEvent.StringProperty("change").ShouldBe("Created");
            yearEvent.GetProperty("companyId").GetInt64().ShouldBe(company.Id(), "a new year is stamped with its company after the event is made, so the event is given the company it is being made in");
            yearEvent.StringProperty("code").ShouldBe(year.Text("code"));
            yearEvent.StringProperty("name").ShouldBe(year.Text("name"));
            yearEvent.StringProperty("startDate").ShouldBe("2026-01-01");
            yearEvent.StringProperty("endDate").ShouldBe("2026-12-31");
            yearEvent.StringProperty("status").ShouldBe("Draft");
            yearEvent.GetProperty("isActive").GetBoolean().ShouldBeTrue();
            yearEvent.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
            yearEvent.GetProperty("changedBy").GetInt64().ShouldBe(admin.UserId);

            foreach (var (index, periodId) in year.PeriodIds().Index())
            {
                var periodEvent = (await QueuedForAsync(Subscriber, "financial-period", periodId)).ShouldHaveSingleItem();
                periodEvent.PropertyNames().ShouldBe(PeriodFields, ignoreOrder: true);
                periodEvent.StringProperty("change").ShouldBe("Created");
                periodEvent.GetProperty("companyId").GetInt64().ShouldBe(company.Id());
                periodEvent.GetProperty("financialYearId").GetInt64().ShouldBe(year.Id());
                periodEvent.GetProperty("sequenceNumber").GetInt32().ShouldBe(index + 1);
                periodEvent.StringProperty("status").ShouldBe("Draft");
                periodEvent.StringProperty("startDate").ShouldBe(year.GetProperty("periods")[index].Text("startDate"));
                periodEvent.StringProperty("endDate").ShouldBe(year.GetProperty("periods")[index].Text("endDate"));
            }

            (await AdminDb.RowsAsync("SELECT type, status FROM administration.outbox_messages WHERE destination = @destination LIMIT 1", ("destination", Subscriber)))[0].ShouldBe(["org.changed", "0"]);
        });
    }

    [Fact]
    public async Task Each_change_of_a_status_is_an_event_with_the_status_it_has_after_it_and_the_whole_life_of_a_year_and_a_period_is_there_in_order()
    {
        await WithSubscriberAsync(["financial-year", "financial-period"], async () =>
        {
            var (admin, company) = await FinancialKit.WorkingAsync(platform);
            var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
            var first = year.PeriodIds()[0];

            await admin.DoAsync(YearUrl(year.Id()), "open", company.Id());
            await admin.DoAsync(PeriodUrl(first), "open", company.Id());
            await admin.DoAsync(PeriodUrl(first), "close", company.Id());
            await admin.DoAsync(PeriodUrl(first), "reopen", company.Id(), new { reason = "Again" });
            await admin.DoAsync(PeriodUrl(first), "close", company.Id());
            foreach (var id in year.PeriodIds().Skip(1))
            {
                await admin.DoAsync(PeriodUrl(id), "open", company.Id());
                await admin.DoAsync(PeriodUrl(id), "close", company.Id());
            }

            await admin.DoAsync(YearUrl(year.Id()), "close", company.Id());
            await admin.DoAsync(YearUrl(year.Id()), "lock", company.Id());

            var yearEvents = await QueuedForAsync(Subscriber, "financial-year", year.Id());
            Changes(yearEvents).ShouldBe(["Created", "Updated", "Updated", "Updated"]);
            yearEvents.Select(evt => evt.StringProperty("status")).ShouldBe(["Draft", "Open", "Closed", "Locked"]);

            var periodEvents = await QueuedForAsync(Subscriber, "financial-period", first);
            Changes(periodEvents).ShouldBe(["Created", "Updated", "Updated", "Updated", "Updated", "Updated"]);
            periodEvents.Select(evt => evt.StringProperty("status")).ShouldBe(["Draft", "Open", "Closed", "Open", "Closed", "Locked"], "the lock of the year reached the period, and the event of it is there");
        });
    }

    [Fact]
    public async Task Switching_deleting_and_restoring_are_events_too_and_a_save_that_changes_nothing_sends_nothing()
    {
        await WithSubscriberAsync(["financial-year", "financial-period"], async () =>
        {
            var (admin, company) = await FinancialKit.WorkingAsync(platform);
            var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
            var june = await admin.MakePeriodAsync(company.Id(), year.Id(), 6, "2026-06-01", "2026-06-30");

            await admin.DoAsync(PeriodUrl(june.Id()), "deactivate", company.Id());
            await admin.DoAsync(PeriodUrl(june.Id()), "deactivate", company.Id());
            await admin.DoAsync(PeriodUrl(june.Id()), "activate", company.Id());
            (await admin.DeleteAsync(YearUrl(year.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await admin.DeleteAsync(YearUrl(year.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            await admin.DoAsync(YearUrl(year.Id()), "restore", company.Id());

            var periodEvents = await QueuedForAsync(Subscriber, "financial-period", june.Id());
            Changes(periodEvents).ShouldBe(["Created", "Updated", "Updated", "Deleted", "Restored"], "the period went with its year, and came back with it");
            periodEvents.Select(evt => evt.GetProperty("isActive").GetBoolean()).ShouldBe([true, false, true, true, true]);
            periodEvents.Select(evt => evt.GetProperty("isDeleted").GetBoolean()).ShouldBe([false, false, false, true, false]);

            Changes(await QueuedForAsync(Subscriber, "financial-year", year.Id())).ShouldBe(["Created", "Deleted", "Restored"]);
        });
    }

    [Fact]
    public async Task A_destination_gets_only_the_kinds_it_named_and_is_never_told_about_a_company_it_did_not_ask_for()
    {
        await WithSubscriberAsync(["financial-period", "branch"], async () =>
        {
            var (admin, company) = await FinancialKit.WorkingAsync(platform);
            var branch = await admin.MakeBranchAsync(company.Id());
            var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");

            (await QueuedForAsync(Subscriber, "financial-year", year.Id())).ShouldBeEmpty("it did not ask for years");
            (await QueuedForAsync(Subscriber, "company", company.Id())).ShouldBeEmpty("nor for companies");
            (await QueuedForAsync(Subscriber, "branch", branch.Id())).ShouldHaveSingleItem();
            foreach (var periodId in year.PeriodIds())
            {
                (await QueuedForAsync(Subscriber, "financial-period", periodId)).ShouldHaveSingleItem();
            }
        });
    }

    [Fact]
    public async Task The_event_is_written_with_the_change_so_a_change_that_is_refused_queues_nothing()
    {
        await WithSubscriberAsync(["financial-year", "financial-period"], async () =>
        {
            var (admin, company) = await FinancialKit.WorkingAsync(platform);
            var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
            var before = (await QueuedForAsync(Subscriber, "financial-year", year.Id())).Count;
            // Everything queued for the subscriber so far, whoever it is about: the company's own first year was queued when the company was made, and other tests queue theirs.
            var all = (await AdminDb.RowsAsync("SELECT count(*) FROM administration.outbox_messages WHERE destination = @destination", ("destination", Subscriber)))[0][0];

            using var refused = await admin.PostAsync($"{YearUrl(year.Id())}/open", company: company.Id());
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, "a year with no periods cannot be opened");
            using var clash = await admin.PostAsync(Years, YearForm(2026, pattern: "monthly"), company.Id());
            clash.StatusCode.ShouldBe(HttpStatusCode.Conflict);

            (await QueuedForAsync(Subscriber, "financial-year", year.Id())).Count.ShouldBe(before);
            (await AdminDb.RowsAsync("SELECT count(*) FROM administration.outbox_messages WHERE destination = @destination", ("destination", Subscriber)))[0][0]
                .ShouldBe(all, "nothing was queued for the year that was refused either");
        });
    }
}
