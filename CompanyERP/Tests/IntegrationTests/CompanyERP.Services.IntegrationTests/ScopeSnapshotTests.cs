using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Contracts.Organization;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Where a person may work, as it is really computed and really enforced: the scope in a real security snapshot from Identity's internal endpoint, the version that moves with
/// every change of it, and another service refusing or allowing a company within seconds of a change made in Identity.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ScopeSnapshotTests(PlatformFixture platform)
{
    private static readonly TimeSpan Promise = TimeSpan.FromSeconds(8);

    private IServiceProvider Identity => platform.Identity.Services;

    private async Task<JsonElement> ScopeOfAsync(long userId) => (await TestAccounts.SnapshotOfAsync(platform, userId)).GetProperty("scope");

    private async Task<long> VersionOfAsync(long userId) => (await TestAccounts.SnapshotOfAsync(platform, userId)).GetProperty("version").GetInt64();

    private static JsonElement? CompanyOf(JsonElement scope, long id) =>
        scope.GetProperty("companies").EnumerateArray().Where(company => company.GetProperty("companyId").GetInt64() == id).Cast<JsonElement?>().FirstOrDefault();

    private static long[] BranchesOf(JsonElement company) => [.. company.GetProperty("branches").EnumerateArray().Select(branch => branch.GetProperty("branchId").GetInt64())];

    // --- what the snapshot says ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_with_no_access_has_an_empty_scope()
    {
        var person = await TestAccounts.CreateUserAsync(Identity);

        var scope = await ScopeOfAsync(person.Id);

        scope.GetProperty("allCompanies").GetBoolean().ShouldBeFalse();
        scope.GetProperty("companies").GetArrayLength().ShouldBe(0);
        scope.GetProperty("defaultCompanyId").ValueKind.ShouldBe(JsonValueKind.Null);
        scope.GetProperty("defaultBranchId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task The_scope_has_the_agreed_shape_a_company_with_every_branch_and_a_company_with_a_list()
    {
        var whole = await TestAccounts.CreateCompanyAsync(platform);
        var first = await TestAccounts.CreateBranchAsync(platform, whole);
        var second = await TestAccounts.CreateBranchAsync(platform, whole);
        var partial = await TestAccounts.CreateCompanyAsync(platform);
        var given = await TestAccounts.CreateBranchAsync(platform, partial);
        await TestAccounts.CreateBranchAsync(platform, partial);
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, whole);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, partial, given);

        var scope = await ScopeOfAsync(person.Id);

        scope.PropertyNames().ShouldBe(["allCompanies", "defaultCompanyId", "defaultBranchId", "companies"], "the usable companies are worked out by the reader, not written");
        var everyBranch = CompanyOf(scope, whole)!.Value;
        everyBranch.PropertyNames().ShouldBe(["companyId", "isUsable", "allBranches", "branches"]);
        everyBranch.GetProperty("allBranches").GetBoolean().ShouldBeTrue();
        BranchesOf(everyBranch).Order().ShouldBe(new[] { first, second }.Order());
        everyBranch.GetProperty("branches")[0].PropertyNames().ShouldBe(["branchId", "isUsable"]);

        var some = CompanyOf(scope, partial)!.Value;
        some.GetProperty("allBranches").GetBoolean().ShouldBeFalse();
        BranchesOf(some).ShouldBe([given]);

        scope.GetProperty("companies").EnumerateArray().Select(company => company.GetProperty("companyId").GetInt64()).ShouldBe(
            [.. new[] { whole, partial }.Order()], "ordered by id");
    }

    [Fact]
    public async Task A_branch_added_later_is_in_the_scope_of_everyone_who_has_every_branch_of_its_company_with_nothing_assigned()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, company);
        BranchesOf(CompanyOf(await ScopeOfAsync(person.Id), company)!.Value).ShouldBeEmpty();

        var later = await TestAccounts.CreateBranchAsync(platform, company);

        BranchesOf(CompanyOf(await ScopeOfAsync(person.Id), company)!.Value).ShouldBe([later]);
    }

    [Fact]
    public async Task A_company_or_branch_switched_off_or_deleted_stays_in_the_scope_flagged_unusable_and_comes_back_when_it_does()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, company);

        async Task<(bool Company, bool Branch)> UsableAsync()
        {
            var shown = CompanyOf(await ScopeOfAsync(person.Id), company)!.Value;
            return (shown.GetProperty("isUsable").GetBoolean(), shown.GetProperty("branches")[0].GetProperty("isUsable").GetBoolean());
        }

        (await UsableAsync()).ShouldBe((true, true));

        await TestAccounts.ApplyOrgEventsAsync(platform, TestAccounts.CompanyEvent(company, OrgChangeKind.Updated, isActive: false, at: TimeProvider.System.GetUtcNow().AddSeconds(1)));
        (await UsableAsync()).ShouldBe((false, true), "the company is off, the branch is as it was");

        await TestAccounts.ApplyOrgEventsAsync(platform, TestAccounts.CompanyEvent(company, OrgChangeKind.Updated, at: TimeProvider.System.GetUtcNow().AddSeconds(2)), TestAccounts.BranchEvent(branch, company, OrgChangeKind.Deleted, isDeleted: true, at: TimeProvider.System.GetUtcNow().AddSeconds(2)));
        (await UsableAsync()).ShouldBe((true, false), "the branch was deleted at its source: still listed, not usable");

        await TestAccounts.ApplyOrgEventsAsync(platform, TestAccounts.BranchEvent(branch, company, OrgChangeKind.Restored, at: TimeProvider.System.GetUtcNow().AddSeconds(3)));
        (await UsableAsync()).ShouldBe((true, true));
    }

    [Fact]
    public async Task A_person_with_every_company_has_every_company_each_with_every_branch_and_the_flag_and_newly_made_ones_too()
    {
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GrantAllCompaniesAsync(Identity, person.Id);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);

        var scope = await ScopeOfAsync(person.Id);

        scope.GetProperty("allCompanies").GetBoolean().ShouldBeTrue();
        var shown = CompanyOf(scope, company)!.Value;
        shown.GetProperty("allBranches").GetBoolean().ShouldBeTrue();
        BranchesOf(shown).ShouldBe([branch]);
    }

    [Fact]
    public async Task The_defaults_are_in_the_scope_while_they_are_theirs_and_dropped_when_they_are_not()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, company, branch);
        await SetDefaultsAsync(person.Id, company, branch);

        var scope = await ScopeOfAsync(person.Id);
        scope.GetProperty("defaultCompanyId").GetInt64().ShouldBe(company);
        scope.GetProperty("defaultBranchId").GetInt64().ShouldBe(branch);

        await RemoveAccessAsync(person.Id);

        var later = await ScopeOfAsync(person.Id);
        later.GetProperty("defaultCompanyId").ValueKind.ShouldBe(JsonValueKind.Null, "the company is not theirs any more");
        later.GetProperty("defaultBranchId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private async Task SetDefaultsAsync(long userId, long company, long branch)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = await db.Users.SingleAsync(candidate => candidate.Id == userId, Ct);
        user.ChangeAccess(company, branch, "test", new { }, new { }).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private async Task RemoveAccessAsync(long userId)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.UserOrgAccess.RemoveRange(await db.UserOrgAccess.Where(row => row.UserId == userId).ToListAsync(Ct));
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_switched_off_person_has_no_scope_whatever_they_were_given()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, company);
        await TestAccounts.DeactivateUserAsync(Identity, person.Id);

        (await ScopeOfAsync(person.Id)).GetProperty("companies").GetArrayLength().ShouldBe(0);
    }

    // --- the version moves with every change of it -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_snapshot_version_moves_when_an_access_row_is_added_or_taken_away()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var person = await TestAccounts.CreateUserAsync(Identity);
        var versions = new List<long> { await VersionOfAsync(person.Id) };

        await TestAccounts.GiveAccessAsync(Identity, person.Id, company, branch);
        versions.Add(await VersionOfAsync(person.Id));

        await TestAccounts.GiveAccessAsync(Identity, person.Id, await TestAccounts.CreateCompanyAsync(platform));
        versions.Add(await VersionOfAsync(person.Id));

        await RemoveAccessAsync(person.Id);
        versions.Add(await VersionOfAsync(person.Id));

        versions.Distinct().Count().ShouldBe(4, "each of the four changes moved it");
        versions.ShouldBe([.. versions.Order()], "and it only goes up");
    }

    [Fact]
    public async Task The_version_moves_when_the_person_is_given_every_company_or_where_they_start()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, company);
        var before = await VersionOfAsync(person.Id);

        await SetDefaultsAsync(person.Id, company, await TestAccounts.CreateBranchAsync(platform, company));
        var afterDefaults = await VersionOfAsync(person.Id);
        await TestAccounts.GrantAllCompaniesAsync(Identity, person.Id);
        var afterEverything = await VersionOfAsync(person.Id);

        afterDefaults.ShouldBeGreaterThan(before);
        afterEverything.ShouldBeGreaterThan(afterDefaults);
    }

    [Fact]
    public async Task A_new_company_or_branch_moves_everybodys_version_and_a_persons_access_row_is_stamped_for_that_person_alone()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await TestAccounts.CreateUserAsync(Identity);
        var bystander = await TestAccounts.CreateUserAsync(Identity);

        var bystanderBefore = await VersionOfAsync(bystander.Id);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        (await VersionOfAsync(bystander.Id)).ShouldBeGreaterThan(bystanderBefore, "a branch is new: everyone's scope may differ now");

        var personStamps = await StampsOfAsync(person.Id);
        var bystanderStamps = await StampsOfAsync(bystander.Id);
        var personBefore = await VersionOfAsync(person.Id);

        await TestAccounts.GiveAccessAsync(Identity, person.Id, company, branch);

        (await StampsOfAsync(person.Id)).ShouldBe(personStamps + 1, "one change of their access, one entry in the feed for them");
        (await StampsOfAsync(bystander.Id)).ShouldBe(bystanderStamps, "and none for anybody else");
        (await VersionOfAsync(person.Id)).ShouldBeGreaterThan(personBefore);
    }

    /// <summary>How many entries the change feed holds that name this person: each change of their access, roles, status or sessions adds one.</summary>
    private Task<int> StampsOfAsync(long userId) =>
        TestAccounts.ReadAsync(Identity, db => db.AuthzChanges.CountAsync(change => change.Kind == AuthzSubjectKind.User && change.SubjectId == userId, Ct));

    // --- another service enforces it -----------------------------------------------------------------------------------------------------------------------

    /// <summary>A call to the Administration host's probe endpoint with the person's token and the working-context headers a tab would send.</summary>
    private async Task<HttpResponseMessage> ProbeAsync(Visitor visitor, long? company = null, long? branch = null)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/test-probe/signed-in");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", visitor.AccessToken);
        if (company is not null)
        {
            request.Headers.Add("X-Company-Id", company.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (branch is not null)
        {
            request.Headers.Add("X-Branch-Id", branch.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return await client.SendAsync(request, Ct);
    }

    private static async Task<HttpResponseMessage> UntilAsync(Func<Task<HttpResponseMessage>> call, HttpStatusCode expected)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        HttpResponseMessage response;
        while (true)
        {
            response = await call();
            if (response.StatusCode == expected || clock.Elapsed > Promise)
            {
                break;
            }

            response.Dispose();
            await Task.Delay(50, Ct);
        }

        response.StatusCode.ShouldBe(expected, $"after waiting {clock.Elapsed.TotalSeconds:0.0} s");
        return response;
    }

    [Fact]
    public async Task Another_service_allows_a_company_within_seconds_of_it_being_given_and_refuses_it_again_when_it_is_taken_away()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await TestAccounts.CreateUserAsync(Identity);
        var visitor = await Visitor.SignInAsync(platform, person);

        using (var before = await ProbeAsync(visitor, company))
        {
            before.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await before.ReadJsonAsync()).StringProperty("code").ShouldBe("context.company_not_authorized");
        }

        (await ProbeAsync(visitor)).StatusCode.ShouldBe(HttpStatusCode.OK, "no company asked for, none needed");

        await TestAccounts.GiveAccessAsync(Identity, person.Id, company);
        using (await UntilAsync(() => ProbeAsync(visitor, company), HttpStatusCode.OK))
        {
        }

        await RemoveAccessAsync(person.Id);
        using var after = await UntilAsync(() => ProbeAsync(visitor, company), HttpStatusCode.Forbidden);
        (await after.ReadJsonAsync()).StringProperty("code").ShouldBe("context.company_not_authorized");
    }

    [Fact]
    public async Task Another_service_follows_a_company_being_switched_off_and_on_in_administration_within_seconds()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, company);
        var visitor = await Visitor.SignInAsync(platform, person);
        using (await UntilAsync(() => ProbeAsync(visitor, company), HttpStatusCode.OK))
        {
        }

        await TestAccounts.ApplyOrgEventsAsync(platform, TestAccounts.CompanyEvent(company, OrgChangeKind.Updated, isActive: false, at: TimeProvider.System.GetUtcNow().AddSeconds(1)));
        using (var off = await UntilAsync(() => ProbeAsync(visitor, company), HttpStatusCode.Forbidden))
        {
            (await off.ReadJsonAsync()).StringProperty("code").ShouldBe("context.company_not_authorized");
        }

        await TestAccounts.ApplyOrgEventsAsync(platform, TestAccounts.CompanyEvent(company, OrgChangeKind.Updated, isActive: true, at: TimeProvider.System.GetUtcNow().AddSeconds(2)));
        using (await UntilAsync(() => ProbeAsync(visitor, company), HttpStatusCode.OK))
        {
        }
    }

    [Fact]
    public async Task Another_service_allows_only_the_branches_a_person_was_given_and_every_branch_to_someone_who_has_the_whole_company()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var mine = await TestAccounts.CreateBranchAsync(platform, company);
        var notMine = await TestAccounts.CreateBranchAsync(platform, company);
        var listed = await TestAccounts.CreateUserAsync(Identity);
        var whole = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, listed.Id, company, mine);
        await TestAccounts.GiveAccessAsync(Identity, whole.Id, company);
        var listedVisitor = await Visitor.SignInAsync(platform, listed);
        var wholeVisitor = await Visitor.SignInAsync(platform, whole);

        using (await UntilAsync(() => ProbeAsync(listedVisitor, company, mine), HttpStatusCode.OK))
        {
        }

        using var refused = await ProbeAsync(listedVisitor, company, notMine);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await refused.ReadJsonAsync()).StringProperty("code").ShouldBe("context.branch_not_authorized");

        using (await UntilAsync(() => ProbeAsync(wholeVisitor, company, notMine), HttpStatusCode.OK))
        {
        }

        // A branch made later is theirs at once, with nothing assigned.
        var later = await TestAccounts.CreateBranchAsync(platform, company);
        using (await UntilAsync(() => ProbeAsync(wholeVisitor, company, later), HttpStatusCode.OK))
        {
        }

        (await ProbeAsync(listedVisitor, company, later)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_person_with_every_company_may_work_in_any_company_in_another_service_including_one_made_a_moment_ago()
    {
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GrantAllCompaniesAsync(Identity, person.Id);
        var visitor = await Visitor.SignInAsync(platform, person);
        var company = await TestAccounts.CreateCompanyAsync(platform);

        using (await UntilAsync(() => ProbeAsync(visitor, company), HttpStatusCode.OK))
        {
        }

        (await ProbeAsync(visitor, long.MaxValue - 1)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a company that does not exist is nobody's");
    }

    [Fact]
    public async Task What_a_person_is_given_through_the_access_page_reaches_another_service_within_seconds_end_to_end()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var person = await TestAccounts.CreateUserAsync(Identity);
        var visitor = await Visitor.SignInAsync(platform, person);
        (await ProbeAsync(visitor, company, branch)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var form = await admin.IdentityGetAsync(UsersTestKit.Url(person.Id, "access"));
        var version = (await form.ReadJsonAsync()).GetProperty("version").GetInt64();
        using var save = await admin.IdentityPutAsync(
            UsersTestKit.Url(person.Id, "access"),
            new { version, roleIds = Array.Empty<long>(), companies = new[] { new { companyId = company, allBranches = false, branchIds = new[] { branch } } } });
        save.StatusCode.ShouldBe(HttpStatusCode.OK);

        using (await UntilAsync(() => ProbeAsync(visitor, company, branch), HttpStatusCode.OK))
        {
        }
    }
}
