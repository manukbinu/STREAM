using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Organization;
using CompanyERP.Identity.Domain.Organization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>POST /internal/v1/org-events</c>: how Identity keeps its copies of Administration's companies and branches. Posted straight to Identity's internal endpoint, as
/// Administration's outbox does: who may call it, one verdict per event, newest wins, a missing company is a 503 for the whole request, and the person who creates a company
/// or branch is given access to it.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class OrgReplicaIngestionTests(PlatformFixture platform)
{
    private static readonly DateTimeOffset Base = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private IServiceProvider Identity => platform.Identity.Services;

    private static OrgChangedEvent Company(long id, OrgChangeKind change = OrgChangeKind.Created, string? name = null, bool isActive = true, bool isDeleted = false, long changedBy = 1, DateTimeOffset? at = null, Guid? eventId = null, string? code = null) =>
        TestAccounts.CompanyEvent(id, change, code, name, isActive, isDeleted, changedBy, at, eventId);

    private static OrgChangedEvent Branch(long id, long company, OrgChangeKind change = OrgChangeKind.Created, string? name = null, bool isActive = true, bool isDeleted = false, long changedBy = 1, DateTimeOffset? at = null, Guid? eventId = null) =>
        TestAccounts.BranchEvent(id, company, change, null, name, isActive, isDeleted, changedBy, at, eventId);

    private sealed record Verdict(Guid EventId, string Status, string? Reason);

    private async Task<List<Verdict>> SendAsync(params object[] events)
    {
        using var response = await TestAccounts.PostOrgEventsAsync(platform, new { events });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var results = (await response.ReadJsonAsync()).GetProperty("results").EnumerateArray();
        return [.. results.Select(result => new Verdict(result.GetProperty("eventId").GetGuid(), result.StringProperty("status")!, result.StringProperty("reason")))];
    }

    private Task<OrgCompany?> CopyOfCompanyAsync(long id) => TestAccounts.ReadAsync(Identity, db => db.OrgCompanies.AsNoTracking().SingleOrDefaultAsync(company => company.Id == id, Ct));

    private Task<OrgBranch?> CopyOfBranchAsync(long id) => TestAccounts.ReadAsync(Identity, db => db.OrgBranches.AsNoTracking().SingleOrDefaultAsync(branch => branch.Id == id, Ct));

    private Task<List<(long Company, long? Branch)>> AccessOfAsync(long userId) =>
        TestAccounts.ReadAsync(Identity, async db => (await db.UserOrgAccess.AsNoTracking().Where(row => row.UserId == userId).OrderBy(row => row.Id).ToListAsync(Ct)).Select(row => (row.OrgCompanyId, row.OrgBranchId)).ToList());

    // --- who may call ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_endpoint_exists_only_on_the_internal_port_and_only_with_the_internal_key()
    {
        var body = new { events = Array.Empty<object>() };

        using (var publicPort = await TestAccounts.PostOrgEventsAsync(platform, body, port: "7101"))
        {
            publicPort.StatusCode.ShouldBe(HttpStatusCode.NotFound, "the public port does not have it");
        }

        using (var noKey = await TestAccounts.PostOrgEventsAsync(platform, body, withKey: false))
        {
            noKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var wrongKey = await WithKeyAsync("not-the-internal-key-at-all-0123456789", body))
        {
            wrongKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var allowed = await TestAccounts.PostOrgEventsAsync(platform, body);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await allowed.ReadJsonAsync()).GetProperty("results").GetArrayLength().ShouldBe(0);
    }

    private async Task<HttpResponseMessage> WithKeyAsync(string key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/org-events") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Test-Local-Port", "7201");
        request.Headers.Add("X-Internal-Api-Key", key);
        return await platform.Identity.CreateClient().SendAsync(request, Ct);
    }

    [Fact]
    public async Task The_gateway_has_no_route_to_it()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/org-events") { Content = JsonContent.Create(new { events = Array.Empty<object>() }) };
        request.Headers.Add("X-Internal-Api-Key", ServiceFactory<IdentityApi>.InternalKey);

        using var response = await platform.Gateway.CreateClient().SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // --- making and changing copies -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_company_that_is_new_to_identity_becomes_a_copy_with_the_sources_id_and_one_verdict_says_accepted()
    {
        var id = TestAccounts.NewOrgId();
        var evt = Company(id, name: "Acme Ltd", at: Base);

        var verdicts = await SendAsync(evt);

        verdicts.ShouldBe([new Verdict(evt.EventId, "Accepted", null)]);
        var copy = (await CopyOfCompanyAsync(id))!;
        copy.Id.ShouldBe(id, "the id is the source's, never one made here");
        copy.Code.ShouldBe($"C{id}");
        copy.Name.ShouldBe("Acme Ltd");
        copy.IsActive.ShouldBeTrue();
        copy.IsSourceDeleted.ShouldBeFalse();
        copy.SourceChangedAt.ShouldBe(Base);
        copy.IsDeleted.ShouldBeFalse();
    }

    [Fact]
    public async Task A_branch_becomes_a_copy_of_its_company_with_the_same_id()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var id = TestAccounts.NewOrgId();

        (await SendAsync(Branch(id, company, name: "Head Office", at: Base))).Single().Status.ShouldBe("Accepted");

        var copy = (await CopyOfBranchAsync(id))!;
        copy.Id.ShouldBe(id);
        copy.OrgCompanyId.ShouldBe(company);
        copy.Name.ShouldBe("Head Office");
    }

    [Fact]
    public async Task A_newer_change_replaces_the_copy_and_an_equal_or_older_one_is_a_duplicate_that_changes_nothing()
    {
        var id = TestAccounts.NewOrgId();
        await SendAsync(Company(id, name: "First", at: Base));

        var newer = await SendAsync(Company(id, OrgChangeKind.Updated, name: "Second", at: Base.AddSeconds(5)));
        var same = await SendAsync(Company(id, OrgChangeKind.Updated, name: "Same moment", at: Base.AddSeconds(5)));
        var older = await SendAsync(Company(id, OrgChangeKind.Updated, name: "Older", at: Base.AddSeconds(1)));

        newer.Single().Status.ShouldBe("Accepted");
        same.Single().Status.ShouldBe("Duplicate");
        older.Single().Status.ShouldBe("Duplicate");
        older.Single().Reason.ShouldNotBeNullOrWhiteSpace();
        (await CopyOfCompanyAsync(id))!.Name.ShouldBe("Second");
    }

    [Fact]
    public async Task The_same_event_delivered_again_is_a_duplicate_and_changes_nothing_not_even_the_version_of_anybody()
    {
        var user = await TestAccounts.CreateUserAsync(Identity);
        var id = TestAccounts.NewOrgId();
        var evt = Company(id, name: "Once", at: Base);
        await SendAsync(evt);
        var before = (await TestAccounts.SnapshotOfAsync(platform, user.Id)).GetProperty("version").GetInt64();

        var again = await SendAsync(evt);

        again.Single().Status.ShouldBe("Duplicate");
        (await TestAccounts.SnapshotOfAsync(platform, user.Id)).GetProperty("version").GetInt64().ShouldBe(before, "nothing was applied, so nothing is stale");
    }

    [Fact]
    public async Task The_same_event_twice_in_one_request_is_one_event_and_one_duplicate()
    {
        var id = TestAccounts.NewOrgId();
        var evt = Company(id, at: Base);

        var verdicts = await SendAsync(evt, evt);

        verdicts.Select(verdict => verdict.Status).ShouldBe(["Accepted", "Duplicate"]);
    }

    [Fact]
    public async Task Events_that_arrive_out_of_order_end_with_the_newest_state()
    {
        var id = TestAccounts.NewOrgId();

        await SendAsync(Company(id, OrgChangeKind.Updated, name: "Third", at: Base.AddSeconds(3)));
        var late = await SendAsync(Company(id, OrgChangeKind.Created, name: "First", at: Base.AddSeconds(1)));
        await SendAsync(Company(id, OrgChangeKind.Updated, name: "Second", at: Base.AddSeconds(2)));

        late.Single().Status.ShouldBe("Duplicate");
        (await CopyOfCompanyAsync(id))!.Name.ShouldBe("Third");
    }

    [Theory]
    [InlineData(OrgChangeKind.Created)]
    [InlineData(OrgChangeKind.Updated)]
    [InlineData(OrgChangeKind.Deleted)]
    [InlineData(OrgChangeKind.Restored)]
    [InlineData(OrgChangeKind.Synced)]
    public async Task Whatever_kind_of_change_it_was_an_event_about_a_company_identity_has_not_seen_creates_the_copy(OrgChangeKind kind)
    {
        var id = TestAccounts.NewOrgId();

        (await SendAsync(Company(id, kind, isDeleted: kind == OrgChangeKind.Deleted, at: Base))).Single().Status.ShouldBe("Accepted");

        var copy = (await CopyOfCompanyAsync(id))!;
        copy.IsSourceDeleted.ShouldBe(kind == OrgChangeKind.Deleted);
    }

    [Fact]
    public async Task A_deletion_is_kept_as_a_flag_and_a_restore_clears_it_and_switching_off_and_on_follows()
    {
        var id = TestAccounts.NewOrgId();
        await SendAsync(Company(id, at: Base));

        await SendAsync(Company(id, OrgChangeKind.Deleted, isDeleted: true, at: Base.AddSeconds(1)));
        var deleted = (await CopyOfCompanyAsync(id))!;
        deleted.IsSourceDeleted.ShouldBeTrue();
        deleted.IsDeleted.ShouldBeFalse("the copy itself is not deleted: the source deleted the company");

        await SendAsync(Company(id, OrgChangeKind.Restored, at: Base.AddSeconds(2)));
        (await CopyOfCompanyAsync(id))!.IsSourceDeleted.ShouldBeFalse();

        await SendAsync(Company(id, OrgChangeKind.Updated, isActive: false, at: Base.AddSeconds(3)));
        (await CopyOfCompanyAsync(id))!.IsActive.ShouldBeFalse();

        await SendAsync(Company(id, OrgChangeKind.Updated, isActive: true, at: Base.AddSeconds(4)));
        (await CopyOfCompanyAsync(id))!.IsUsable.ShouldBeTrue();
    }

    [Fact]
    public async Task A_resent_state_replaces_the_copy_when_it_is_newer_and_never_gives_anybody_access()
    {
        var creator = await TestAccounts.CreateUserAsync(Identity);
        var id = TestAccounts.NewOrgId();

        await SendAsync(Company(id, OrgChangeKind.Synced, name: "Rebuilt", changedBy: creator.Id, at: Base));

        (await CopyOfCompanyAsync(id))!.Name.ShouldBe("Rebuilt");
        (await AccessOfAsync(creator.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Text_around_the_code_and_name_is_trimmed()
    {
        var id = TestAccounts.NewOrgId();

        await SendAsync(Company(id, name: "  Spaced  ", code: "  SP  "));

        var copy = (await CopyOfCompanyAsync(id))!;
        copy.Name.ShouldBe("Spaced");
        copy.Code.ShouldBe("SP");
    }

    // --- branches and their companies ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_branch_whose_company_identity_does_not_have_makes_the_whole_request_a_503_that_the_sender_treats_as_an_outage()
    {
        var known = await TestAccounts.CreateCompanyAsync(platform);
        var missing = TestAccounts.NewOrgId();
        var good = Branch(TestAccounts.NewOrgId(), known, at: Base);
        var orphan = Branch(TestAccounts.NewOrgId(), missing, at: Base);

        using var response = await TestAccounts.PostOrgEventsAsync(platform, new { events = new object[] { good, orphan } });

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var problem = await response.ReadJsonAsync();
        problem.StringProperty("code").ShouldBe("org.company_copy_missing");
        problem.StringProperty("title").ShouldNotBeNullOrWhiteSpace();
        (await CopyOfBranchAsync(orphan.Id)).ShouldBeNull();
        (await CopyOfBranchAsync(good.Id)).ShouldBeNull("nothing of a request that is refused as unavailable is applied: the sender will send it all again");
    }

    [Fact]
    public async Task Once_the_company_has_arrived_the_same_request_goes_through()
    {
        var company = TestAccounts.NewOrgId();
        var branch = Branch(TestAccounts.NewOrgId(), company, at: Base);

        using (var first = await TestAccounts.PostOrgEventsAsync(platform, new { events = new object[] { branch } }))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        }

        await SendAsync(Company(company, at: Base));
        var verdicts = await SendAsync(branch);

        verdicts.Single().Status.ShouldBe("Accepted");
        (await CopyOfBranchAsync(branch.Id))!.OrgCompanyId.ShouldBe(company);
    }

    [Fact]
    public async Task A_branch_and_its_brand_new_company_can_travel_together_in_either_order_and_each_verdict_is_where_it_was_sent()
    {
        var company = TestAccounts.NewOrgId();
        var branch = Branch(TestAccounts.NewOrgId(), company, at: Base.AddSeconds(1));
        var companyEvent = Company(company, at: Base);

        var verdicts = await SendAsync(branch, companyEvent);

        verdicts.Select(verdict => verdict.EventId).ShouldBe([branch.EventId, companyEvent.EventId], "in the order they were sent");
        verdicts.ShouldAllBe(verdict => verdict.Status == "Accepted");
        (await CopyOfCompanyAsync(company)).ShouldNotBeNull();
        (await CopyOfBranchAsync(branch.Id)).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_branch_never_moves_to_another_company_and_only_that_event_is_rejected()
    {
        var first = await TestAccounts.CreateCompanyAsync(platform);
        var second = await TestAccounts.CreateCompanyAsync(platform);
        var branchId = TestAccounts.NewOrgId();
        await SendAsync(Branch(branchId, first, at: Base));
        var moved = Branch(branchId, second, OrgChangeKind.Updated, at: Base.AddSeconds(1));
        var fine = Company(TestAccounts.NewOrgId(), at: Base);

        var verdicts = await SendAsync(moved, fine);

        verdicts.Select(verdict => verdict.Status).ShouldBe(["Rejected", "Accepted"]);
        verdicts[0].Reason.ShouldBe("A branch cannot move to another company.");
        (await CopyOfBranchAsync(branchId))!.OrgCompanyId.ShouldBe(first);
    }

    [Fact]
    public async Task A_branch_switched_off_or_deleted_at_its_source_stays_a_copy_with_the_flags()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var id = TestAccounts.NewOrgId();
        await SendAsync(Branch(id, company, at: Base));

        await SendAsync(Branch(id, company, OrgChangeKind.Updated, isActive: false, at: Base.AddSeconds(1)));
        (await CopyOfBranchAsync(id))!.IsUsable.ShouldBeFalse();

        await SendAsync(Branch(id, company, OrgChangeKind.Deleted, isActive: false, isDeleted: true, at: Base.AddSeconds(2)));
        (await CopyOfBranchAsync(id))!.IsSourceDeleted.ShouldBeTrue();
    }

    // --- every event on its own ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_malformed_or_invalid_event_is_rejected_on_its_own_and_the_others_are_applied_each_verdict_in_its_place()
    {
        var good = Company(TestAccounts.NewOrgId(), at: Base);
        var alsoGood = Company(TestAccounts.NewOrgId(), at: Base);
        var noCode = Company(TestAccounts.NewOrgId(), code: " ", at: Base);
        var badKind = new { eventId = Guid.NewGuid(), occurredAt = Base, entity = "company", change = "Exploded", id = 5, companyId = 5, code = "X", name = "X", isActive = true, isDeleted = false, changedBy = 1 };
        var wrongType = new { eventId = Guid.NewGuid(), occurredAt = Base, entity = "company", change = "Created", id = "not a number", companyId = 5, code = "X", name = "X", isActive = true, isDeleted = false, changedBy = 1 };

        var verdicts = await SendAsync(good, "this is not an object", badKind, noCode, wrongType, alsoGood, 42);

        verdicts.Select(verdict => verdict.Status).ShouldBe(["Accepted", "Rejected", "Rejected", "Rejected", "Rejected", "Accepted", "Rejected"]);
        verdicts[0].EventId.ShouldBe(good.EventId);
        verdicts[1].Reason.ShouldBe("The event must be a JSON object.");
        verdicts[2].EventId.ShouldBe((Guid)badKind.eventId, "the id of a malformed event is read if it can be");
        verdicts[2].Reason!.ShouldStartWith("The event is malformed (at $.change");
        verdicts[3].Reason.ShouldBe("code is required.");
        verdicts[4].Reason!.ShouldStartWith("The event is malformed (at $.id");
        (await CopyOfCompanyAsync(good.Id)).ShouldNotBeNull();
        (await CopyOfCompanyAsync(alsoGood.Id)).ShouldNotBeNull();
        (await CopyOfCompanyAsync(noCode.Id)).ShouldBeNull("the invalid one was not applied");
    }

    [Fact]
    public async Task Each_rule_of_an_event_is_a_rejection_that_says_what_is_wrong()
    {
        var id = TestAccounts.NewOrgId();

        async Task<string?> ReasonAsync(OrgChangedEvent evt) => (await SendAsync(evt)).Single().Reason;

        (await ReasonAsync(Company(id) with { Entity = "building" })).ShouldStartWith("entity must be");
        (await ReasonAsync(Company(id) with { Change = (OrgChangeKind)42 })).ShouldBe("change is not a known kind of change.");
        (await ReasonAsync(Company(id) with { Id = 0, CompanyId = 0 })).ShouldBe("id must be a positive id.; companyId must be a positive id.");
        (await ReasonAsync(Company(id) with { CompanyId = id + 1 })).ShouldBe("For a company, companyId is its own id.");
        (await ReasonAsync(Company(id) with { Name = new string('n', 201) })).ShouldBe("name is at most 200 characters.");
        (await ReasonAsync(Company(id) with { Code = new string('c', 51) })).ShouldBe("code is at most 50 characters.");
        (await ReasonAsync(Company(id) with { ChangedBy = 0 })).ShouldBe("changedBy must be a positive id.");
        (await ReasonAsync(Company(id) with { EventId = Guid.Empty })).ShouldBe("eventId is required.");
        (await ReasonAsync(Company(id, at: TimeProvider.System.GetUtcNow().AddHours(1)))).ShouldBe("occurredAt is in the future.");
        (await CopyOfCompanyAsync(id)).ShouldBeNull();
    }

    [Fact]
    public async Task A_batch_of_more_than_five_hundred_events_is_refused_as_a_whole_with_a_400()
    {
        var events = Enumerable.Range(0, 501).Select(_ => (object)new { }).ToArray();

        using var response = await TestAccounts.PostOrgEventsAsync(platform, new { events });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("validation_failed");
    }

    [Fact]
    public async Task A_body_that_is_not_a_batch_is_a_400_not_a_500()
    {
        using var response = await TestAccounts.PostOrgEventsAsync(platform, "just text");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task What_the_sender_writes_is_what_the_receiver_reads_a_real_event_in_the_platforms_own_json()
    {
        var id = TestAccounts.NewOrgId();
        var evt = Company(id, OrgChangeKind.Updated, name: "Real", at: new DateTimeOffset(2026, 12, 9, 10, 15, 30, 123, TimeSpan.Zero));
        var json = JsonSerializer.Serialize(evt, ActivityJson.Options);

        json.ShouldContain("\"change\":\"Updated\"", Case.Sensitive);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/org-events") { Content = new StringContent($"{{\"events\":[{json}]}}", System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Test-Local-Port", "7201");
        request.Headers.Add("X-Internal-Api-Key", ServiceFactory<IdentityApi>.InternalKey);
        using var response = await platform.Identity.CreateClient().SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await CopyOfCompanyAsync(id))!.SourceChangedAt.ShouldBe(new DateTimeOffset(2026, 12, 9, 10, 15, 30, 123, TimeSpan.Zero));
    }

    // --- everybody's snapshot goes stale --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_applied_event_makes_everybodys_snapshot_stale_and_every_ignored_one_does_not()
    {
        var bystander = await TestAccounts.CreateUserAsync(Identity);
        var id = TestAccounts.NewOrgId();
        var versions = new List<long> { (await TestAccounts.SnapshotOfAsync(platform, bystander.Id)).GetProperty("version").GetInt64() };

        async Task<long> VersionAsync() => (await TestAccounts.SnapshotOfAsync(platform, bystander.Id)).GetProperty("version").GetInt64();

        await SendAsync(Company(id, at: Base));
        versions.Add(await VersionAsync());
        await SendAsync(Company(id, OrgChangeKind.Updated, name: "Renamed", at: Base.AddSeconds(1)));
        versions.Add(await VersionAsync());
        await SendAsync(Company(id, OrgChangeKind.Updated, name: "Too old", at: Base.AddSeconds(-1)));
        versions.Add(await VersionAsync());

        versions[1].ShouldBeGreaterThan(versions[0], "a new company changes everyone's scope");
        versions[2].ShouldBeGreaterThan(versions[1], "so does any change of one");
        versions[3].ShouldBe(versions[2], "an event that changed nothing leaves no trace");
    }

    [Fact]
    public async Task The_copies_are_not_audited_here_because_the_source_audits_the_company()
    {
        var id = TestAccounts.NewOrgId();

        await SendAsync(Company(id, at: Base));

        (await TestAccounts.ActivityOfAsync(platform, "OrgCompany", id)).ShouldBeEmpty();
    }

    // --- the person who creates it is given access ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_creator_of_a_company_is_given_every_branch_of_it_and_sees_it_in_their_scope_and_replaying_the_event_adds_nothing()
    {
        var creator = await TestAccounts.CreateUserAsync(Identity);
        var id = TestAccounts.NewOrgId();
        var evt = Company(id, changedBy: creator.Id, at: Base);

        await SendAsync(evt);
        await SendAsync(evt);

        (await AccessOfAsync(creator.Id)).ShouldBe([(id, (long?)null)]);
        var scope = (await TestAccounts.SnapshotOfAsync(platform, creator.Id)).GetProperty("scope");
        var company = scope.GetProperty("companies").EnumerateArray().Single();
        company.GetProperty("companyId").GetInt64().ShouldBe(id);
        company.GetProperty("allBranches").GetBoolean().ShouldBeTrue();
        company.GetProperty("isUsable").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_branch_made_later_in_that_company_is_in_the_creators_scope_with_no_further_row()
    {
        var creator = await TestAccounts.CreateUserAsync(Identity);
        var company = TestAccounts.NewOrgId();
        await SendAsync(Company(company, changedBy: creator.Id, at: Base));
        var branch = TestAccounts.NewOrgId();

        await SendAsync(Branch(branch, company, changedBy: creator.Id, at: Base.AddSeconds(1)));

        (await AccessOfAsync(creator.Id)).ShouldBe([(company, (long?)null)], "they already have every branch, including this one");
        var shown = (await TestAccounts.SnapshotOfAsync(platform, creator.Id)).GetProperty("scope").GetProperty("companies").EnumerateArray().Single();
        shown.GetProperty("branches").EnumerateArray().Select(entry => entry.GetProperty("branchId").GetInt64()).ShouldBe([branch]);
    }

    [Fact]
    public async Task The_creator_of_a_branch_who_has_a_list_of_branches_in_that_company_is_given_the_new_one_once()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var existing = await TestAccounts.CreateBranchAsync(platform, company);
        var creator = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, creator.Id, company, existing);
        var branch = Branch(TestAccounts.NewOrgId(), company, changedBy: creator.Id, at: Base);

        await SendAsync(branch);
        await SendAsync(branch);

        (await AccessOfAsync(creator.Id)).ShouldBe([(company, (long?)existing), (company, (long?)branch.Id)]);
    }

    [Fact]
    public async Task The_creator_of_a_branch_with_no_access_to_that_company_is_given_nothing()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var creator = await TestAccounts.CreateUserAsync(Identity);

        await SendAsync(Branch(TestAccounts.NewOrgId(), company, changedBy: creator.Id, at: Base));

        (await AccessOfAsync(creator.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Nobody_is_given_rows_who_does_not_need_them_the_system_and_people_with_every_company_and_people_who_do_not_exist()
    {
        var everything = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GrantAllCompaniesAsync(Identity, everything.Id);
        var deleted = await TestAccounts.CreateUserAsync(Identity);
        await DeleteAsync(deleted.Id);

        await SendAsync(
            Company(TestAccounts.NewOrgId(), changedBy: 1, at: Base),
            Company(TestAccounts.NewOrgId(), changedBy: everything.Id, at: Base),
            Company(TestAccounts.NewOrgId(), changedBy: deleted.Id, at: Base),
            Company(TestAccounts.NewOrgId(), changedBy: long.MaxValue, at: Base));

        (await AccessOfAsync(1)).ShouldBeEmpty();
        (await AccessOfAsync(everything.Id)).ShouldBeEmpty();
        (await AccessOfAsync(deleted.Id)).ShouldBeEmpty();
    }

    private async Task DeleteAsync(long userId)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompanyERP.Identity.Infrastructure.Persistence.IdentityDbContext>();
        db.Users.Remove(await db.Users.SingleAsync(user => user.Id == userId, Ct));
        await db.SaveChangesAsync(Ct);
    }

    [Theory]
    [InlineData(OrgChangeKind.Updated)]
    [InlineData(OrgChangeKind.Deleted)]
    [InlineData(OrgChangeKind.Restored)]
    [InlineData(OrgChangeKind.Synced)]
    public async Task Only_a_creation_gives_access(OrgChangeKind kind)
    {
        var creator = await TestAccounts.CreateUserAsync(Identity);

        await SendAsync(Company(TestAccounts.NewOrgId(), kind, changedBy: creator.Id, at: Base));

        (await AccessOfAsync(creator.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_creation_that_arrives_after_a_newer_change_is_a_duplicate_and_gives_no_access_the_documented_limit_of_a_late_event()
    {
        var creator = await TestAccounts.CreateUserAsync(Identity);
        var id = TestAccounts.NewOrgId();
        await SendAsync(Company(id, OrgChangeKind.Updated, at: Base.AddSeconds(5)));

        var late = await SendAsync(Company(id, OrgChangeKind.Created, changedBy: creator.Id, at: Base));

        late.Single().Status.ShouldBe("Duplicate");
        (await AccessOfAsync(creator.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Giving_the_creator_access_is_recorded_as_one_entry_against_the_person()
    {
        var creator = await TestAccounts.CreateUserAsync(Identity);
        var id = TestAccounts.NewOrgId();

        await SendAsync(Company(id, name: "Acme", changedBy: creator.Id, at: Base));

        var entries = (await TestAccounts.ActivityOfAsync(platform, "User", creator.Id)).Where(entry => entry.Type == ActivityTypes.ChangeUserAccess).ToList();
        var entry = entries.ShouldHaveSingleItem();
        entry.Description.ShouldContain("Acme");
        entry.New!.Value.GetProperty("grantedBy").GetString().ShouldBe("creation");
        entry.New!.Value.GetProperty("companyId").GetInt64().ShouldBe(id);
    }

    [Fact]
    public async Task The_copy_and_the_creators_access_are_saved_together_or_not_at_all()
    {
        var creator = await TestAccounts.CreateUserAsync(Identity);
        var id = TestAccounts.NewOrgId();

        await SendAsync(Company(id, changedBy: creator.Id, at: Base));

        (await CopyOfCompanyAsync(id)).ShouldNotBeNull();
        (await AccessOfAsync(creator.Id)).ShouldBe([(id, (long?)null)]);
    }
}

/// <summary>
/// The two services together, with nothing stood in for: a company or branch made through Administration's API is sent by its real outbox to Identity's real endpoint, which
/// keeps the copy and gives its creator access, and another request of the creator's, with that company in its header, is then allowed.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class OrgReplicaEndToEndTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    private async Task<HttpResponseMessage> AdministrationAsync(Visitor visitor, HttpMethod method, string path, object? body = null, long? company = null)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", visitor.AccessToken);
        if (company is { } id)
        {
            request.Headers.Add("X-Company-Id", id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task A_company_and_a_branch_made_through_administration_reach_identity_and_give_their_creator_access()
    {
        var previous = platform.OrgEvents.Answer;
        platform.OrgEvents.Answer = OrgEventsAnswer.RealIdentity;
        try
        {
            var role = await TestAccounts.CreateRoleAsync(
                Identity,
                (CompanyERP.Contracts.Authorization.PermissionCodes.Administration.Basic.Companies.Company.Page, "create"),
                (CompanyERP.Contracts.Authorization.PermissionCodes.Administration.Basic.Branches.Branch.Page, "create"),
                (CompanyERP.Contracts.Authorization.PermissionCodes.Administration.Basic.Branches.Branch.Page, "view"));
            var creator = await Visitor.SignInAsync(platform, roleCodes: role);
            var code = $"E2E{Guid.NewGuid():N}"[..14];

            using var made = await AdministrationAsync(creator, HttpMethod.Post, "/api/v1/administration/companies", new { code, name = "End to End Ltd", isActive = true });
            made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
            var company = (await made.ReadJsonAsync()).GetProperty("id").GetInt64();

            await platform.FlushOutboxesAsync();

            var copy = await TestAccounts.ReadAsync(Identity, db => db.OrgCompanies.AsNoTracking().SingleAsync(candidate => candidate.Id == company, Ct));
            copy.Name.ShouldBe("End to End Ltd");
            copy.Code.ShouldBe(code);
            (await TestAccounts.ReadAsync(Identity, db => db.UserOrgAccess.AsNoTracking().Where(row => row.UserId == creator.User.Id).Select(row => new { row.OrgCompanyId, row.OrgBranchId }).ToListAsync(Ct)))
                .ShouldBe([new { OrgCompanyId = company, OrgBranchId = (long?)null }], "the creator has the company they just made, every branch of it");

            // The creator now works in it: a request with that company in its header is allowed, in Administration, once the change has reached it.
            HttpResponseMessage? branchMade = null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(8))
            {
                branchMade?.Dispose();
                branchMade = await AdministrationAsync(creator, HttpMethod.Post, "/api/v1/administration/branches", new { code = "HQ", name = "Head Office", isActive = true }, company);
                if (branchMade.StatusCode == HttpStatusCode.Created)
                {
                    break;
                }

                await Task.Delay(100, Ct);
            }

            using (branchMade)
            {
                branchMade!.StatusCode.ShouldBe(HttpStatusCode.Created, await branchMade.Content.ReadAsStringAsync(Ct));
                var branch = (await branchMade.ReadJsonAsync()).GetProperty("id").GetInt64();

                await platform.FlushOutboxesAsync();

                var branchCopy = await TestAccounts.ReadAsync(Identity, db => db.OrgBranches.AsNoTracking().SingleAsync(candidate => candidate.Id == branch, Ct));
                branchCopy.OrgCompanyId.ShouldBe(company);
                branchCopy.Name.ShouldBe("Head Office");

                var scope = (await TestAccounts.SnapshotOfAsync(platform, creator.User.Id)).GetProperty("scope");
                var shown = scope.GetProperty("companies").EnumerateArray().Single();
                shown.GetProperty("companyId").GetInt64().ShouldBe(company);
                shown.GetProperty("allBranches").GetBoolean().ShouldBeTrue();
                shown.GetProperty("branches").EnumerateArray().Select(entry => entry.GetProperty("branchId").GetInt64()).ShouldBe([branch]);
            }
        }
        finally
        {
            platform.OrgEvents.Answer = previous;
        }
    }
}
