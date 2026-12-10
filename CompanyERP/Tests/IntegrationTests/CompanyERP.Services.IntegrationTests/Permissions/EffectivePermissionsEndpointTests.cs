using System.Text.Json;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Application.Security;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.Services.IntegrationTests.Permissions.PermissionsTestKit;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>
/// <c>GET /api/v1/administration/users/{id}/effective-permissions</c> and <c>GET /api/v1/me/effective-permissions</c>: what a person may do on every page, and what decides
/// it. What is shown is what is enforced: the allowed rows are exactly the permissions of the person's security snapshot, which every service enforces.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class EffectivePermissionsEndpointTests(PlatformFixture platform)
{
    private const string BranchView = PermissionCodes.Administration.Basic.Branches.Branch.View;

    private IServiceProvider Identity => platform.Identity.Services;

    private static JsonElement RowOf(JsonElement effective, string page, string action) =>
        effective.EnumerateArray().Single(row => row.StringProperty("page") == page && row.StringProperty("action") == action);

    private static string[] ViaOf(JsonElement row) => [.. row.GetProperty("via").EnumerateArray().Select(entry => entry.GetString()!)];

    private async Task<string[]> SnapshotPermissionsAsync(long userId) =>
        [.. (await TestAccounts.SnapshotOfAsync(platform, userId)).GetProperty("permissions").EnumerateArray().Select(permission => permission.GetString()!)];

    // --- what is shown is what is enforced ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_allowed_rows_are_exactly_the_permissions_of_the_persons_security_snapshot_whatever_gives_or_takes_them()
    {
        var admin = await AdministratorAsync(platform);
        var active = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Section, "view"), (AdministrationModule, "export"));
        var off = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "edit"), (YearPage, "reopen"));
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: [active, off]);
        await TestAccounts.SetRoleActiveAsync(Identity, off, active: false);
        var person = await Visitor.SignInAsync(platform, created);
        await SaveRuleAsync(admin, created.Id, BranchPage, "delete", "grant", "cover");
        await SaveRuleAsync(admin, created.Id, CompanyPage, "view", "deny", "restricted");
        await SaveRuleAsync(admin, created.Id, PermissionCodes.Administration.Basic.Roles.Menu, "all", "grant");

        var byAdmin = AllowedBy(await EffectiveAsync(admin, Effective(created.Id)));
        var byThePerson = AllowedBy(await EffectiveAsync(person, MyEffective));
        var theirPermissions = (await HeldByAsync(person)).Order(StringComparer.Ordinal).ToArray();
        var snapshot = await SnapshotPermissionsAsync(created.Id);

        byAdmin.ShouldNotBeEmpty();
        byAdmin.ShouldBe(snapshot, "the view and the snapshot are one decision");
        byThePerson.ShouldBe(snapshot);
        theirPermissions.ShouldBe(snapshot);
        byAdmin.ShouldNotContain(PermissionCodes.Administration.Basic.Companies.Company.View, "denied directly, whatever the roles say");
        byAdmin.ShouldNotContain(PermissionCodes.Administration.Basic.Companies.Company.Edit, "its role is switched off");
        byAdmin.ShouldContain(BranchView, "granted by the section's view");
        byAdmin.ShouldContain(PermissionCodes.Administration.Basic.Branches.Branch.Delete, "granted directly");
        byAdmin.ShouldContain(PermissionCodes.Administration.Basic.Roles.Role.Create, "granted directly on the menu for all");
    }

    [Fact]
    public async Task For_the_system_administrator_every_permission_of_the_catalog_is_allowed_through_the_role_and_the_snapshot_agrees()
    {
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator");
        var person = await Visitor.SignInAsync(platform, created);

        var rows = await EffectiveAsync(person, MyEffective);

        rows.EnumerateArray().ShouldAllBe(row => row.GetProperty("allowed").GetBoolean() && row.StringProperty("source") == "role");
        AllowedBy(rows).ShouldBe(await SnapshotPermissionsAsync(created.Id));
        AllowedBy(rows).ShouldBe([.. PermissionManifests.All.SelectMany(manifest => manifest.PermissionCodes()).Order(StringComparer.Ordinal)]);
        ViaOf(RowOf(rows, CompanyPage, "view")).ShouldBe(["System Administrator (on administration)"]);
    }

    [Fact]
    public async Task The_view_follows_a_change_at_once_there_is_no_cache()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: role.StringProperty("code")!);
        AllowedBy(await EffectiveAsync(admin, Effective(created.Id))).ShouldBeEmpty();

        var saved = await SaveRoleAsync(admin, UsersTestKit.IdOf(role), UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));
        AllowedBy(await EffectiveAsync(admin, Effective(created.Id))).ShouldBe([PermissionCodes.Administration.Basic.Companies.Company.View]);

        await SaveRoleAsync(admin, UsersTestKit.IdOf(role), VersionOf(saved));
        AllowedBy(await EffectiveAsync(admin, Effective(created.Id))).ShouldBeEmpty();
    }

    // --- the shape and the order ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task There_is_one_row_for_every_permission_of_the_catalog_with_the_agreed_fields_and_none_for_all()
    {
        var admin = await AdministratorAsync(platform);
        var id = UsersTestKit.IdOf(await UsersTestKit.CreateUserAsync(admin));

        var rows = await EffectiveAsync(admin, Effective(id));

        rows.ValueKind.ShouldBe(JsonValueKind.Array);
        rows.EnumerateArray().First().PropertyNames().ShouldBe(["page", "action", "allowed", "source", "via"]);
        rows.GetArrayLength().ShouldBe(PermissionManifests.All.Sum(manifest => manifest.PermissionCodes().Count));
        rows.EnumerateArray().Select(row => $"{row.StringProperty("page")}.{row.StringProperty("action")}").Order(StringComparer.Ordinal).ToArray()
            .ShouldBe([.. PermissionManifests.All.SelectMany(manifest => manifest.PermissionCodes()).Order(StringComparer.Ordinal)]);
        rows.EnumerateArray().ShouldNotContain(row => row.StringProperty("action") == "all");
        rows.EnumerateArray().ShouldAllBe(row => !row.GetProperty("allowed").GetBoolean() && row.StringProperty("source") == "none" && row.GetProperty("via").GetArrayLength() == 0);
    }

    [Fact]
    public async Task The_rows_are_in_the_order_of_the_menu_and_then_of_the_actions()
    {
        var admin = await AdministratorAsync(platform);
        var rows = await EffectiveAsync(admin, Effective(UsersTestKit.IdOf(await UsersTestKit.CreateUserAsync(admin))));

        var pages = rows.EnumerateArray().Select(row => row.StringProperty("page")!).Distinct().ToList();
        pages.ShouldBe([.. PermissionManifests.All.SelectMany(manifest => manifest.Nodes()).Where(node => node.Type == ManifestNodeType.Page).Select(node => node.Code)]);
        rows.EnumerateArray().Where(row => row.StringProperty("page") == CompanyPage).Select(row => row.StringProperty("action")).ShouldBe(["view", "create", "edit", "delete", "restore", "export", "print"]);
        rows.EnumerateArray().Where(row => row.StringProperty("page") == YearPage).Select(row => row.StringProperty("action")).ShouldBe(["view", "create", "edit", "delete", "restore", "open", "close", "lock", "reopen", "reopen-locked"]);
    }

    // --- the source and the words --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_role_is_named_by_its_name_and_by_the_node_it_grants_through_when_that_is_above_the_page()
    {
        var admin = await AdministratorAsync(platform);
        var accountant = await CreateRoleAsync(admin, "Accountant");
        var auditor = await CreateRoleAsync(admin, "Auditor");
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: [accountant.StringProperty("code")!, auditor.StringProperty("code")!]);
        await SaveRoleAsync(admin, UsersTestKit.IdOf(accountant), UsersTestKit.VersionOf(accountant), Grant(CompanyPage, "view"), Grant(PermissionCodes.Administration.Basic.Section, "edit"));
        await SaveRoleAsync(admin, UsersTestKit.IdOf(auditor), UsersTestKit.VersionOf(auditor), Grant(PermissionCodes.Administration.Basic.Section, "view"));

        var rows = await EffectiveAsync(admin, Effective(created.Id));

        var view = RowOf(rows, CompanyPage, "view");
        view.GetProperty("allowed").GetBoolean().ShouldBeTrue();
        view.StringProperty("source").ShouldBe("role");
        ViaOf(view).ShouldBe(["Accountant", $"Auditor (on {PermissionCodes.Administration.Basic.Section})"]);
        ViaOf(RowOf(rows, CompanyPage, "edit")).ShouldBe([$"Accountant (on {PermissionCodes.Administration.Basic.Section})"]);
        RowOf(rows, CompanyPage, "delete").GetProperty("allowed").GetBoolean().ShouldBeFalse();
        RowOf(rows, CompanyPage, "delete").StringProperty("source").ShouldBe("none");
    }

    [Fact]
    public async Task A_direct_grant_and_a_direct_denial_name_the_node_they_were_written_on_and_the_reason()
    {
        var admin = await AdministratorAsync(platform);
        var role = await TestAccounts.CreateRoleAsync(Identity, (AdministrationModule, "all"));
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: role);
        await SaveRuleAsync(admin, created.Id, PermissionCodes.Administration.Basic.Branches.Menu, "all", "deny", "left the branch");
        await SaveRuleAsync(admin, created.Id, CompanyPage, "view", "grant");
        await SaveRuleAsync(admin, created.Id, CompanyPage, "edit", "grant", "needs it for the audit");

        var rows = await EffectiveAsync(admin, Effective(created.Id));

        var denied = RowOf(rows, BranchPage, "view");
        denied.GetProperty("allowed").GetBoolean().ShouldBeFalse();
        denied.StringProperty("source").ShouldBe("direct-deny");
        ViaOf(denied).ShouldBe([$"{PermissionCodes.Administration.Basic.Branches.Menu}: left the branch"]);

        var granted = RowOf(rows, CompanyPage, "edit");
        granted.StringProperty("source").ShouldBe("direct-grant");
        ViaOf(granted).ShouldBe([$"{CompanyPage}: needs it for the audit"]);
        ViaOf(RowOf(rows, CompanyPage, "view")).ShouldBe([CompanyPage], "no reason given, so only the node");
        RowOf(rows, CompanyPage, "delete").StringProperty("source").ShouldBe("role");
    }

    [Fact]
    public async Task A_role_that_is_switched_off_is_not_a_source()
    {
        var admin = await AdministratorAsync(platform);
        var role = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "view"));
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: role);
        await TestAccounts.SetRoleActiveAsync(Identity, role, active: false);

        var row = RowOf(await EffectiveAsync(admin, Effective(created.Id)), CompanyPage, "view");

        row.GetProperty("allowed").GetBoolean().ShouldBeFalse();
        row.StringProperty("source").ShouldBe("none");
    }

    [Fact]
    public async Task A_person_whose_account_is_switched_off_still_shows_what_their_roles_and_rules_give_the_account_is_a_separate_gate()
    {
        var admin = await AdministratorAsync(platform);
        var role = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "view"));
        var created = await TestAccounts.CreateUserAsync(Identity, null, false, active: false, role);

        AllowedBy(await EffectiveAsync(admin, Effective(created.Id))).ShouldBe([PermissionCodes.Administration.Basic.Companies.Company.View]);
        (await SnapshotPermissionsAsync(created.Id)).ShouldBeEmpty("whatever the roles say, a switched-off account may do nothing");
    }

    // --- who may ask and about whom --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_who_does_not_exist_or_was_deleted_or_is_the_platforms_own_identity_is_a_404()
    {
        var admin = await AdministratorAsync(platform);
        var gone = await UsersTestKit.CreateUserAsync(admin);
        (await admin.IdentityDeleteAsync(UsersTestKit.Url(UsersTestKit.IdOf(gone)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var id in new[] { long.MaxValue, UsersTestKit.IdOf(gone), CompanyERP.SharedKernel.Identity.SystemIdentity.SystemUserId })
        {
            using var response = await admin.IdentityGetAsync(Effective(id));

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, Id(id));
            (await CodeAsync(response)).ShouldBe("user.not_found");
        }
    }

    [Fact]
    public async Task Looking_is_never_refused_a_caller_with_no_company_sees_the_effective_permissions_of_a_person_who_has_one()
    {
        var admin = await AdministratorAsync(platform);
        var theirs = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await UsersTestKit.WithAsync(platform, (AccessPage, "view"));
        var person = await UsersTestKit.CreateUserAsync(admin);
        await TestAccounts.GiveAccessAsync(Identity, UsersTestKit.IdOf(person), theirs);

        (await EffectiveAsync(caller, Effective(UsersTestKit.IdOf(person)))).GetArrayLength().ShouldBeGreaterThan(0);
    }

    // --- what is added to the catalog later ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_grant_on_a_module_covers_a_page_added_to_the_catalog_later_and_the_snapshot_the_catalog_and_the_view_all_agree_about_it()
    {
        var moduleRole = await TestAccounts.CreateRoleAsync(Identity, (AdministrationModule, "all"));
        var pageRole = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "all"));
        var viaModule = await TestAccounts.CreateUserAsync(Identity, roleCodes: moduleRole);
        var viaPage = await TestAccounts.CreateUserAsync(Identity, roleCodes: pageRole);
        var code = $"{PermissionCodes.Administration.Basic.Companies.Menu}.audit-{Guid.NewGuid():N}";

        var (moduleHolder, pageHolder, moduleSnapshot, catalog, grantable) = await TransactionalHelpers.InARolledBackTransactionAsync(
            Identity,
            TransactionalHelpers.EveryoneIs(1000, $"{code}.view", $"{code}.approve"),
            async (provider, db) =>
            {
                // A page is added to the catalog the way the migrator does it when a module's manifest gains one.
                var menu = await db.PermissionNodes.SingleAsync(node => node.Code == PermissionCodes.Administration.Basic.Companies.Menu, Ct);
                var page = PermissionNode.Create(NodeType.Page, code, "Company audit", menu.Id, null, "/administration/company-audit", 9, false);
                db.PermissionNodes.Add(page);
                var view = await db.PermissionActions.SingleAsync(action => action.Code == "view", Ct);
                var approve = await db.PermissionActions.SingleAsync(action => action.Code == "approve", Ct);
                db.PermissionEntries.AddRange(PermissionEntry.Create(page.Id, view.Id, $"{code}.view"), PermissionEntry.Create(page.Id, approve.Id, $"{code}.approve"));
                await db.SaveChangesAsync(Ct);

                var effective = provider.GetRequiredService<IHandler<GetUserEffectivePermissionsQuery, IReadOnlyList<EffectivePermissionRow>>>();
                var forModule = (await effective.HandleAsync(new GetUserEffectivePermissionsQuery(viaModule.Id), Ct)).Value;
                var forPage = (await effective.HandleAsync(new GetUserEffectivePermissionsQuery(viaPage.Id), Ct)).Value;
                var snapshot = (await provider.GetRequiredService<IHandler<GetSecuritySnapshotQuery, SecuritySnapshot>>().HandleAsync(new GetSecuritySnapshotQuery(viaModule.Id), Ct)).Value;
                var listed = (await provider.GetRequiredService<IHandler<GetPermissionCatalogQuery, PermissionCatalog>>().HandleAsync(new GetPermissionCatalogQuery(false), Ct)).Value;

                // And a role can be given the new page's action, but not an action it does not offer.
                var save = provider.GetRequiredService<IHandler<SaveRolePermissionsCommand, RolePermissions>>();
                var roleId = await db.Roles.Where(role => role.Code == moduleRole).Select(role => role.Id).SingleAsync(Ct);
                var version = (await provider.GetRequiredService<IHandler<GetRolePermissionsQuery, RolePermissions>>().HandleAsync(new GetRolePermissionsQuery(roleId), Ct)).Value.Version;
                var given = await save.HandleAsync(new SaveRolePermissionsCommand(roleId, version, [new GrantItem(code, "approve")]), Ct);
                var refused = await save.HandleAsync(new SaveRolePermissionsCommand(roleId, given.IsSuccess ? given.Value.Version : version, [new GrantItem(code, "export")]), Ct);

                return (forModule, forPage, snapshot, listed, (given, refused));
            });

        moduleHolder.Single(row => row.Page == code && row.Action == "view").Allowed.ShouldBeTrue("the module grant covers a page that did not exist when it was given");
        moduleHolder.Single(row => row.Page == code && row.Action == "approve").Allowed.ShouldBeTrue();
        moduleHolder.Single(row => row.Page == code && row.Action == "view").Via.ShouldBe([$"A test role (on {AdministrationModule})"]);
        moduleHolder.Where(row => row.Page == code).Select(row => row.Action).ShouldBe(["view", "approve"]);

        pageHolder.Where(row => row.Page == code).ShouldAllBe(row => !row.Allowed, "a grant on the page beside it does not reach it");

        moduleSnapshot.Permissions.ShouldContain($"{code}.view");
        moduleSnapshot.Permissions.ShouldContain($"{code}.approve");
        moduleHolder.Where(row => row.Allowed).Select(row => $"{row.Page}.{row.Action}").Order(StringComparer.Ordinal).ToArray().ShouldBe(moduleSnapshot.Permissions);

        var listedPage = catalog.Nodes.Single(node => node.Code == code);
        listedPage.Type.ShouldBe("page");
        listedPage.ParentCode.ShouldBe(PermissionCodes.Administration.Basic.Companies.Menu);
        listedPage.Actions.ShouldBe(["view", "approve", "all"]);
        catalog.Nodes.Single(node => node.Code == PermissionCodes.Administration.Basic.Companies.Menu).Actions.ShouldContain("approve");
        catalog.Actions.Select(action => action.Code).ShouldContain("approve");

        grantable.given.IsSuccess.ShouldBeTrue("an action the new page offers can be granted on it");
        grantable.refused.Error.Code.ShouldBe("permissions.invalid_action", "and one it does not offer cannot");
    }
}
