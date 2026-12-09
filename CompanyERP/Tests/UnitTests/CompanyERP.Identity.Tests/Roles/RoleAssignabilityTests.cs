using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;

namespace CompanyERP.Identity.Tests.Roles;

/// <summary>Nobody gives a role that grants something they do not hold themselves. Worked out with the one evaluator, on the real catalog of the real manifests.</summary>
public sealed class RoleAssignabilityTests
{
    private static readonly PermissionCatalogView Catalog = CatalogOf(PermissionManifests.All);

    private static long NodeId(string code) => Nodes[code].Id;

    private static readonly Dictionary<string, CatalogNodeInfo> Nodes = BuildNodes(PermissionManifests.All);

    private static Dictionary<string, CatalogNodeInfo> BuildNodes(IEnumerable<PermissionManifest> manifests)
    {
        var nodes = new Dictionary<string, CatalogNodeInfo>();
        long next = 1;
        foreach (var node in manifests.SelectMany(manifest => manifest.Nodes()))
        {
            nodes[node.Code] = new CatalogNodeInfo(
                next++,
                node.ParentCode is null ? null : nodes[node.ParentCode].Id,
                node.Type switch
                {
                    ManifestNodeType.Module => NodeType.Module,
                    ManifestNodeType.Section => NodeType.Section,
                    ManifestNodeType.Menu => NodeType.Menu,
                    _ => NodeType.Page,
                },
                node.Code,
                true);
        }

        return nodes;
    }

    private static PermissionCatalogView CatalogOf(IEnumerable<PermissionManifest> manifests)
    {
        var nodes = BuildNodes(manifests);
        var permissions = manifests
            .SelectMany(manifest => manifest.Nodes())
            .Where(node => node.Type == ManifestNodeType.Page)
            .SelectMany(page => page.Actions.Select(action => new CatalogPermissionInfo(nodes[page.Code].Id, action, $"{page.Code}.{action}", true)))
            .ToList();
        return new PermissionCatalogView(nodes.Values, permissions);
    }

    private static RoleGrants Role(long id, params (string Node, string Action)[] grants) =>
        new(id, $"role-{id}", [.. grants.Select(grant => new RoleGrantInfo($"role-{id}", NodeId(grant.Node), grant.Action))]);

    private static SecuritySnapshot Caller(params string[] permissions) =>
        new(1, "caller", "Caller", true, false, 1, [.. permissions.Order(StringComparer.Ordinal)], []);

    private static string[] EverythingIn(string nodeCode) =>
        [.. Catalog.Permissions.Where(permission => permission.Code.StartsWith(nodeCode + ".", StringComparison.Ordinal)).Select(permission => permission.Code)];

    [Fact]
    public void A_role_that_grants_nothing_can_be_given_by_anyone_who_is_signed_in()
    {
        var empty = Role(1);

        RoleAssignability.GrantedCodes(Catalog, empty).ShouldBeEmpty();
        RoleAssignability.CanAssign(Catalog, empty, Caller()).ShouldBeTrue();
    }

    [Fact]
    public void Without_a_caller_nothing_can_be_given()
    {
        RoleAssignability.CanAssign(Catalog, Role(1), caller: null).ShouldBeFalse();
        RoleAssignability.Assignable(Catalog, [Role(1)], caller: null).ShouldBeEmpty();
    }

    [Fact]
    public void A_role_is_assignable_when_the_caller_holds_every_permission_it_grants()
    {
        var role = Role(1, (PermissionCodes.Administration.Basic.Companies.Company.Page, PermissionActions.View));

        RoleAssignability.GrantedCodes(Catalog, role).ShouldBe([PermissionCodes.Administration.Basic.Companies.Company.View]);
        RoleAssignability.CanAssign(Catalog, role, Caller(PermissionCodes.Administration.Basic.Companies.Company.View)).ShouldBeTrue();
        RoleAssignability.CanAssign(Catalog, role, Caller(PermissionCodes.Administration.Basic.Companies.Company.Edit)).ShouldBeFalse();
        RoleAssignability.CanAssign(Catalog, role, Caller()).ShouldBeFalse();
    }

    [Fact]
    public void A_role_that_grants_a_whole_module_needs_every_permission_of_the_module()
    {
        var role = Role(1, (PermissionCodes.Administration.Module, PermissionActions.All));
        var everything = EverythingIn(PermissionCodes.Administration.Module);

        RoleAssignability.GrantedCodes(Catalog, role).ShouldBe([.. everything.Order(StringComparer.Ordinal)]);
        RoleAssignability.CanAssign(Catalog, role, Caller(everything)).ShouldBeTrue();
        RoleAssignability.CanAssign(Catalog, role, Caller([.. everything.Skip(1)])).ShouldBeFalse("one permission short");
    }

    [Fact]
    public void A_role_granting_one_action_everywhere_in_a_section_needs_that_action_on_every_page_of_it()
    {
        var role = Role(1, (PermissionCodes.Administration.Basic.Section, PermissionActions.View));
        var views = Catalog.Permissions.Where(permission => permission.Code.StartsWith(PermissionCodes.Administration.Basic.Section + ".", StringComparison.Ordinal) && permission.ActionCode == PermissionActions.View).Select(permission => permission.Code).ToArray();

        views.Length.ShouldBeGreaterThan(3);
        RoleAssignability.CanAssign(Catalog, role, Caller(views)).ShouldBeTrue();
        RoleAssignability.CanAssign(Catalog, role, Caller(views.Skip(1).ToArray())).ShouldBeFalse();
    }

    [Fact]
    public void A_permission_beyond_what_a_role_grants_does_not_matter()
    {
        var role = Role(1, (PermissionCodes.Administration.Basic.Roles.Role.Page, PermissionActions.View));

        RoleAssignability.CanAssign(Catalog, role, Caller(PermissionCodes.Administration.Basic.Roles.Role.View, PermissionCodes.Administration.Basic.Roles.Role.Delete, PermissionCodes.Settings.LoginPage.Edit)).ShouldBeTrue();
    }

    [Fact]
    public void A_permission_that_is_switched_off_in_the_catalog_is_not_one_the_role_grants_so_it_need_not_be_held()
    {
        var permissions = Catalog.Permissions
            .Select(permission => permission.Code == PermissionCodes.Administration.Basic.Companies.Company.Delete ? permission with { IsActive = false } : permission)
            .ToList();
        var disabled = new PermissionCatalogView(Nodes.Values, permissions);
        var role = Role(1, (PermissionCodes.Administration.Basic.Companies.Company.Page, PermissionActions.All));

        RoleAssignability.GrantedCodes(disabled, role).ShouldNotContain(PermissionCodes.Administration.Basic.Companies.Company.Delete);
        RoleAssignability.GrantedCodes(Catalog, role).ShouldContain(PermissionCodes.Administration.Basic.Companies.Company.Delete);
    }

    [Fact]
    public void Each_role_is_judged_on_its_own_grants_and_the_assignable_ones_are_listed()
    {
        var view = Role(1, (PermissionCodes.Administration.Basic.Companies.Company.Page, PermissionActions.View));
        var edit = Role(2, (PermissionCodes.Administration.Basic.Companies.Company.Page, PermissionActions.Edit));
        var both = Role(3, (PermissionCodes.Administration.Basic.Companies.Company.Page, PermissionActions.View), (PermissionCodes.Administration.Basic.Companies.Company.Page, PermissionActions.Edit));
        var nothing = Role(4);

        var assignable = RoleAssignability.Assignable(Catalog, [view, edit, both, nothing], Caller(PermissionCodes.Administration.Basic.Companies.Company.View));

        assignable.Order().ShouldBe([1, 4]);
    }

    [Fact]
    public void The_system_administrator_role_can_be_given_only_by_someone_who_holds_everything_it_grants()
    {
        var administrator = new RoleGrants(
            1,
            SystemRoles.SystemAdministrator,
            [.. PermissionManifests.All.Select(manifest => new RoleGrantInfo(SystemRoles.SystemAdministrator, NodeId(manifest.ModuleCode), ActionCodes.All))]);
        var everything = Catalog.Permissions.Select(permission => permission.Code).ToArray();

        RoleAssignability.CanAssign(Catalog, administrator, Caller(everything)).ShouldBeTrue();
        RoleAssignability.CanAssign(Catalog, administrator, Caller(everything.Skip(1).ToArray())).ShouldBeFalse();
        RoleAssignability.CanAssign(Catalog, administrator, Caller(EverythingIn(PermissionCodes.Administration.Module))).ShouldBeFalse("a module administrator cannot make a system administrator");
    }
}
