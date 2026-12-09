using System.Reflection;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Domain.Authorization;

namespace CompanyERP.Identity.Tests.Authorization;

/// <summary>The manifests describe each module's permissions once; these tests keep them well-formed and keep the code constants honest.</summary>
public sealed class ManifestTests
{
    private static readonly string[] BusinessSections = ["basic", "activity", "report", "settings"];

    public static TheoryData<string> Modules => [.. PermissionManifests.All.Select(manifest => manifest.ModuleCode)];

    private static PermissionManifest Manifest(string module) => PermissionManifests.All.Single(manifest => manifest.ModuleCode == module);

    [Fact]
    public void Codes_are_unique_across_every_module()
    {
        var codes = PermissionManifests.All.SelectMany(manifest => manifest.Nodes()).Select(node => node.Code).ToList();

        codes.Distinct().Count().ShouldBe(codes.Count);
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Every_code_is_its_parents_code_and_its_key(string module)
    {
        var nodes = Manifest(module).Nodes();

        foreach (var node in nodes.Where(node => node.ParentCode is not null))
        {
            node.Code.ShouldStartWith(node.ParentCode + ".");
            nodes.ShouldContain(candidate => candidate.Code == node.ParentCode, $"{node.Code} has a parent in the manifest");
        }
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Levels_nest_in_the_only_legal_ways(string module)
    {
        var nodes = Manifest(module).Nodes();
        var byCode = nodes.ToDictionary(node => node.Code);

        foreach (var node in nodes.Where(node => node.ParentCode is not null))
        {
            var parent = byCode[node.ParentCode!].Type;
            var legal = node.Type switch
            {
                ManifestNodeType.Section => parent == ManifestNodeType.Module,
                ManifestNodeType.Menu => parent is ManifestNodeType.Module or ManifestNodeType.Section,
                ManifestNodeType.Page => parent == ManifestNodeType.Menu,
                _ => false,
            };
            legal.ShouldBeTrue($"{node.Code} ({node.Type}) sits under a {parent}");
        }
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Only_pages_have_actions_and_every_page_has_known_ones(string module)
    {
        var known = PermissionActions.Definitions.Select(definition => definition.Code).ToHashSet();

        foreach (var node in Manifest(module).Nodes())
        {
            if (node.Type == ManifestNodeType.Page)
            {
                node.Actions.ShouldNotBeEmpty(node.Code);
                node.Actions.ShouldAllBe(action => known.Contains(action) && action != PermissionActions.All, node.Code);
                node.Actions.Distinct().Count().ShouldBe(node.Actions.Count, node.Code);
            }
            else
            {
                node.Actions.ShouldBeEmpty(node.Code);
            }
        }
    }

    [Fact]
    public void Administration_is_a_business_module_with_the_four_standard_sections()
    {
        var sections = Manifest("administration").Nodes().Where(node => node.Type == ManifestNodeType.Section).Select(node => node.Name.ToLowerInvariant());

        sections.ShouldBe(BusinessSections.Select(section => section));
    }

    [Fact]
    public void Settings_is_a_system_module_whose_menus_hang_directly_from_the_module()
    {
        var nodes = Manifest("settings").Nodes();

        nodes.ShouldNotContain(node => node.Type == ManifestNodeType.Section);
        nodes.Where(node => node.Type == ManifestNodeType.Menu).Select(node => node.Name).ShouldBe(
            ["Typography", "Theme", "Navbar", "Sidebar", "Layout", "Login Page", "Organization Defaults"]);
        nodes.Where(node => node.Type == ManifestNodeType.Menu).ShouldAllBe(menu => menu.ParentCode == "settings");
    }

    [Fact]
    public void The_administration_menus_are_the_ones_the_specification_names()
    {
        var menus = Manifest("administration").Nodes().Where(node => node.Type == ManifestNodeType.Menu).Select(node => node.Name);

        menus.ShouldBe(["Companies", "Branches", "Users", "Roles", "Activity Log"]);
    }

    [Fact]
    public void Managing_a_users_access_and_a_roles_permissions_are_pages_of_their_own()
    {
        var pages = Manifest("administration").Nodes().Where(node => node.Type == ManifestNodeType.Page).Select(node => node.Code).ToList();

        pages.ShouldContain(PermissionCodes.Administration.Basic.Users.User.Page);
        pages.ShouldContain(PermissionCodes.Administration.Basic.Users.Access.Page);
        pages.ShouldContain(PermissionCodes.Administration.Basic.Roles.Role.Page);
        pages.ShouldContain(PermissionCodes.Administration.Basic.Roles.Permissions.Page);
    }

    [Fact]
    public void Permission_codes_are_the_page_code_a_dot_and_the_action()
    {
        var company = Manifest("administration").PermissionCodes().Where(code => code.StartsWith("administration.basic.companies.company.", StringComparison.Ordinal));

        company.ShouldBe(PermissionActions.Records.Select(action => $"administration.basic.companies.company.{action}"));
    }

    // --- the constants ---------------------------------------------------------------------------------------------------------

    private static IEnumerable<string> ConstantsIn(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(field => field is { IsLiteral: true, IsInitOnly: false } && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Concat(type.GetNestedTypes().SelectMany(ConstantsIn));

    [Fact]
    public void Every_code_constant_names_something_in_a_manifest()
    {
        var known = PermissionManifests.All
            .SelectMany(manifest => manifest.Nodes().Select(node => node.Code).Concat(manifest.PermissionCodes()))
            .ToHashSet();

        ConstantsIn(typeof(PermissionCodes)).Where(code => !known.Contains(code)).ShouldBeEmpty();
    }

    [Fact]
    public void Every_permission_of_the_administration_module_has_a_constant()
    {
        var constants = ConstantsIn(typeof(PermissionCodes)).ToHashSet();

        Manifest("administration").PermissionCodes().Where(code => !constants.Contains(code)).ShouldBeEmpty();
    }

    [Fact]
    public void The_engines_all_actions_code_is_the_contracts_one()
    {
        ActionCodes.All.ShouldBe(PermissionActions.All);
    }
}
