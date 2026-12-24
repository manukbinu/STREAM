using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Every thing a person can do in Identity and Administration that changes something, done for real, and what the activity log says about it: exactly one entry for each action
/// (or one for each thing the action changed, where it changes several), with the right type, module, section, entity and record, who did it, the company, branch and
/// financial period it belongs to, a sentence a person can read, and the names a reader cannot look up later.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ActivityCoverageTests(PlatformFixture platform)
{
    private Task<List<Seen>> DuringAsync(Func<Task> action) => ActivityWatch.DuringAsync(platform, action);

    private static string Id(long value) => ActivityWatch.Id(value);

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
            return response.Content.Headers.ContentLength is 0 || status == HttpStatusCode.NoContent ? default : await response.ReadJsonAsync();
        }
    }

    // ---- Signing in and out ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Signing_in_and_out_and_failing_to_each_leave_one_entry_about_the_person_who_tried()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        var person = await UsersTestKit.CreateUserAsync(admin);
        var username = person.StringProperty("username")!;
        var personId = UsersTestKit.IdOf(person);
        Visitor? visitor = null;

        var signedIn = (await DuringAsync(async () => visitor = await UsersTestKit.SignInAsync(platform, person))).ShouldHaveSingleItem();
        signedIn.Type.ShouldBe(ActivityTypes.Login);
        (signedIn.Module, signedIn.Section, signedIn.Entity).ShouldBe(("Authentication", null, "UserSession"));
        signedIn.UserId.ShouldBe(personId);
        signedIn.Username.ShouldBe(username);
        signedIn.Description.ShouldBe($"'{username}' signed in");
        (signedIn.CompanyId, signedIn.BranchId, signedIn.PeriodId).ShouldBe((null, null, null));
        signedIn.Metadata!.Value.GetProperty("persistent").GetBoolean().ShouldBeFalse();
        signedIn.Label("record").ShouldBe(username, "the name of the person, as every entry names its record");

        var wrong = (await DuringAsync(async () => (await visitor!.Identity.LoginAsync(username, "not-the-password-1234")).Dispose())).ShouldHaveSingleItem();
        wrong.Type.ShouldBe(ActivityTypes.FailedLogin);
        (wrong.Module, wrong.Entity, wrong.RecordId).ShouldBe(("Authentication", "User", Id(personId)));
        wrong.UserId.ShouldBe(personId);
        wrong.Description.ShouldBe($"Failed sign-in for '{username}'");
        wrong.MetaText("reason").ShouldBe("wrong_password");
        wrong.Label("record").ShouldBe(username);

        var unknownName = $"nobody-{Guid.NewGuid():N}";
        var unknown = (await DuringAsync(async () => (await visitor!.Identity.LoginAsync(unknownName, "whatever-123456")).Dispose())).ShouldHaveSingleItem();
        unknown.Type.ShouldBe(ActivityTypes.FailedLogin);
        (unknown.Entity, unknown.RecordId, unknown.UserId, unknown.Username).ShouldBe(("User", null, 1, "system"));
        unknown.Description.ShouldMatch(@"^Failed sign-in for an unknown account \(name fingerprint [0-9a-f]{8}\)$");
        unknown.Description.ShouldNotContain(unknownName, Case.Insensitive, "what was typed in the name box may be a password: only a fingerprint of it is kept");
        unknown.MetaText("reason").ShouldBe("unknown_account");
        unknown.Label("record").ShouldBeNull("there is no record, so there is no name for it");

        (await DuringAsync(async () => (await visitor!.Identity.RefreshAsync()).Dispose())).ShouldBeEmpty("renewing a session is not something that happened to anybody");

        var signedOut = (await DuringAsync(async () => (await visitor!.Identity.LogoutAsync()).Dispose())).ShouldHaveSingleItem();
        signedOut.Type.ShouldBe(ActivityTypes.Logout);
        (signedOut.Module, signedOut.Entity, signedOut.RecordId).ShouldBe(("Authentication", "UserSession", signedIn.RecordId));
        signedOut.UserId.ShouldBe(personId);
        signedOut.Description.ShouldBe($"'{username}' signed out");
        signedOut.Label("record").ShouldBe(username);
    }

    [Fact]
    public async Task Changing_ones_own_password_is_one_entry_whether_or_not_the_person_had_to_choose_one_and_never_holds_a_password()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        var person = await UsersTestKit.CreateUserAsync(admin);
        var username = person.StringProperty("username")!;
        var personId = UsersTestKit.IdOf(person);
        var visitor = await UsersTestKit.SignInAsync(platform, person);
        const string Second = "Second-Password-For-Tests-91";
        const string Third = "Third-Password-For-Tests-92";

        // The first one is the password the person had to choose: the flag that said so changes with it, and is still only part of the one entry.
        var first = (await DuringAsync(async () => await OkAsync(await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = UsersTestKit.GoodPassword, newPassword = Second }), HttpStatusCode.NoContent))).ShouldHaveSingleItem();
        first.Type.ShouldBe(ActivityTypes.ChangePassword);
        (first.Module, first.Section, first.Entity, first.RecordId).ShouldBe(("Authentication", null, "User", Id(personId)));
        first.UserId.ShouldBe(personId);
        first.Description.ShouldBe($"'{username}' changed their password");
        first.Label("record").ShouldBe(username);

        // After the second the person no longer has to choose, so nothing else changes with it; still one entry.
        var second = (await DuringAsync(async () => await OkAsync(await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = Second, newPassword = Third }), HttpStatusCode.NoContent))).ShouldHaveSingleItem();
        second.Type.ShouldBe(ActivityTypes.ChangePassword);

        var refused = (await DuringAsync(async () => (await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = "not-the-one-123456", newPassword = "Yet-Another-Password-93" })).Dispose())).ShouldHaveSingleItem();
        refused.Type.ShouldBe(ActivityTypes.SecurityAlert);
        refused.Description.ShouldContain("Wrong current password");
        refused.Label("record").ShouldBe(username);

        foreach (var entry in new[] { first, second, refused })
        {
            (entry.Old?.GetRawText() + entry.New?.GetRawText() + entry.Metadata?.GetRawText() + entry.Description).ShouldNotContain("Password-For-Tests");
        }
    }

    // ---- People ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_change_to_a_person_leaves_one_entry_against_that_person_made_by_the_administrator()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        JsonElement person = default;

        var created = (await DuringAsync(async () => person = await UsersTestKit.CreateUserAsync(admin))).ShouldHaveSingleItem();
        var id = UsersTestKit.IdOf(person);
        var username = person.StringProperty("username")!;
        created.Type.ShouldBe(ActivityTypes.Create);
        (created.Module, created.Section, created.Entity, created.RecordId).ShouldBe(("Administration", "Basic", "User", Id(id)));
        created.UserId.ShouldBe(admin.User.Id);
        created.Username.ShouldBe(admin.User.Username);
        created.Description.ShouldBe($"Created User '{username}'");
        created.Label("record").ShouldBe(username);
        created.New!.Value.GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue("a flag is not a secret, so the log says whether the person must choose a password");
        created.New!.Value.TryGetProperty("passwordHash", out _).ShouldBeFalse("a hash is never recorded");

        var updated = (await DuringAsync(async () => person = await OkAsync(await admin.IdentityPutAsync(UsersTestKit.Url(id), new { displayName = "Linus Other", email = $"{username}@changed.test", version = UsersTestKit.VersionOf(person) })))).ShouldHaveSingleItem();
        updated.Type.ShouldBe(ActivityTypes.Update);
        (updated.Module, updated.Section, updated.Entity, updated.RecordId).ShouldBe(("Administration", "Basic", "User", Id(id)));
        updated.Description.ShouldStartWith($"Updated User '{username}' (");
        updated.Old!.Value.GetProperty("displayName").GetString().ShouldBe($"Person {username}");
        updated.New!.Value.GetProperty("displayName").GetString().ShouldBe("Linus Other");

        var off = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync(UsersTestKit.Url(id, "deactivate"))))).ShouldHaveSingleItem();
        off.Type.ShouldBe(ActivityTypes.ChangeUserStatus);
        (off.Module, off.Section, off.Entity, off.RecordId, off.UserId).ShouldBe(("Administration", "Basic", "User", Id(id), admin.User.Id));
        off.Description.ShouldBe($"Deactivated user '{username}'");
        off.Old!.Value.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        off.New!.Value.GetProperty("isActive").GetBoolean().ShouldBeFalse();

        var on = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync(UsersTestKit.Url(id, "activate"))))).ShouldHaveSingleItem();
        on.Type.ShouldBe(ActivityTypes.ChangeUserStatus);
        on.Description.ShouldBe($"Activated user '{username}'");

        // Doing again what is done already changes nothing, and so records nothing.
        (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync(UsersTestKit.Url(id, "activate"))))).ShouldBeEmpty();

        var reset = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync(UsersTestKit.Url(id, "reset-password"), new { newPassword = "Reset-Password-For-Tests-7" })))).ShouldHaveSingleItem();
        reset.Type.ShouldBe(ActivityTypes.ResetPassword);
        (reset.Module, reset.Section, reset.Entity, reset.RecordId, reset.UserId).ShouldBe(("Administration", "Basic", "User", Id(id), admin.User.Id));
        reset.Description.ShouldBe($"An administrator reset the password of '{username}'");

        var removed = (await DuringAsync(async () => await OkAsync(await admin.IdentityDeleteAsync(UsersTestKit.Url(id)), HttpStatusCode.NoContent))).ShouldHaveSingleItem();
        removed.Type.ShouldBe(ActivityTypes.Delete);
        removed.Description.ShouldBe($"Deleted User '{username}'");
        removed.Old!.Value.GetProperty("username").GetString().ShouldBe(username);

        var restored = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync(UsersTestKit.Url(id, "restore"))))).ShouldHaveSingleItem();
        restored.Type.ShouldBe(ActivityTypes.Restore);
        restored.Description.ShouldBe($"Restored User '{username}'");

        // Everything about one person is found by the person's record: a history that reads in the order it happened.
        var history = await AuditProbe.ReadAsync(platform, AuditProbe.HistoryOf("User", Id(id)), (await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)).Token);
        history.EnumerateArray().Select(entry => entry.StringProperty("activityType")).ToArray()
            .ShouldBe(["Create", "Update", "ChangeUserStatus", "ChangeUserStatus", "ResetPassword", "Delete", "Restore"]);
    }

    [Fact]
    public async Task Giving_and_taking_roles_and_companies_leaves_one_entry_for_the_roles_and_one_for_the_companies_with_their_names()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        var person = await UsersTestKit.CreateUserAsync(admin);
        var id = UsersTestKit.IdOf(person);
        var username = person.StringProperty("username")!;
        var company = await TestAccounts.CreateCompanyAsync(platform, name: "Coverage Acme");
        var branch = await TestAccounts.CreateBranchAsync(platform, company, name: "Coverage Main");
        var role = await OkAsync(await admin.IdentityPostAsync("/api/v1/administration/roles", new { code = $"cov-{Guid.NewGuid():N}"[..20], name = $"Auditor {Guid.NewGuid():N}"[..14], description = "reads" }), HttpStatusCode.Created);
        var roleId = role.GetProperty("id").GetInt64();
        var roleName = role.StringProperty("name")!;

        JsonElement access = default;
        access = await OkAsync(await admin.IdentityGetAsync(UsersTestKit.Url(id, "access")));

        // Both at once: the roles and the companies each make their own entry, and nothing else.
        var saved = await DuringAsync(async () => await OkAsync(await admin.IdentityPutAsync(UsersTestKit.Url(id, "access"), new
        {
            version = access.GetProperty("version").GetInt64(),
            roleIds = new[] { roleId },
            companies = new[] { new { companyId = company, allBranches = false, branchIds = new[] { branch } } },
            defaultCompanyId = company,
            defaultBranchId = branch,
        })));

        saved.Select(entry => entry.Type).ShouldBe([ActivityTypes.ChangeUserRole, ActivityTypes.ChangeUserAccess], ignoreOrder: true);
        saved.ShouldAllBe(entry => entry.Entity == "User" && entry.RecordId == Id(id) && entry.UserId == admin.User.Id && entry.Module == "Administration" && entry.Section == "Basic");

        var roles = saved.Single(entry => entry.Type == ActivityTypes.ChangeUserRole);
        roles.Description.ShouldBe($"Changed the roles of '{username}' (added {roleName})");
        roles.New!.Value.GetProperty("roles")[0].StringProperty("name").ShouldBe(roleName);
        roles.Old!.Value.GetProperty("roles").GetArrayLength().ShouldBe(0);

        var companies = saved.Single(entry => entry.Type == ActivityTypes.ChangeUserAccess);
        companies.Description.ShouldBe($"Changed the companies and branches of '{username}'");
        companies.New!.Value.GetRawText().ShouldContain("Coverage Acme");
        companies.New!.Value.GetRawText().ShouldContain("Coverage Main");

        // Taking the role away through the role's own people list is the same entry, written the same way.
        var taken = (await DuringAsync(async () => await OkAsync(await admin.IdentityDeleteAsync($"/api/v1/administration/roles/{roleId}/users/{id}"), HttpStatusCode.NoContent))).ShouldHaveSingleItem();
        taken.Type.ShouldBe(ActivityTypes.ChangeUserRole);
        taken.Description.ShouldBe($"Changed the roles of '{username}' (removed {roleName})");

        var given = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync($"/api/v1/administration/roles/{roleId}/users", new { userId = id })))).ShouldHaveSingleItem();
        given.Type.ShouldBe(ActivityTypes.ChangeUserRole);
        given.Description.ShouldBe($"Changed the roles of '{username}' (added {roleName})");
    }

    // ---- Roles and permissions -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_change_to_a_role_and_to_what_it_grants_or_a_person_holds_directly_leaves_its_own_entry_with_the_names()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        var person = await UsersTestKit.CreateUserAsync(admin);
        var personId = UsersTestKit.IdOf(person);
        var username = person.StringProperty("username")!;
        var code = $"cov-{Guid.NewGuid():N}"[..20];
        var name = $"Accountant {Guid.NewGuid():N}"[..20];
        JsonElement role = default;

        var made = (await DuringAsync(async () => role = await OkAsync(await admin.IdentityPostAsync("/api/v1/administration/roles", new { code, name, description = "books" }), HttpStatusCode.Created))).ShouldHaveSingleItem();
        var roleId = role.GetProperty("id").GetInt64();
        made.Type.ShouldBe(ActivityTypes.Create);
        (made.Module, made.Section, made.Entity, made.RecordId, made.UserId).ShouldBe(("Administration", "Basic", "Role", Id(roleId), admin.User.Id));
        made.Description.ShouldBe($"Created Role '{name}'");
        made.Label("record").ShouldBe(name);

        var edited = (await DuringAsync(async () => role = await OkAsync(await admin.IdentityPutAsync($"/api/v1/administration/roles/{roleId}", new { name = "Accountants", description = "all the books", version = role.GetProperty("version").GetInt64() })))).ShouldHaveSingleItem();
        edited.Type.ShouldBe(ActivityTypes.Update);
        edited.Old!.Value.GetProperty("name").GetString().ShouldBe(name);
        edited.New!.Value.GetProperty("name").GetString().ShouldBe("Accountants");

        var off = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync($"/api/v1/administration/roles/{roleId}/deactivate")))).ShouldHaveSingleItem();
        off.Type.ShouldBe(ActivityTypes.ChangeStatus);
        off.Description.ShouldBe("Deactivated role 'Accountants'");
        var on = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync($"/api/v1/administration/roles/{roleId}/activate")))).ShouldHaveSingleItem();
        on.Description.ShouldBe("Activated role 'Accountants'");

        // What a role grants: one entry for each grant given or taken away, against the role.
        var version = (await OkAsync(await admin.IdentityGetAsync($"/api/v1/administration/roles/{roleId}/permissions"))).GetProperty("version").GetInt64();
        var granted = await DuringAsync(async () => await OkAsync(await admin.IdentityPutAsync($"/api/v1/administration/roles/{roleId}/permissions", new
        {
            version,
            grants = new[] { new { node = "administration.basic.companies.company", action = "view" }, new { node = "administration.basic.branches", action = "all" } },
        })));
        granted.Count.ShouldBe(2);
        granted.ShouldAllBe(entry => entry.Type == ActivityTypes.GrantPermission && entry.Entity == "Role" && entry.RecordId == Id(roleId) && entry.UserId == admin.User.Id && entry.Module == "Administration");
        granted.Select(entry => entry.Description).ShouldBe(
        [
            "Granted 'View' on 'Company' (administration.basic.companies.company) to role 'Accountants'",
            "Granted 'All actions' on 'Branch' (administration.basic.branches) to role 'Accountants'",
        ], ignoreOrder: true);
        granted.ShouldAllBe(entry => entry.Old!.Value.StringProperty("effect") == "none" && entry.New!.Value.StringProperty("effect") == "grant");

        version = (await OkAsync(await admin.IdentityGetAsync($"/api/v1/administration/roles/{roleId}/permissions"))).GetProperty("version").GetInt64();
        var revoked = (await DuringAsync(async () => await OkAsync(await admin.IdentityPutAsync($"/api/v1/administration/roles/{roleId}/permissions", new
        {
            version,
            grants = new[] { new { node = "administration.basic.companies.company", action = "view" } },
        })))).ShouldHaveSingleItem();
        revoked.Type.ShouldBe(ActivityTypes.RevokePermission);
        revoked.Old!.Value.StringProperty("effect").ShouldBe("grant");
        revoked.New!.Value.StringProperty("effect").ShouldBe("none");
        revoked.MetaText("nodeName").ShouldBe("Branch");

        // What a person holds directly, apart from their roles: given, then forbidden with a reason, then lifted.
        var given = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync(UsersTestKit.Url(personId, "permissions"), new { node = "administration.basic.users.user", action = "view", effect = "grant", reason = "to help" })))).ShouldHaveSingleItem();
        given.Type.ShouldBe(ActivityTypes.GrantPermission);
        (given.Entity, given.RecordId, given.UserId).ShouldBe(("User", Id(personId), admin.User.Id));
        given.Description.ShouldBe($"Granted 'View' on 'User' (administration.basic.users.user) for '{username}'");
        given.New!.Value.StringProperty("reason").ShouldBe("to help");

        var denied = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync(UsersTestKit.Url(personId, "permissions"), new { node = "administration.basic.users.user", action = "view", effect = "deny", reason = "not now" })))).ShouldHaveSingleItem();
        denied.Type.ShouldBe(ActivityTypes.RevokePermission);
        denied.Old!.Value.StringProperty("effect").ShouldBe("grant");
        denied.New!.Value.StringProperty("effect").ShouldBe("deny");
        denied.New!.Value.StringProperty("reason").ShouldBe("not now");

        var rules = await OkAsync(await admin.IdentityGetAsync(UsersTestKit.Url(personId, "permissions")));
        var ruleId = rules.GetProperty("rules")[0].GetProperty("id").GetInt64();
        var lifted = (await DuringAsync(async () => await OkAsync(await admin.IdentityDeleteAsync($"{UsersTestKit.Url(personId, "permissions")}/{ruleId}")))).ShouldHaveSingleItem();
        lifted.Type.ShouldBe(ActivityTypes.GrantPermission, "lifting a denial gives back what it took away");
        lifted.Old!.Value.StringProperty("effect").ShouldBe("deny");
        lifted.New!.Value.StringProperty("effect").ShouldBe("none");

        // A role that nobody holds can be removed and brought back.
        var removed = (await DuringAsync(async () => await OkAsync(await admin.IdentityDeleteAsync($"/api/v1/administration/roles/{roleId}"), HttpStatusCode.NoContent))).ShouldHaveSingleItem();
        removed.Type.ShouldBe(ActivityTypes.Delete);
        removed.Description.ShouldBe("Deleted Role 'Accountants'");
        var back = (await DuringAsync(async () => await OkAsync(await admin.IdentityPostAsync($"/api/v1/administration/roles/{roleId}/restore")))).ShouldHaveSingleItem();
        back.Type.ShouldBe(ActivityTypes.Restore);
    }

    // ---- Companies and branches --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_is_said_about_a_company_is_filed_under_that_company_and_about_a_branch_under_that_branch_so_only_the_people_who_have_them_read_it()
    {
        var manager = await AdminPerson.ManagerAsync(platform);
        JsonElement company = default;
        JsonElement branch = default;
        var viewPermission = PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View;

        var entries = await DuringAsync(async () => company = await manager.MakeCompanyAsync(name: "Coverage Holdings", withFirstYear: true));
        var made = entries.Where(entry => entry.Entity == "Company").ShouldHaveSingleItem();
        var companyId = company.Id();
        manager.UseCompany(companyId);

        // A company is made with its current year and period, and the five supplier categories and six charge types it starts with, and what is said of them is the company's too: filed under it, so only the
        // people who have it read it.
        entries.ShouldAllBe(entry => entry.CompanyId == companyId);
        entries.Select(entry => entry.Entity).Distinct().Order().ToList().ShouldBe(["ChargeType", "Company", "FinancialPeriod", "FinancialYear", "SupplierCategory"]);
        entries.Where(entry => entry.Type == ActivityTypes.Create && entry.Entity == "FinancialPeriod").Count().ShouldBe(12);
        entries.Where(entry => entry.Type == ActivityTypes.Create && entry.Entity == "SupplierCategory").Count().ShouldBe(5);
        entries.Where(entry => entry.Type == ActivityTypes.Create && entry.Entity == "ChargeType").Count().ShouldBe(6);

        made.Type.ShouldBe(ActivityTypes.Create);
        (made.Module, made.Section, made.Entity, made.RecordId, made.UserId).ShouldBe(("Administration", "Basic", "Company", Id(companyId), manager.UserId));
        made.CompanyId.ShouldBe(companyId, "the company's own record is filed under the company");
        made.BranchId.ShouldBeNull();
        made.Description.ShouldBe("Created Company 'Coverage Holdings'");
        made.Label("record").ShouldBe("Coverage Holdings");
        made.Label("company").ShouldBe("Coverage Holdings");

        var renamed = (await DuringAsync(async () => await OkAsync(await manager.PutAsync($"/api/v1/administration/companies/{companyId}", new { code = company.Text("code"), name = "Coverage Group", isActive = true, version = company.Version() })))).ShouldHaveSingleItem();
        renamed.Type.ShouldBe(ActivityTypes.Update);
        renamed.CompanyId.ShouldBe(companyId);
        renamed.Description.ShouldStartWith("Updated Company 'Coverage Group' (");
        renamed.Label("company").ShouldBe("Coverage Group");

        var off = (await DuringAsync(async () => await OkAsync(await manager.PostAsync($"/api/v1/administration/companies/{companyId}/deactivate")))).ShouldHaveSingleItem();
        off.Type.ShouldBe(ActivityTypes.ChangeStatus);
        (off.CompanyId, off.Description).ShouldBe((companyId, "Deactivated Company 'Coverage Group'"));
        var on = (await DuringAsync(async () => await OkAsync(await manager.PostAsync($"/api/v1/administration/companies/{companyId}/activate")))).ShouldHaveSingleItem();
        (on.Type, on.CompanyId).ShouldBe((ActivityTypes.ChangeStatus, companyId));

        var opened = (await DuringAsync(async () => branch = await manager.MakeBranchAsync(companyId, name: "Coverage Main"))).ShouldHaveSingleItem();
        var branchId = branch.Id();
        opened.Type.ShouldBe(ActivityTypes.Create);
        (opened.Entity, opened.RecordId, opened.UserId).ShouldBe(("Branch", Id(branchId), manager.UserId));
        (opened.CompanyId, opened.BranchId).ShouldBe((companyId, branchId), "a branch's own record is filed under the company it belongs to and under itself");
        opened.Label("branch").ShouldBe("Coverage Main");
        opened.Description.ShouldBe("Created Branch 'Coverage Main'");

        var branchOff = (await DuringAsync(async () => await OkAsync(await manager.PostAsync($"/api/v1/administration/branches/{branchId}/deactivate", company: companyId)))).ShouldHaveSingleItem();
        (branchOff.Type, branchOff.CompanyId, branchOff.BranchId, branchOff.Description).ShouldBe((ActivityTypes.ChangeStatus, companyId, branchId, "Deactivated Branch 'Coverage Main'"));
        var branchOn = (await DuringAsync(async () => await OkAsync(await manager.PostAsync($"/api/v1/administration/branches/{branchId}/activate", company: companyId)))).ShouldHaveSingleItem();
        branchOn.Description.ShouldBe("Activated Branch 'Coverage Main'");

        var second = await manager.MakeBranchAsync(companyId, name: "Coverage North");
        var secondId = second.Id();
        var removed = (await DuringAsync(async () => await OkAsync(await manager.DeleteAsync($"/api/v1/administration/branches/{branchId}", company: companyId), HttpStatusCode.NoContent))).ShouldHaveSingleItem();
        (removed.Type, removed.BranchId, removed.Description).ShouldBe((ActivityTypes.Delete, branchId, "Deleted Branch 'Coverage Main'"));
        var restored = (await DuringAsync(async () => await OkAsync(await manager.PostAsync($"/api/v1/administration/branches/{branchId}/restore", company: companyId)))).ShouldHaveSingleItem();
        (restored.Type, restored.BranchId).ShouldBe((ActivityTypes.Restore, branchId));

        // Who reads about them: somebody with the company reads about the company; with one branch of it, about that branch and not about the other; with another company, about neither.
        var company1 = (await AdminPerson.CreateAsync(platform, viewPermission)).UseCompany(companyId);
        var onlyNorth = (await AdminPerson.CreateAsync(platform, viewPermission)).UseCompany(companyId, allBranches: false, secondId);
        var stranger = (await AdminPerson.CreateAsync(platform, viewPermission)).UseCompany(companyId + 1_000_000);

        async Task<bool> SeesAsync(AdminPerson person, string entity, long recordId)
        {
            using var response = await AuditProbe.GetAsync(platform, AuditProbe.HistoryOf(entity, Id(recordId)), person.Token);
            return response.StatusCode == HttpStatusCode.OK;
        }

        (await SeesAsync(company1, "Company", companyId)).ShouldBeTrue();
        (await SeesAsync(company1, "Branch", branchId)).ShouldBeTrue();
        (await SeesAsync(onlyNorth, "Company", companyId)).ShouldBeTrue("the company itself is for everybody who has the company");
        (await SeesAsync(onlyNorth, "Branch", secondId)).ShouldBeTrue();
        (await SeesAsync(onlyNorth, "Branch", branchId)).ShouldBeFalse("a branch they were not given, and what was said about it, is not theirs to read");
        (await SeesAsync(stranger, "Company", companyId)).ShouldBeFalse("what is said about a company is not for people who do not have it");
        (await SeesAsync(stranger, "Branch", branchId)).ShouldBeFalse();
    }

    // ---- Financial years and periods --------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_life_cycle_of_a_year_and_its_periods_leaves_one_entry_for_each_thing_that_changes_filed_under_the_period_it_is_about()
    {
        var (manager, company) = await FinancialKit.WorkingAsync(platform);
        var companyId = company.Id();
        JsonElement year = default;

        var made = await DuringAsync(async () => year = await manager.MakeYearAsync(companyId, 2036, "quarterly"));
        var yearId = year.Id();
        var periodIds = year.PeriodIds();
        made.Count.ShouldBe(5, "the year and its four periods");
        var yearEntry = made.Single(entry => entry.Entity == "FinancialYear");
        (yearEntry.Type, yearEntry.RecordId, yearEntry.CompanyId, yearEntry.PeriodId).ShouldBe((ActivityTypes.Create, Id(yearId), companyId, null));
        made.Where(entry => entry.Entity == "FinancialPeriod").ShouldAllBe(entry => entry.Type == ActivityTypes.Create && entry.CompanyId == companyId && Id(entry.PeriodId ?? 0) == entry.RecordId);
        made.Where(entry => entry.Entity == "FinancialPeriod").Select(entry => entry.Label("financialPeriod")).ShouldAllBe(name => name != null && name.Contains("2036"));

        var openedYear = (await DuringAsync(async () => await manager.DoAsync(FinancialKit.YearUrl(yearId), "open", companyId))).ShouldHaveSingleItem();
        openedYear.Type.ShouldBe(ActivityTypes.OpenFinancialYear);
        (openedYear.Module, openedYear.Section, openedYear.Entity, openedYear.RecordId, openedYear.UserId).ShouldBe(("Administration", "Basic", "FinancialYear", Id(yearId), manager.UserId));
        (openedYear.CompanyId, openedYear.PeriodId).ShouldBe((companyId, null));
        openedYear.Description.ShouldStartWith("Opened Financial Year '");
        openedYear.Old!.Value.StringProperty("status").ShouldBe("Draft");
        openedYear.New!.Value.StringProperty("status").ShouldBe("Open");

        foreach (var id in periodIds)
        {
            var opened = (await DuringAsync(async () => await manager.DoAsync(FinancialKit.PeriodUrl(id), "open", companyId))).ShouldHaveSingleItem();
            opened.Type.ShouldBe(ActivityTypes.OpenFinancialPeriod);
            (opened.Entity, opened.RecordId, opened.PeriodId, opened.CompanyId).ShouldBe(("FinancialPeriod", Id(id), id, companyId));
        }

        var closed = (await DuringAsync(async () => await manager.DoAsync(FinancialKit.PeriodUrl(periodIds[0]), "close", companyId))).ShouldHaveSingleItem();
        (closed.Type, closed.PeriodId).ShouldBe((ActivityTypes.CloseFinancialPeriod, periodIds[0]));
        closed.Description.ShouldStartWith("Closed Financial Period '");

        // Reopening carries its reason.
        var reopened = (await DuringAsync(async () => await manager.DoAsync(FinancialKit.PeriodUrl(periodIds[0]), "reopen", companyId, new { reason = "the auditor found a mistake" }))).ShouldHaveSingleItem();
        (reopened.Type, reopened.PeriodId).ShouldBe((ActivityTypes.ReopenFinancialPeriod, periodIds[0]));
        reopened.MetaText("reason").ShouldBe("the auditor found a mistake");

        // Closing every period, closing the year, and locking it: the year's own entry, and one for each period the lock reaches.
        foreach (var id in periodIds)
        {
            await manager.DoAsync(FinancialKit.PeriodUrl(id), "close", companyId);
        }

        var closedYear = (await DuringAsync(async () => await manager.DoAsync(FinancialKit.YearUrl(yearId), "close", companyId))).ShouldHaveSingleItem();
        (closedYear.Type, closedYear.PeriodId).ShouldBe((ActivityTypes.CloseFinancialYear, null));

        var locked = await DuringAsync(async () => await manager.DoAsync(FinancialKit.YearUrl(yearId), "lock", companyId));
        locked.Count.ShouldBe(1 + periodIds.Length, "locking the year locks each of its periods, and each says so");
        locked.Single(entry => entry.Entity == "FinancialYear").Type.ShouldBe(ActivityTypes.LockFinancialYear);
        locked.Where(entry => entry.Entity == "FinancialPeriod").ShouldAllBe(entry => entry.Type == ActivityTypes.LockFinancialPeriod && Id(entry.PeriodId ?? 0) == entry.RecordId);
        locked.Where(entry => entry.Entity == "FinancialPeriod").Select(entry => entry.PeriodId!.Value).Order().ShouldBe(periodIds.Order());

        var reopenedYear = (await DuringAsync(async () => await manager.DoAsync(FinancialKit.YearUrl(yearId), "reopen", companyId, new { reason = "a late invoice" }))).ShouldHaveSingleItem();
        (reopenedYear.Type, reopenedYear.PeriodId).ShouldBe((ActivityTypes.ReopenFinancialYear, null));
        reopenedYear.MetaText("reason").ShouldBe("a late invoice");

        // Filtering the log by a period returns the entries about it and nothing of the other periods.
        var viewer = (await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)).UseCompany(companyId);
        var firstPeriod = await AuditProbe.ReadAsync(platform, $"{AuditProbe.BasePath}?financialPeriodId={periodIds[0]}&limit=200", viewer.Token);
        var types = firstPeriod.GetProperty("items").EnumerateArray().Select(item => item.StringProperty("activityType")!).Reverse().ToArray();
        types.ShouldBe(["Create", "OpenFinancialPeriod", "CloseFinancialPeriod", "ReopenFinancialPeriod", "CloseFinancialPeriod", "LockFinancialPeriod"]);
        firstPeriod.GetProperty("items").EnumerateArray().ShouldAllBe(item => item.GetProperty("financialPeriodId").GetInt64() == periodIds[0]);
        firstPeriod.GetProperty("items")[0].StringProperty("financialPeriodName").ShouldNotBeNull();
    }

    // ---- The working context and settings ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Choosing_where_to_work_leaves_one_entry_named_after_what_changed_with_the_whole_old_and_new_context_by_id_and_name()
    {
        var (manager, company) = await FinancialKit.WorkingAsync(platform);
        var companyId = company.Id();
        var branchA = (await manager.MakeBranchAsync(companyId, name: "Context Main")).Id();
        var branchB = (await manager.MakeBranchAsync(companyId, name: "Context North")).Id();
        var year = await manager.MakeYearAsync(companyId, 2037, "quarterly");
        await manager.OpenEverythingAsync(companyId, year);
        var periods = year.PeriodIds();

        async Task<Seen> ChooseAsync(long? branch, long? period) =>
            (await DuringAsync(async () => await OkAsync(await manager.SendAsync(HttpMethod.Put, "/api/v1/me/working-context", new { companyId, branchId = branch, financialPeriodId = period })))).ShouldHaveSingleItem();

        var first = await ChooseAsync(branchA, periods[0]);
        first.Type.ShouldBe(ActivityTypes.ChangeActiveCompany);
        (first.Module, first.Section, first.Entity, first.UserId).ShouldBe(("Administration", "Basic", "UserWorkingContext", manager.UserId));
        (first.CompanyId, first.BranchId, first.PeriodId).ShouldBe((companyId, branchA, periods[0]), "the entry is filed under the context that was chosen");
        first.Old.ShouldBeNull();
        first.New!.Value.GetProperty("branchId").GetInt64().ShouldBe(branchA);
        first.Metadata!.Value.GetProperty("old").ValueKind.ShouldBe(JsonValueKind.Null);
        first.Label("company").ShouldBe(company.Text("name"));
        first.Label("record").ShouldBe(first.Description["Chose the working context ".Length..], "the record is the context that was chosen");
        first.Label("branch").ShouldBe("Context Main");
        first.Label("financialPeriod").ShouldNotBeNull();

        var otherBranch = await ChooseAsync(branchB, periods[0]);
        otherBranch.Type.ShouldBe(ActivityTypes.ChangeActiveBranch);
        otherBranch.Description.ShouldContain("from");
        otherBranch.Description.ShouldContain(" to ");

        var from = otherBranch.Metadata!.Value.GetProperty("old");
        var to = otherBranch.Metadata!.Value.GetProperty("new");
        from.GetProperty("companyId").GetInt64().ShouldBe(companyId);
        from.GetProperty("branchId").GetInt64().ShouldBe(branchA);
        from.StringProperty("branch").ShouldBe("Context Main");
        from.GetProperty("financialPeriodId").GetInt64().ShouldBe(periods[0]);
        from.StringProperty("financialPeriod").ShouldNotBeNull();
        to.GetProperty("branchId").GetInt64().ShouldBe(branchB);
        to.StringProperty("branch").ShouldBe("Context North");
        to.StringProperty("company").ShouldBe(company.Text("name"));
        to.GetProperty("financialYearId").GetInt64().ShouldBe(year.Id());
        otherBranch.Old!.Value.GetProperty("branchId").GetInt64().ShouldBe(branchA);
        otherBranch.New!.Value.GetProperty("branchId").GetInt64().ShouldBe(branchB);

        var otherPeriod = await ChooseAsync(branchB, periods[1]);
        otherPeriod.Type.ShouldBe(ActivityTypes.ChangeActiveFinancialPeriod);
        otherPeriod.PeriodId.ShouldBe(periods[1]);

        (await DuringAsync(async () => await OkAsync(await manager.SendAsync(HttpMethod.Put, "/api/v1/me/working-context", new { companyId, branchId = branchB, financialPeriodId = periods[1] })))).ShouldBeEmpty("choosing what one already has changes nothing and says nothing");
    }

    [Fact]
    public async Task A_persons_own_appearance_choices_are_recorded_as_the_values_they_are_not_as_text_with_values_inside_it()
    {
        var manager = await AdminPerson.CreateAsync(platform);
        const string Url = "/api/v1/settings/preferences";

        var chose = (await DuringAsync(async () => await OkAsync(await manager.SendAsync(HttpMethod.Put, Url, new { settings = new Dictionary<string, string> { ["appearance.mode"] = "dark" } })))).ShouldHaveSingleItem();
        chose.Type.ShouldBe(ActivityTypes.Create);
        (chose.Module, chose.Section, chose.Entity, chose.UserId).ShouldBe(("Settings", "Appearance", "UserPreference", manager.UserId));
        chose.New!.Value.GetProperty("settings").ValueKind.ShouldBe(JsonValueKind.Object, "an object to read and compare, not a string that holds one");
        chose.New!.Value.GetProperty("settings").StringProperty("appearance.mode").ShouldBe("dark");

        var changed = (await DuringAsync(async () => await OkAsync(await manager.SendAsync(HttpMethod.Put, Url, new { settings = new Dictionary<string, string> { ["appearance.mode"] = "light", ["typography.scale"] = "large" } })))).ShouldHaveSingleItem();
        changed.Type.ShouldBe(ActivityTypes.Update);
        changed.Old!.Value.GetProperty("settings").StringProperty("appearance.mode").ShouldBe("dark");
        changed.New!.Value.GetProperty("settings").StringProperty("typography.scale").ShouldBe("large");

        var reset = (await DuringAsync(async () => await OkAsync(await manager.SendAsync(HttpMethod.Delete, Url), HttpStatusCode.NoContent))).ShouldHaveSingleItem();
        reset.Type.ShouldBe(ActivityTypes.Delete);
        reset.Old!.Value.GetProperty("settings").ValueKind.ShouldBe(JsonValueKind.Object);
    }
}
