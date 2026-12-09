using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Organization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.Services.IntegrationTests.UsersTestKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET /api/v1/administration/users/{id}/access</c>: the access page of a person as a form model: their roles, companies and branches, and what the person asking may
/// offer. A caller who lacks permissions or a company must see exactly that on the form, so the screen never has to guess.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class UserAccessFormTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    private static string Access(long id) => Url(id, "access");

    private static async Task<JsonElement> FormAsync(Visitor caller, long userId)
    {
        using var response = await caller.IdentityGetAsync(Access(userId));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static JsonElement Role(JsonElement form, string code) => form.GetProperty("roles").EnumerateArray().Single(role => role.StringProperty("code") == code);

    private static JsonElement? Company(JsonElement form, long id) =>
        form.GetProperty("companies").EnumerateArray().Where(company => company.GetProperty("id").GetInt64() == id).Cast<JsonElement?>().FirstOrDefault();

    private static JsonElement Branch(JsonElement company, long id) => company.GetProperty("branches").EnumerateArray().Single(branch => branch.GetProperty("id").GetInt64() == id);

    /// <summary>Someone who may view and edit access, and holds the permissions given (so those are the roles they may give).</summary>
    private async Task<Visitor> CallerWithAsync(params (string Page, string Action)[] permissions) =>
        await WithAsync(platform, [AccessPermission("view"), AccessPermission("edit"), UserPermission("view"), .. permissions]);

    // --- the shape ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_form_has_the_agreed_shape_and_the_version_of_the_persons_record()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        await TestAccounts.CreateBranchAsync(platform, company);
        var person = await CreateUserAsync(admin);
        await TestAccounts.GiveAccessAsync(Identity, IdOf(person), company);
        using var detail = await admin.IdentityGetAsync(Url(IdOf(person)));
        var version = VersionOf(await detail.ReadJsonAsync());

        var form = await FormAsync(admin, IdOf(person));

        form.PropertyNames().ShouldBe(["version", "hasAllCompanies", "roles", "companies", "defaultCompanyId", "defaultBranchId"]);
        form.GetProperty("version").GetInt64().ShouldBe(version, "the version of the form is the version of the person's record");
        form.GetProperty("hasAllCompanies").GetBoolean().ShouldBeFalse();
        form.GetProperty("roles").EnumerateArray().First().PropertyNames().ShouldBe(["id", "code", "name", "isSystem", "isActive", "assigned", "assignable"]);
        var shown = Company(form, company)!.Value;
        shown.PropertyNames().ShouldBe(["id", "code", "name", "isActive", "assigned", "allBranches", "assignable", "branches"]);
        shown.GetProperty("branches").EnumerateArray().First().PropertyNames().ShouldBe(["id", "code", "name", "isActive", "assigned", "assignable"]);
        form.GetProperty("defaultCompanyId").ValueKind.ShouldBe(JsonValueKind.Null);
        form.GetProperty("defaultBranchId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task The_version_on_the_form_is_the_row_version_in_the_database()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);

        var form = await FormAsync(admin, IdOf(person));

        var stored = await TestAccounts.ReadAsync(Identity, db => db.Users.Where(user => user.Id == IdOf(person)).Select(user => EF.Property<uint>(user, "xmin")).SingleAsync(Ct));
        form.GetProperty("version").GetInt64().ShouldBe(stored);
    }

    [Fact]
    public async Task Reading_the_form_does_not_change_the_version_however_often_it_is_read()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);

        var first = (await FormAsync(admin, IdOf(person))).GetProperty("version").GetInt64();
        var second = (await FormAsync(admin, IdOf(person))).GetProperty("version").GetInt64();

        second.ShouldBe(first);
    }

    // --- the roles -----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_live_role_is_listed_by_name_with_whether_the_person_has_it_and_a_deleted_role_is_not()
    {
        var admin = await AdministratorAsync(platform);
        var held = await TestAccounts.CreateRoleAsync(Identity);
        var free = await TestAccounts.CreateRoleAsync(Identity);
        var off = await TestAccounts.CreateRoleAsync(Identity);
        var deleted = await TestAccounts.CreateRoleAsync(Identity);
        await TestAccounts.SetRoleActiveAsync(Identity, off, active: false);
        var person = await TestAccounts.CreateUserAsync(Identity, roleCodes: held);
        await DeleteRoleAsync(deleted);

        var form = await FormAsync(admin, person.Id);

        Role(form, held).GetProperty("assigned").GetBoolean().ShouldBeTrue();
        Role(form, free).GetProperty("assigned").GetBoolean().ShouldBeFalse();
        Role(form, off).GetProperty("isActive").GetBoolean().ShouldBeFalse("a switched-off role is listed and says so");
        form.GetProperty("roles").EnumerateArray().Select(role => role.StringProperty("code")).ShouldNotContain(deleted);
        var names = form.GetProperty("roles").EnumerateArray().Select(role => role.StringProperty("name")!).ToList();
        names.ShouldBe([.. names.Order(StringComparer.Ordinal)], "ordered by name");
        Role(form, "system-administrator").GetProperty("isSystem").GetBoolean().ShouldBeTrue();
    }

    private async Task DeleteRoleAsync(string code)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompanyERP.Identity.Infrastructure.Persistence.IdentityDbContext>();
        db.Roles.Remove(await db.Roles.SingleAsync(role => role.Code == code, Ct));
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_role_is_assignable_when_the_caller_holds_every_permission_it_grants_and_not_otherwise()
    {
        var small = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var same = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Companies.Company.Page, "view"), (PermissionCodes.Administration.Basic.Companies.Company.Page, "edit"));
        var bigger = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Companies.Company.Page, "view"), (PermissionCodes.Administration.Basic.Companies.Company.Page, "delete"));
        var nothing = await TestAccounts.CreateRoleAsync(Identity);
        var caller = await CallerWithAsync((PermissionCodes.Administration.Basic.Companies.Company.Page, "view"), (PermissionCodes.Administration.Basic.Companies.Company.Page, "edit"));
        var person = await TestAccounts.CreateUserAsync(Identity);

        var form = await FormAsync(caller, person.Id);

        Role(form, small).GetProperty("assignable").GetBoolean().ShouldBeTrue();
        Role(form, same).GetProperty("assignable").GetBoolean().ShouldBeTrue();
        Role(form, bigger).GetProperty("assignable").GetBoolean().ShouldBeFalse("it grants delete, which the caller does not hold");
        Role(form, nothing).GetProperty("assignable").GetBoolean().ShouldBeTrue("a role that grants nothing is nobody's escalation");
        Role(form, "system-administrator").GetProperty("assignable").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_caller_who_is_a_system_administrator_may_give_every_role_including_the_system_administrator_role()
    {
        var admin = await AdministratorAsync(platform);
        var person = await TestAccounts.CreateUserAsync(Identity);

        var form = await FormAsync(admin, person.Id);

        form.GetProperty("roles").EnumerateArray().ShouldAllBe(role => role.GetProperty("assignable").GetBoolean());
    }

    [Fact]
    public async Task A_role_the_person_has_that_the_caller_may_not_give_is_shown_assigned_and_not_assignable()
    {
        var big = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Companies.Company.Page, "delete"));
        var caller = await CallerWithAsync();
        var person = await TestAccounts.CreateUserAsync(Identity, roleCodes: big);

        var role = Role(await FormAsync(caller, person.Id), big);

        role.GetProperty("assigned").GetBoolean().ShouldBeTrue();
        role.GetProperty("assignable").GetBoolean().ShouldBeFalse();
    }

    // --- the companies -------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_caller_with_every_company_is_offered_every_company_that_is_not_deleted_and_each_is_assignable()
    {
        var admin = await AdministratorAsync(platform);
        var on = await TestAccounts.CreateCompanyAsync(platform);
        var off = await TestAccounts.CreateCompanyAsync(platform, isActive: false);
        var gone = await TestAccounts.CreateCompanyAsync(platform);
        await TestAccounts.ApplyOrgEventsAsync(platform, TestAccounts.CompanyEvent(gone, OrgChangeKind.Deleted, isDeleted: true));
        var person = await TestAccounts.CreateUserAsync(Identity);

        var form = await FormAsync(admin, person.Id);

        Company(form, on)!.Value.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        Company(form, on)!.Value.GetProperty("assignable").GetBoolean().ShouldBeTrue();
        Company(form, on)!.Value.GetProperty("assigned").GetBoolean().ShouldBeFalse();
        Company(form, off)!.Value.GetProperty("isActive").GetBoolean().ShouldBeFalse("a switched-off company is offered and says so");
        Company(form, gone).ShouldBeNull("a deleted company is not offered");
    }

    [Fact]
    public async Task What_the_person_has_is_marked_assigned_with_every_branch_or_with_the_branches_they_were_given()
    {
        var admin = await AdministratorAsync(platform);
        var whole = await TestAccounts.CreateCompanyAsync(platform);
        var wholeBranch = await TestAccounts.CreateBranchAsync(platform, whole);
        var partial = await TestAccounts.CreateCompanyAsync(platform);
        var given = await TestAccounts.CreateBranchAsync(platform, partial);
        var notGiven = await TestAccounts.CreateBranchAsync(platform, partial);
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, whole);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, partial, given);

        var form = await FormAsync(admin, person.Id);

        var all = Company(form, whole)!.Value;
        all.GetProperty("assigned").GetBoolean().ShouldBeTrue();
        all.GetProperty("allBranches").GetBoolean().ShouldBeTrue();
        Branch(all, wholeBranch).GetProperty("assigned").GetBoolean().ShouldBeTrue("every branch, so each branch is marked");

        var some = Company(form, partial)!.Value;
        some.GetProperty("assigned").GetBoolean().ShouldBeTrue();
        some.GetProperty("allBranches").GetBoolean().ShouldBeFalse();
        Branch(some, given).GetProperty("assigned").GetBoolean().ShouldBeTrue();
        Branch(some, notGiven).GetProperty("assigned").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_branch_deleted_at_its_source_is_not_offered_unless_the_person_has_it()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var offered = await TestAccounts.CreateBranchAsync(platform, company);
        var heldButDeleted = await TestAccounts.CreateBranchAsync(platform, company);
        var deleted = await TestAccounts.CreateBranchAsync(platform, company);
        var off = await TestAccounts.CreateBranchAsync(platform, company, isActive: false);
        await TestAccounts.ApplyOrgEventsAsync(
            platform,
            TestAccounts.BranchEvent(heldButDeleted, company, OrgChangeKind.Deleted, isDeleted: true),
            TestAccounts.BranchEvent(deleted, company, OrgChangeKind.Deleted, isDeleted: true));
        var person = await TestAccounts.CreateUserAsync(Identity);
        await TestAccounts.GiveAccessAsync(Identity, person.Id, company, heldButDeleted);

        var shown = Company(await FormAsync(admin, person.Id), company)!.Value;

        var ids = shown.GetProperty("branches").EnumerateArray().Select(branch => branch.GetProperty("id").GetInt64()).ToList();
        ids.ShouldContain(offered);
        ids.ShouldContain(heldButDeleted);
        ids.ShouldContain(off);
        ids.ShouldNotContain(deleted);
        Branch(shown, off).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        Branch(shown, heldButDeleted).GetProperty("isActive").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_caller_is_offered_their_own_companies_and_those_the_person_has_and_nothing_else()
    {
        var admin = await AdministratorAsync(platform);
        var mine = await TestAccounts.CreateCompanyAsync(platform);
        var shared = await TestAccounts.CreateCompanyAsync(platform);
        var theirsOnly = await TestAccounts.CreateCompanyAsync(platform);
        var nobodys = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await CallerWithAsync();
        await TestAccounts.GiveAccessAsync(Identity, caller.User.Id, mine);
        await TestAccounts.GiveAccessAsync(Identity, caller.User.Id, shared);
        var person = await CreateUserAsync(admin);
        await TestAccounts.GiveAccessAsync(Identity, IdOf(person), shared);
        await TestAccounts.GiveAccessAsync(Identity, IdOf(person), theirsOnly);

        var form = await FormAsync(caller, IdOf(person));

        Company(form, mine)!.Value.GetProperty("assignable").GetBoolean().ShouldBeTrue();
        Company(form, mine)!.Value.GetProperty("assigned").GetBoolean().ShouldBeFalse();
        Company(form, shared)!.Value.GetProperty("assignable").GetBoolean().ShouldBeTrue();
        Company(form, shared)!.Value.GetProperty("assigned").GetBoolean().ShouldBeTrue();
        Company(form, theirsOnly)!.Value.GetProperty("assignable").GetBoolean().ShouldBeFalse("the person has it, the caller does not");
        Company(form, theirsOnly)!.Value.GetProperty("assigned").GetBoolean().ShouldBeTrue();
        Company(form, nobodys).ShouldBeNull("neither has it: not the caller's to offer");
    }

    [Fact]
    public async Task A_caller_with_some_branches_of_a_company_can_give_only_those_and_the_form_says_which()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var mine = await TestAccounts.CreateBranchAsync(platform, company);
        var notMine = await TestAccounts.CreateBranchAsync(platform, company);
        var caller = await CallerWithAsync();
        await TestAccounts.GiveAccessAsync(Identity, caller.User.Id, company, mine);
        var person = await CreateUserAsync(admin);

        var shown = Company(await FormAsync(caller, IdOf(person)), company)!.Value;

        Branch(shown, mine).GetProperty("assignable").GetBoolean().ShouldBeTrue();
        Branch(shown, notMine).GetProperty("assignable").GetBoolean().ShouldBeFalse();
        shown.GetProperty("assignable").GetBoolean().ShouldBeTrue("the company is in the caller's scope");
    }

    [Fact]
    public async Task A_caller_with_every_branch_of_a_company_can_give_each_branch_of_it()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var first = await TestAccounts.CreateBranchAsync(platform, company);
        var second = await TestAccounts.CreateBranchAsync(platform, company);
        var caller = await CallerWithAsync();
        await TestAccounts.GiveAccessAsync(Identity, caller.User.Id, company);

        var shown = Company(await FormAsync(caller, IdOf(await CreateUserAsync(admin))), company)!.Value;

        Branch(shown, first).GetProperty("assignable").GetBoolean().ShouldBeTrue();
        Branch(shown, second).GetProperty("assignable").GetBoolean().ShouldBeTrue();
    }

    // --- a person who has every company ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_with_every_company_shows_every_company_assigned_and_none_assignable()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);

        var form = await FormAsync(admin, admin.User.Id);

        form.GetProperty("hasAllCompanies").GetBoolean().ShouldBeTrue();
        var shown = Company(form, company)!.Value;
        shown.GetProperty("assigned").GetBoolean().ShouldBeTrue();
        shown.GetProperty("allBranches").GetBoolean().ShouldBeTrue();
        shown.GetProperty("assignable").GetBoolean().ShouldBeFalse("their companies are not edited");
        Branch(shown, branch).GetProperty("assigned").GetBoolean().ShouldBeTrue();
        Branch(shown, branch).GetProperty("assignable").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_caller_who_does_not_have_every_company_sees_only_their_own_on_the_page_of_a_person_who_has_them_all()
    {
        var admin = await AdministratorAsync(platform);
        var mine = await TestAccounts.CreateCompanyAsync(platform);
        var other = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await CallerWithAsync();
        await TestAccounts.GiveAccessAsync(Identity, caller.User.Id, mine);

        var form = await FormAsync(caller, admin.User.Id);

        form.GetProperty("hasAllCompanies").GetBoolean().ShouldBeTrue();
        Company(form, mine).ShouldNotBeNull();
        Company(form, other).ShouldBeNull("the names of companies are not a thing to hand to somebody who may not see them");
    }

    // --- where they start ------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_defaults_are_shown_only_while_they_are_still_the_persons()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var person = await CreateUserAsync(admin);
        await TestAccounts.GiveAccessAsync(Identity, IdOf(person), company);
        var form = await FormAsync(admin, IdOf(person));

        using (var saved = await admin.IdentityPutAsync(Access(IdOf(person)), new
        {
            version = form.GetProperty("version").GetInt64(),
            roleIds = Array.Empty<long>(),
            companies = new[] { new { companyId = company, allBranches = true, branchIds = Array.Empty<long>() } },
            defaultCompanyId = company,
            defaultBranchId = branch,
        }))
        {
            saved.StatusCode.ShouldBe(HttpStatusCode.OK);
            var after = await saved.ReadJsonAsync();
            after.GetProperty("defaultCompanyId").GetInt64().ShouldBe(company);
            after.GetProperty("defaultBranchId").GetInt64().ShouldBe(branch);
        }

        // The person's access to the company is taken away behind the form's back: the stored default is not theirs any more, and the form does not offer it again.
        await RemoveAccessAsync(IdOf(person));

        var later = await FormAsync(admin, IdOf(person));
        later.GetProperty("defaultCompanyId").ValueKind.ShouldBe(JsonValueKind.Null);
        later.GetProperty("defaultBranchId").ValueKind.ShouldBe(JsonValueKind.Null);
        later.GetProperty("version").GetInt64().ShouldNotBe(form.GetProperty("version").GetInt64());
    }

    private async Task RemoveAccessAsync(long userId)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompanyERP.Identity.Infrastructure.Persistence.IdentityDbContext>();
        db.UserOrgAccess.RemoveRange(await db.UserOrgAccess.Where(row => row.UserId == userId).ToListAsync(Ct));
        await db.SaveChangesAsync(Ct);
    }

    // --- who may look --------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_system_identity_has_no_page_and_a_person_who_was_deleted_has_none_either()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        (await admin.IdentityDeleteAsync(Url(IdOf(person)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var system = await admin.IdentityGetAsync(Access(1));
        system.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var deleted = await admin.IdentityGetAsync(Access(IdOf(person)));
        deleted.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(deleted)).ShouldBe("user.not_found");
    }

    [Fact]
    public async Task The_page_never_carries_a_password_or_a_hash()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);

        using var response = await admin.IdentityGetAsync(Access(IdOf(person)));
        var text = await response.Content.ReadAsStringAsync(Ct);

        text.ShouldNotContain("hash", Case.Insensitive);
        text.ShouldNotContain("password", Case.Insensitive);
    }
}
