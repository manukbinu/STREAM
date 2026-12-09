using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>POST /internal/v1/org/republish</c>: how Identity's copy of the companies and branches is rebuilt. Administration sends every company and every branch
/// again, deleted ones included, as <c>Synced</c>. It exists only on the internal port and needs the internal key, like every internal endpoint.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class AdministrationRepublishTests(PlatformFixture platform)
{
    private const string Path = "/internal/v1/org/republish";

    private static async Task<HttpResponseMessage> PostAsync(PlatformFixture platform, int? port, string? key)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Path);
        if (port is { } localPort)
        {
            request.Headers.Add(LocalPortStartupFilter.HeaderName, localPort.ToString(CultureInfo.InvariantCulture));
        }

        if (key is not null)
        {
            request.Headers.Add("X-Internal-Api-Key", key);
        }

        return await client.SendAsync(request, Ct);
    }

    private static string CompanyUrl(JsonElement company) => $"/api/v1/administration/companies/{company.Id().ToString(CultureInfo.InvariantCulture)}";

    // --- who may ask -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task On_the_public_port_the_endpoint_does_not_exist()
    {
        using var withKey = await PostAsync(platform, port: 7102, ServiceFactory<AdministrationApi>.InternalKey);
        using var withoutKey = await PostAsync(platform, port: 7102, key: null);

        withKey.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        withoutKey.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a-key-that-is-not-the-internal-one-0123456789")]
    public async Task On_the_internal_port_it_needs_the_internal_key(string? key)
    {
        using var response = await PostAsync(platform, port: 7202, key);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_signed_in_person_with_every_permission_still_cannot_reach_it_through_the_public_api()
    {
        var admin = await AdminPerson.ManagerAsync(platform);
        admin.UseEveryCompany();

        using var response = await admin.PostAsync("/internal/v1/org/republish");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound, "it is not on the public port, whatever a person may do");
    }

    // --- what it does ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_company_and_branch_is_sent_again_as_synced_deleted_ones_too_and_nobody_is_given_anything()
    {
        var admin = await AdminPerson.ManagerAsync(platform);
        var live = await admin.MakeCompanyAsync(name: "Live Company");
        var gone = await admin.MakeCompanyAsync(name: "Deleted Company", active: false);
        admin.UseCompany(live.Id());
        var liveBranch = await admin.MakeBranchAsync(live.Id(), name: "Live Branch");
        var goneBranch = await admin.MakeBranchAsync(live.Id(), name: "Deleted Branch");
        (await admin.DeleteAsync(CompanyUrl(gone))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.DeleteAsync($"/api/v1/administration/branches/{goneBranch.Id()}", live.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await platform.FlushOutboxesAsync();
        var received = platform.OrgEvents.Events.Count;
        long[] mine = [live.Id(), gone.Id(), liveBranch.Id(), goneBranch.Id()];
        var before = await SignatureOfAsync(mine);

        using var response = await PostAsync(platform, port: 7202, ServiceFactory<AdministrationApi>.InternalKey);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var answer = await response.ReadJsonAsync();
        answer.PropertyNames().ShouldBe(["companies", "branches"], ignoreOrder: true);
        answer.GetProperty("companies").GetInt32().ShouldBeGreaterThanOrEqualTo(2);
        answer.GetProperty("branches").GetInt32().ShouldBeGreaterThanOrEqualTo(2);

        await platform.FlushOutboxesAsync();

        // (Whatever else was waiting in the outbox at the same moment, from some other run of the tests against this database, is not what is being counted.)
        var sent = platform.OrgEvents.Events.Skip(received).Where(evt => evt.StringProperty("change") == "Synced").ToList();

        sent.Count.ShouldBe(answer.GetProperty("companies").GetInt32() + answer.GetProperty("branches").GetInt32(), "one event for every company and every branch");
        platform.OrgEvents.Events.Skip(received).Where(evt => mine.Contains(evt.GetProperty("id").GetInt64())).ShouldAllBe(evt => evt.StringProperty("change") == "Synced", "a rebuild is never a creation: only a creation gives anyone access");
        sent.Select(evt => evt.StringProperty("eventId")).Distinct().Count().ShouldBe(sent.Count);
        sent.ShouldAllBe(evt => evt.GetProperty("changedBy").GetInt64() == 1, "a service call has no person: the system identity");

        JsonElement Of(string entity, JsonElement record) => sent.Single(evt => evt.StringProperty("entity") == entity && evt.GetProperty("id").GetInt64() == record.Id());

        var liveEvent = Of("company", live);
        liveEvent.StringProperty("name").ShouldBe("Live Company");
        liveEvent.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        liveEvent.GetProperty("companyId").GetInt64().ShouldBe(live.Id());

        var goneEvent = Of("company", gone);
        goneEvent.GetProperty("isDeleted").GetBoolean().ShouldBeTrue("a deleted company is sent too, so the copy hides it and can bring it back");
        goneEvent.GetProperty("isActive").GetBoolean().ShouldBeFalse();

        var branchEvent = Of("branch", liveBranch);
        branchEvent.GetProperty("companyId").GetInt64().ShouldBe(live.Id());
        branchEvent.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();

        var goneBranchEvent = Of("branch", goneBranch);
        goneBranchEvent.GetProperty("isDeleted").GetBoolean().ShouldBeTrue();
        goneBranchEvent.GetProperty("companyId").GetInt64().ShouldBe(live.Id());

        // It is a message about the state of things, not a change to them: no row moved, and the log heard nothing of it.
        (await SignatureOfAsync(mine)).ShouldBe(before);
        (await AdminLog.OfRecordAsync("Company", live.Id())).Select(entry => entry.Type).ShouldBe(["Create"]);
        using var read = await admin.GetAsync(CompanyUrl(live));
        (await read.ReadJsonAsync()).Version().ShouldBe(live.Version());
    }

    [Fact]
    public async Task Asking_twice_sends_everything_twice_and_that_is_harmless_because_each_message_says_how_things_are()
    {
        var admin = await AdminPerson.ManagerAsync(platform);
        var company = await admin.MakeCompanyAsync(name: "Twice");
        await platform.FlushOutboxesAsync();
        var received = platform.OrgEvents.Events.Count;

        (await PostAsync(platform, 7202, ServiceFactory<AdministrationApi>.InternalKey)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await PostAsync(platform, 7202, ServiceFactory<AdministrationApi>.InternalKey)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        var mine = platform.OrgEvents.Events.Skip(received).Where(evt => evt.GetProperty("id").GetInt64() == company.Id()).ToList();
        mine.Count.ShouldBe(2);
        mine.Select(evt => evt.StringProperty("eventId")).Distinct().Count().ShouldBe(2, "two messages, each with an id of its own");
        mine.Select(evt => DateTimeOffset.Parse(evt.StringProperty("occurredAt")!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)).Distinct().Count().ShouldBe(2, "the second is newer, so it is the one that counts");
    }

    /// <summary>Everything that would show that a row had been written: the version of each of these companies and branches, and when each was last modified.</summary>
    private static async Task<string> SignatureOfAsync(long[] ids)
    {
        var rows = await AdminDb.RowsAsync(
            """
            SELECT coalesce(string_agg(kind || ':' || id || ':' || xmin::text || ':' || coalesce(modified_at::text, ''), ',' ORDER BY kind, id), '')
            FROM (
                SELECT 'company' AS kind, id, xmin, modified_at FROM administration.companies WHERE id = ANY(@ids)
                UNION ALL
                SELECT 'branch', id, xmin, modified_at FROM administration.branches WHERE id = ANY(@ids)
            ) AS rows
            """,
            ("ids", ids));
        return rows[0][0];
    }
}
