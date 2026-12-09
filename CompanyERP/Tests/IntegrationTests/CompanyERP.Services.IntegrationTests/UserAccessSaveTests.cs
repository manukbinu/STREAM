using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using static CompanyERP.Services.IntegrationTests.UsersTestKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>PUT /api/v1/administration/users/{id}/access</c>: saving a person's roles, companies, branches and defaults in one transaction. What changes, what is kept exactly as
/// it is, what is refused and with which code, how the version makes two people saving the same page unable to both win, and what is left in the activity log.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class UserAccessSaveTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    private static string Access(long id) => Url(id, "access");

    private static object All(long company) => new { companyId = company, allBranches = true, branchIds = Array.Empty<long>() };

    private static object Some(long company, params long[] branches) => new { companyId = company, allBranches = false, branchIds = branches };

    private static object Body(long version, long[] roles, object[] companies, long? defaultCompany = null, long? defaultBranch = null) =>
        new { version, roleIds = roles, companies, defaultCompanyId = defaultCompany, defaultBranchId = defaultBranch };

    private static async Task<JsonElement> FormAsync(Visitor caller, long userId)
    {
        using var response = await caller.IdentityGetAsync(Access(userId));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static long Version(JsonElement form) => form.GetProperty("version").GetInt64();

    private static async Task<JsonElement> SaveAsync(Visitor caller, long userId, object body)
    {
        using var response = await caller.IdentityPutAsync(Access(userId), body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private async Task<long> RoleIdAsync(string code) => await TestAccounts.ReadAsync(Identity, db => db.Roles.Where(role => role.Code == code).Select(role => role.Id).SingleAsync(Ct));

    private async Task<(long Id, string Code)> NewRoleAsync(params (string Page, string Action)[] grants)
    {
        var code = await TestAccounts.CreateRoleAsync(Identity, grants);
        return (await RoleIdAsync(code), code);
    }

    private static async Task<JsonElement> RecordAsync(Visitor caller, long userId)
    {
        using var response = await caller.IdentityGetAsync(Url(userId));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static long[] AssignedRoles(JsonElement form) =>
        [.. form.GetProperty("roles").EnumerateArray().Where(role => role.GetProperty("assigned").GetBoolean()).Select(role => role.GetProperty("id").GetInt64()).Order()];

    /// <summary>What the person has, one text per company, ordered by company: <c>company:*</c> for every branch of it, <c>company:b1,b2</c> for those branches.</summary>
    private static string[] AssignedCompanies(JsonElement form) =>
    [
        .. form.GetProperty("companies").EnumerateArray()
            .Where(company => company.GetProperty("assigned").GetBoolean())
            .OrderBy(company => company.GetProperty("id").GetInt64())
            .Select(company => $"{company.GetProperty("id").GetInt64()}:" + (company.GetProperty("allBranches").GetBoolean()
                ? "*"
                : string.Join(",", company.GetProperty("branches").EnumerateArray().Where(branch => branch.GetProperty("assigned").GetBoolean()).Select(branch => branch.GetProperty("id").GetInt64()).Order()))),
    ];

    private static string Whole(long company) => $"{company}:*";

    private static string Listed(long company, params long[] branches) => $"{company}:{string.Join(",", branches.Order())}";

    private static string[] Sorted(params string[] companies) => [.. companies.OrderBy(entry => long.Parse(entry[..entry.IndexOf(':', StringComparison.Ordinal)], CultureInfo.InvariantCulture))];

    // --- what a save does -------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_gives_the_roles_and_companies_asked_for_and_answers_with_the_page_as_it_now_is()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var first = await TestAccounts.CreateBranchAsync(platform, company);
        var second = await TestAccounts.CreateBranchAsync(platform, company);
        var other = await TestAccounts.CreateCompanyAsync(platform);
        var (role, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var before = await FormAsync(admin, IdOf(person));

        var saved = await SaveAsync(admin, IdOf(person), Body(Version(before), [role], [Some(company, first), All(other)], company, first));

        AssignedRoles(saved).ShouldBe([role]);
        AssignedCompanies(saved).ShouldBe(Sorted(Listed(company, first), Whole(other)));
        saved.GetProperty("defaultCompanyId").GetInt64().ShouldBe(company);
        saved.GetProperty("defaultBranchId").GetInt64().ShouldBe(first);
        Version(saved).ShouldNotBe(Version(before));
        second.ShouldNotBe(first);

        var again = await FormAsync(admin, IdOf(person));
        AssignedRoles(again).ShouldBe([role]);
        AssignedCompanies(again).ShouldBe(AssignedCompanies(saved));
        Version(again).ShouldBe(Version(saved));
    }

    [Fact]
    public async Task Saving_replaces_what_was_there_going_from_some_branches_to_every_branch_and_back_and_dropping_a_company()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var first = await TestAccounts.CreateBranchAsync(platform, company);
        var second = await TestAccounts.CreateBranchAsync(platform, company);
        var other = await TestAccounts.CreateCompanyAsync(platform);
        var (oldRole, _) = await NewRoleAsync();
        var (newRole, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));
        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [oldRole], [Some(company, first, second), All(other)]));

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [newRole], [All(company)]));
        AssignedRoles(form).ShouldBe([newRole]);
        AssignedCompanies(form).ShouldBe([Whole(company)]);

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [newRole], [Some(company, second)]));
        AssignedCompanies(form).ShouldBe([Listed(company, second)]);

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [], []));
        AssignedRoles(form).ShouldBeEmpty();
        AssignedCompanies(form).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_company_with_every_branch_ignores_the_branch_ids_sent_with_it()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));

        var saved = await SaveAsync(admin, IdOf(person), Body(Version(form), [], [new { companyId = company, allBranches = true, branchIds = new long[] { 1, 2, 3 } }]));

        AssignedCompanies(saved).ShouldBe([Whole(company)]);
    }

    [Fact]
    public async Task What_a_person_is_given_takes_effect_for_them_at_once_a_role_in_their_permissions_and_a_company_in_their_scope()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var (role, _) = await NewRoleAsync((PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var created = await TestAccounts.CreateUserAsync(Identity);
        var person = await Visitor.SignInAsync(platform, created);

        async Task<bool> HasViewAsync()
        {
            using var response = await person.IdentityGetAsync("/api/v1/me/permissions");
            return (await response.ReadJsonAsync()).GetProperty("permissions").EnumerateArray().Any(permission => permission.GetString() == PermissionCodes.Administration.Basic.Companies.Company.View);
        }

        (await HasViewAsync()).ShouldBeFalse();

        var form = await FormAsync(admin, created.Id);
        await SaveAsync(admin, created.Id, Body(Version(form), [role], [Some(company, branch)], company, branch));

        (await HasViewAsync()).ShouldBeTrue();
        var scope = (await TestAccounts.SnapshotOfAsync(platform, created.Id)).GetProperty("scope");
        scope.GetProperty("allCompanies").GetBoolean().ShouldBeFalse();
        scope.GetProperty("defaultCompanyId").GetInt64().ShouldBe(company);
        scope.GetProperty("defaultBranchId").GetInt64().ShouldBe(branch);
        var shown = scope.GetProperty("companies").EnumerateArray().Single();
        shown.GetProperty("companyId").GetInt64().ShouldBe(company);
        shown.GetProperty("allBranches").GetBoolean().ShouldBeFalse();
        shown.GetProperty("branches").EnumerateArray().Select(entry => entry.GetProperty("branchId").GetInt64()).ShouldBe([branch]);
    }

    // --- the version -------------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_version_of_the_page_is_the_version_of_the_persons_record_and_a_save_answers_with_the_new_one_everywhere()
    {
        var admin = await AdministratorAsync(platform);
        var (role, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));
        VersionOf(await RecordAsync(admin, IdOf(person))).ShouldBe(Version(form));

        var saved = await SaveAsync(admin, IdOf(person), Body(Version(form), [role], []));

        Version(saved).ShouldNotBe(Version(form));
        VersionOf(await RecordAsync(admin, IdOf(person))).ShouldBe(Version(saved), "the record and the page share one version");
        Version(await FormAsync(admin, IdOf(person))).ShouldBe(Version(saved));
    }

    [Fact]
    public async Task Every_kind_of_change_moves_the_version_roles_only_companies_only_and_the_defaults_only()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var (role, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));
        var seen = new HashSet<long> { Version(form) };

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [role], []));
        seen.Add(Version(form)).ShouldBeTrue("a change of roles alone moves it");

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [role], [All(company)]));
        seen.Add(Version(form)).ShouldBeTrue("a change of companies alone moves it");

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [role], [All(company)], company));
        seen.Add(Version(form)).ShouldBeTrue("a change of where they start alone moves it");

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [], [All(company)], company));
        seen.Add(Version(form)).ShouldBeTrue("taking a role away moves it");

        seen.Count.ShouldBe(5);
    }

    [Fact]
    public async Task A_save_that_changes_nothing_writes_nothing_and_leaves_the_version_and_the_record_as_they_were()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var (role, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));
        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [role], [All(company)], company));
        var recordBefore = await RecordAsync(admin, IdOf(person));

        var again = await SaveAsync(admin, IdOf(person), Body(Version(form), [role], [All(company)], company));

        Version(again).ShouldBe(Version(form));
        var recordAfter = await RecordAsync(admin, IdOf(person));
        VersionOf(recordAfter).ShouldBe(VersionOf(recordBefore));
        recordAfter.GetProperty("modifiedAt").GetRawText().ShouldBe(recordBefore.GetProperty("modifiedAt").GetRawText(), "nothing was written, not even the modification time");
    }

    [Fact]
    public async Task Saving_over_a_version_that_is_not_the_current_one_is_a_409_and_changes_nothing()
    {
        var admin = await AdministratorAsync(platform);
        var (first, _) = await NewRoleAsync();
        var (second, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var read = await FormAsync(admin, IdOf(person));
        await SaveAsync(admin, IdOf(person), Body(Version(read), [first], []));

        using var stale = await admin.IdentityPutAsync(Access(IdOf(person)), Body(Version(read), [second], []));

        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(stale)).ShouldBe("conflict.stale_record");
        AssignedRoles(await FormAsync(admin, IdOf(person))).ShouldBe([first], "the second save was refused whole");
    }

    [Fact]
    public async Task A_change_to_the_persons_record_since_the_page_was_read_makes_the_page_stale()
    {
        var admin = await AdministratorAsync(platform);
        var (role, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var read = await FormAsync(admin, IdOf(person));
        (await admin.IdentityPutAsync(Url(IdOf(person)), new { displayName = "Renamed meanwhile", email = person.StringProperty("email"), version = VersionOf(person) })).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await admin.IdentityPutAsync(Access(IdOf(person)), Body(Version(read), [role], []));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("conflict.stale_record");
    }

    [Fact]
    public async Task A_save_of_the_page_makes_the_record_that_was_read_before_it_stale_too()
    {
        var admin = await AdministratorAsync(platform);
        var (role, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));
        await SaveAsync(admin, IdOf(person), Body(Version(form), [role], []));

        using var response = await admin.IdentityPutAsync(Url(IdOf(person)), new { displayName = "Late", email = person.StringProperty("email"), version = VersionOf(person) });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("conflict.stale_record");
    }

    [Fact]
    public async Task Saving_without_a_version_is_a_400_on_the_version_field_and_an_invented_version_is_stale()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);

        using var missing = await admin.IdentityPutAsync(Access(IdOf(person)), new { roleIds = Array.Empty<long>(), companies = Array.Empty<object>() });
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(missing)).ShouldBe(["version"]);

        foreach (var invented in new long[] { -1, 0, 1L << 40, long.MaxValue })
        {
            using var response = await admin.IdentityPutAsync(Access(IdOf(person)), Body(invented, [], []));
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict, invented.ToString(CultureInfo.InvariantCulture));
            (await CodeAsync(response)).ShouldBe("conflict.stale_record");
        }
    }

    [Fact]
    public async Task A_save_the_rules_refuse_leaves_the_version_alone_so_the_page_can_be_corrected_and_saved_again()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));

        using var refused = await admin.IdentityPutAsync(Access(IdOf(person)), Body(Version(form), [], [Some(company)]));
        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        Version(await FormAsync(admin, IdOf(person))).ShouldBe(Version(form));
        (await SaveAsync(admin, IdOf(person), Body(Version(form), [], [All(company)]))).GetProperty("companies").EnumerateArray().Any(entry => entry.GetProperty("assigned").GetBoolean()).ShouldBeTrue();
    }

    [Fact]
    public async Task Two_people_saving_the_same_page_at_the_same_moment_cannot_both_win()
    {
        var admin = await AdministratorAsync(platform);
        var other = await AdministratorAsync(platform);
        var (first, _) = await NewRoleAsync();
        var (second, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var read = await FormAsync(admin, IdOf(person));

        var results = await Task.WhenAll(
            admin.IdentityPutAsync(Access(IdOf(person)), Body(Version(read), [first], [])),
            other.IdentityPutAsync(Access(IdOf(person)), Body(Version(read), [second], [])));

        try
        {
            results.Select(result => (int)result.StatusCode).Order().ToArray().ShouldBe([(int)HttpStatusCode.OK, (int)HttpStatusCode.Conflict], "exactly one of them is saved");
            var loser = results.Single(result => result.StatusCode == HttpStatusCode.Conflict);
            (await CodeAsync(loser)).ShouldBe("conflict.stale_record");
        }
        finally
        {
            foreach (var result in results)
            {
                result.Dispose();
            }
        }

        var roles = AssignedRoles(await FormAsync(admin, IdOf(person)));
        roles.Length.ShouldBe(1, "the loser changed nothing at all, not even half of it");
        new[] { first, second }.ShouldContain(roles[0]);
    }

    // --- what the caller may give ----------------------------------------------------------------------------------------------------------------------------

    private async Task<Visitor> CallerWithAsync(long? companyId, params (string Page, string Action)[] permissions)
    {
        var caller = await WithAsync(platform, [AccessPermission("view"), AccessPermission("edit"), UserPermission("view"), .. permissions]);
        if (companyId is { } company)
        {
            await TestAccounts.GiveAccessAsync(Identity, caller.User.Id, company);
        }

        return caller;
    }

    [Fact]
    public async Task A_role_that_grants_more_than_the_caller_holds_cannot_be_given_or_taken_away_but_can_be_sent_back_as_it_is()
    {
        var admin = await AdministratorAsync(platform);
        var caller = await CallerWithAsync(null, (PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var (small, _) = await NewRoleAsync((PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var (big, bigCode) = await NewRoleAsync((PermissionCodes.Administration.Basic.Companies.Company.Page, "delete"));
        var person = await CreateUserAsync(admin);
        await TestAccounts.AssignRoleAsync(Identity, IdOf(person), bigCode);
        var form = await FormAsync(caller, IdOf(person));

        using (var take = await caller.IdentityPutAsync(Access(IdOf(person)), Body(Version(form), [small], [])))
        {
            take.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "the person has the big role, and it is left out");
            (await CodeAsync(take)).ShouldBe("access.role_exceeds_your_permissions");
        }

        using (var give = await caller.IdentityPutAsync(Access(IdOf(person)), Body(Version(form), [big, small], [])))
        {
            give.StatusCode.ShouldBe(HttpStatusCode.OK, "the big role is sent back as it is, and the small one is given");
        }

        var tooMuch = (await NewRoleAsync((PermissionCodes.Administration.Basic.Branches.Branch.Page, "view"))).Id;
        var next = await FormAsync(caller, IdOf(person));
        using var escalate = await caller.IdentityPutAsync(Access(IdOf(person)), Body(Version(next), [big, small, tooMuch], []));
        escalate.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(escalate)).ShouldBe("access.role_exceeds_your_permissions");
    }

    [Fact]
    public async Task A_refused_save_writes_nothing_not_even_the_part_that_was_allowed()
    {
        var admin = await AdministratorAsync(platform);
        var caller = await CallerWithAsync(null, (PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var (allowed, _) = await NewRoleAsync((PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var (refused, _) = await NewRoleAsync((PermissionCodes.Administration.Basic.Branches.Branch.Page, "view"));
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(caller, IdOf(person));

        using var response = await caller.IdentityPutAsync(Access(IdOf(person)), Body(Version(form), [allowed, refused], []));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        AssignedRoles(await FormAsync(admin, IdOf(person))).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_company_that_is_not_the_callers_cannot_be_given()
    {
        var admin = await AdministratorAsync(platform);
        var mine = await TestAccounts.CreateCompanyAsync(platform);
        var notMine = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await CallerWithAsync(mine);
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(caller, IdOf(person));

        using var give = await caller.IdentityPutAsync(Access(IdOf(person)), Body(Version(form), [], [All(mine), All(notMine)]));

        give.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(give)).ShouldBe("access.outside_your_scope");
        AssignedCompanies(await FormAsync(admin, IdOf(person))).ShouldBeEmpty("nothing of it was saved, not even the company that is theirs to give");

        var saved = await SaveAsync(caller, IdOf(person), Body(Version(form), [], [All(mine)]));
        AssignedCompanies(saved).ShouldBe([Whole(mine)]);
    }

    [Fact]
    public async Task A_person_who_has_a_company_that_is_not_the_callers_is_off_limits_to_the_whole_page_even_when_everything_is_sent_back_as_it_is()
    {
        var admin = await AdministratorAsync(platform);
        var mine = await TestAccounts.CreateCompanyAsync(platform);
        var theirs = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await CallerWithAsync(mine);
        var person = await CreateUserAsync(admin);
        await TestAccounts.GiveAccessAsync(Identity, IdOf(person), theirs);
        var form = await FormAsync(caller, IdOf(person));

        using var response = await caller.IdentityPutAsync(Access(IdOf(person)), Body(Version(form), [], [All(theirs)]));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(response)).ShouldBe("user.outside_your_scope");
    }

    [Fact]
    public async Task A_caller_with_some_branches_of_a_company_gives_those_and_not_the_whole_company_or_the_others()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var mine = await TestAccounts.CreateBranchAsync(platform, company);
        var notMine = await TestAccounts.CreateBranchAsync(platform, company);
        var caller = await WithAsync(platform, AccessPermission("view"), AccessPermission("edit"), UserPermission("view"));
        await TestAccounts.GiveAccessAsync(Identity, caller.User.Id, company, mine);
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(caller, IdOf(person));

        foreach (var companies in new[] { new[] { All(company) }, [Some(company, notMine)], [Some(company, mine, notMine)] })
        {
            using var refused = await caller.IdentityPutAsync(Access(IdOf(person)), Body(Version(form), [], companies));
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(refused)).ShouldBe("access.outside_your_scope");
        }

        var saved = await SaveAsync(caller, IdOf(person), Body(Version(form), [], [Some(company, mine)]));
        AssignedCompanies(saved).ShouldBe([Listed(company, mine)]);
    }

    [Fact]
    public async Task Nobody_can_raise_their_own_access_beyond_what_they_may_give_to_anyone()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var other = await TestAccounts.CreateCompanyAsync(platform);
        var (bigger, _) = await NewRoleAsync((PermissionCodes.Administration.Basic.Branches.Branch.Page, "delete"));
        var caller = await CallerWithAsync(company, (PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var form = await FormAsync(caller, caller.User.Id);
        var administrator = await RoleIdAsync("system-administrator");

        foreach (var attempt in new[]
        {
            (Body(Version(form), [bigger], [All(company)]), "access.role_exceeds_your_permissions"),
            (Body(Version(form), [administrator], [All(company)]), "access.role_exceeds_your_permissions"),
            (Body(Version(form), [], [All(company), All(other)]), "access.outside_your_scope"),
        })
        {
            using var response = await caller.IdentityPutAsync(Access(caller.User.Id), attempt.Item1);
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(response)).ShouldBe(attempt.Item2);
        }

        // Nor can anything in the body make them a person with every company: there is no such field.
        using var sneaky = await caller.IdentityPutAsync(Access(caller.User.Id), new { version = Version(form), roleIds = AssignedRoles(form), companies = new[] { All(company) }, hasAllCompanies = true, hasAllCompaniesAccess = true });
        sneaky.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordAsync(caller, caller.User.Id)).GetProperty("hasAllCompaniesAccess").GetBoolean().ShouldBeFalse();
        (await FormAsync(caller, caller.User.Id)).GetProperty("hasAllCompanies").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_person_may_give_up_something_of_their_own_through_the_same_rules()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await CallerWithAsync(company);
        var form = await FormAsync(caller, caller.User.Id);
        var (role, _) = await NewRoleAsync();
        await TestAccounts.AssignRoleAsync(Identity, caller.User.Id, (await TestAccounts.ReadAsync(Identity, db => db.Roles.Where(candidate => candidate.Id == role).Select(candidate => candidate.Code).SingleAsync(Ct))));
        form = await FormAsync(caller, caller.User.Id);

        var saved = await SaveAsync(caller, caller.User.Id, Body(Version(form), [], [All(company)]));

        AssignedRoles(saved).ShouldBeEmpty("an empty role gives up nothing the person needed, and they may give it up");
    }

    // --- the request on its own terms -------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_role_company_or_branch_that_does_not_exist_is_refused_whoever_asks()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var elsewhere = await TestAccounts.CreateBranchAsync(platform, await TestAccounts.CreateCompanyAsync(platform));
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));
        var version = Version(form);

        using var role = await admin.IdentityPutAsync(Access(IdOf(person)), Body(version, [long.MaxValue], []));
        role.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(role)).ShouldBe(["roleIds"]);

        using var unknownCompany = await admin.IdentityPutAsync(Access(IdOf(person)), Body(version, [], [All(long.MaxValue)]));
        unknownCompany.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(unknownCompany)).ShouldBe(["companies[0].companyId"]);

        using var twice = await admin.IdentityPutAsync(Access(IdOf(person)), Body(version, [], [All(company), Some(company, branch)]));
        twice.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(twice)).ShouldBe(["companies[1].companyId"]);

        using var none = await admin.IdentityPutAsync(Access(IdOf(person)), Body(version, [], [Some(company)]));
        none.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(none)).ShouldBe("access.no_branches");
        (await FieldsAsync(none)).ShouldBe(["companies[0].branchIds"]);

        foreach (var wrong in new[] { elsewhere, long.MaxValue })
        {
            using var notInCompany = await admin.IdentityPutAsync(Access(IdOf(person)), Body(version, [], [Some(company, branch, wrong)]));
            notInCompany.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await CodeAsync(notInCompany)).ShouldBe("access.branch_not_in_company");
            (await FieldsAsync(notInCompany)).ShouldBe(["companies[0].branchIds"]);
        }

        Version(await FormAsync(admin, IdOf(person))).ShouldBe(version, "none of that wrote anything");
    }

    [Fact]
    public async Task The_roles_and_the_companies_must_be_sent_even_when_there_are_none_and_a_missing_list_is_a_400_not_a_wipe()
    {
        var admin = await AdministratorAsync(platform);
        var (role, code) = await NewRoleAsync();
        var person = await TestAccounts.CreateUserAsync(Identity, roleCodes: code);
        var form = await FormAsync(admin, person.Id);

        using var noRoles = await admin.IdentityPutAsync(Access(person.Id), new { version = Version(form), companies = Array.Empty<object>() });
        noRoles.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(noRoles)).ShouldBe(["roleIds"]);

        using var noCompanies = await admin.IdentityPutAsync(Access(person.Id), new { version = Version(form), roleIds = Array.Empty<long>() });
        noCompanies.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(noCompanies)).ShouldBe(["companies"]);

        AssignedRoles(await FormAsync(admin, person.Id)).ShouldBe([role]);
    }

    // --- where they start ------------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_default_must_be_one_of_the_persons_companies_and_branches_after_the_change_or_it_is_a_422_on_its_field()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var mine = await TestAccounts.CreateBranchAsync(platform, company);
        var notMine = await TestAccounts.CreateBranchAsync(platform, company);
        var elsewhere = await TestAccounts.CreateCompanyAsync(platform);
        var person = await CreateUserAsync(admin);
        var version = Version(await FormAsync(admin, IdOf(person)));

        foreach (var (body, field) in new (object Body, string Field)[]
        {
            (Body(version, [], [Some(company, mine)], elsewhere), "defaultCompanyId"),
            (Body(version, [], [Some(company, mine)], null, mine), "defaultBranchId"),
            (Body(version, [], [Some(company, mine)], company, notMine), "defaultBranchId"),
            (Body(version, [], [], company), "defaultCompanyId"),
        })
        {
            using var response = await admin.IdentityPutAsync(Access(IdOf(person)), body);
            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, field);
            (await CodeAsync(response)).ShouldBe("access.invalid_default");
            (await FieldsAsync(response)).ShouldBe([field]);
        }

        var saved = await SaveAsync(admin, IdOf(person), Body(version, [], [Some(company, mine)], company, mine));
        saved.GetProperty("defaultBranchId").GetInt64().ShouldBe(mine);
    }

    [Fact]
    public async Task A_default_can_be_cleared_and_a_default_company_that_is_switched_off_is_allowed()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform, isActive: false);
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [], [All(company)], company));
        form.GetProperty("defaultCompanyId").GetInt64().ShouldBe(company);

        form = await SaveAsync(admin, IdOf(person), Body(Version(form), [], [All(company)]));
        form.GetProperty("defaultCompanyId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    // --- a person who has every company ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task For_a_person_with_every_company_the_company_list_is_not_edited_but_their_roles_and_defaults_are()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var (role, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        await TestAccounts.GrantAllCompaniesAsync(Identity, IdOf(person));
        var form = await FormAsync(admin, IdOf(person));

        var saved = await SaveAsync(admin, IdOf(person), Body(Version(form), [role], [Some(company, branch)], company, branch));

        AssignedRoles(saved).ShouldBe([role]);
        saved.GetProperty("hasAllCompanies").GetBoolean().ShouldBeTrue();
        saved.GetProperty("defaultCompanyId").GetInt64().ShouldBe(company);
        AssignedCompanies(saved).ShouldContain(Whole(company), "they still have every branch: what was sent for the company list changed nothing");
        (await TestAccounts.ReadAsync(Identity, db => db.UserOrgAccess.CountAsync(row => row.UserId == IdOf(person), Ct))).ShouldBe(0);
    }

    // --- the record of it ------------------------------------------------------------------------------------------------------------------------------------------

    private static string[] Types(IEnumerable<TestAccounts.ActivityRow> entries) =>
        [.. entries.Select(entry => entry.Type).Where(type => type is ActivityTypes.ChangeUserRole or ActivityTypes.ChangeUserAccess or ActivityTypes.Update)];

    [Fact]
    public async Task Roles_and_companies_each_leave_one_activity_against_the_person_only_when_they_changed_and_never_a_second_generic_update()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform, name: "Acme Holdings");
        var branch = await TestAccounts.CreateBranchAsync(platform, company, name: "Head Office");
        var (role, code) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var id = IdOf(person);
        var form = await FormAsync(admin, id);

        form = await SaveAsync(admin, id, Body(Version(form), [role], []));
        form = await SaveAsync(admin, id, Body(Version(form), [role], [Some(company, branch)]));
        form = await SaveAsync(admin, id, Body(Version(form), [role], [Some(company, branch)], company, branch));
        form = await SaveAsync(admin, id, Body(Version(form), [], [All(company)], company));
        await SaveAsync(admin, id, Body(Version(form), [], [All(company)], company));

        var entries = await TestAccounts.ActivityOfAsync(platform, "User", id);

        Types(entries).ShouldBe(
        [
            ActivityTypes.ChangeUserRole,
            ActivityTypes.ChangeUserAccess,
            ActivityTypes.ChangeUserAccess,
            ActivityTypes.ChangeUserRole,
            ActivityTypes.ChangeUserAccess,
        ]);
        entries.Where(entry => entry.Type is ActivityTypes.ChangeUserRole or ActivityTypes.ChangeUserAccess).ShouldAllBe(entry => entry.UserId == admin.User.Id);

        var roleEntry = entries.First(entry => entry.Type == ActivityTypes.ChangeUserRole);
        roleEntry.Old!.Value.GetProperty("roles").GetArrayLength().ShouldBe(0);
        var after = roleEntry.New!.Value.GetProperty("roles").EnumerateArray().Single();
        after.GetProperty("code").GetString().ShouldBe(code);
        roleEntry.Description.ShouldContain("added");

        var accessEntry = entries.Where(entry => entry.Type == ActivityTypes.ChangeUserAccess).ElementAt(0);
        var shown = accessEntry.New!.Value.GetProperty("companies").EnumerateArray().Single();
        shown.GetProperty("name").GetString().ShouldBe("Acme Holdings");
        shown.GetProperty("allBranches").GetBoolean().ShouldBeFalse();
        shown.GetProperty("branches").EnumerateArray().Single().GetProperty("name").GetString().ShouldBe("Head Office");
        accessEntry.Old!.Value.GetProperty("companies").GetArrayLength().ShouldBe(0);

        var defaultsOnly = entries.Where(entry => entry.Type == ActivityTypes.ChangeUserAccess).ElementAt(1);
        defaultsOnly.Old!.Value.GetProperty("defaultCompanyId").ValueKind.ShouldBe(JsonValueKind.Null);
        defaultsOnly.New!.Value.GetProperty("defaultCompanyId").GetInt64().ShouldBe(company);
    }

    [Fact]
    public async Task One_save_that_changes_roles_and_companies_is_two_entries_and_a_save_that_changes_nothing_is_none()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var (role, _) = await NewRoleAsync();
        var person = await CreateUserAsync(admin);
        var id = IdOf(person);
        var form = await FormAsync(admin, id);

        form = await SaveAsync(admin, id, Body(Version(form), [role], [All(company)]));
        await SaveAsync(admin, id, Body(Version(form), [role], [All(company)]));

        var types = Types(await TestAccounts.ActivityOfAsync(platform, "User", id));
        types.Order().ShouldBe([ActivityTypes.ChangeUserAccess, ActivityTypes.ChangeUserRole]);
    }

    [Fact]
    public async Task A_refused_save_leaves_nothing_in_the_activity_log()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var person = await CreateUserAsync(admin);
        var form = await FormAsync(admin, IdOf(person));

        (await admin.IdentityPutAsync(Access(IdOf(person)), Body(Version(form), [], [Some(company)]))).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        Types(await TestAccounts.ActivityOfAsync(platform, "User", IdOf(person))).ShouldBeEmpty();
    }
}
