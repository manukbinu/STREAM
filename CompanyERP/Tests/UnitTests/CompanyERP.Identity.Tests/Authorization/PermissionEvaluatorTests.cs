using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;

namespace CompanyERP.Identity.Tests.Authorization;

/// <summary>
/// The specification's precedence rules (section 8.4) and examples (section 8.5), and everything the cascade adds, as tests of the one
/// function that decides. If one of these fails, either the specification or the engine has changed.
/// </summary>
public sealed class PermissionEvaluatorTests
{
    // The catalog used throughout:
    //
    //   admin (module)
    //     admin.basic (section)
    //       admin.basic.companies (menu)  -> admin.basic.companies.company (page)  view create edit delete
    //       admin.basic.branches (menu)   -> admin.basic.branches.branch (page)    view create
    //     admin.activity (section)
    //       admin.activity.logs (menu)    -> admin.activity.logs.log (page)        view
    //   settings (module)
    //     settings.theme (menu)           -> settings.theme.theme (page)           view edit
    private const long Admin = 1, Basic = 2, Companies = 3, CompanyPage = 4, Branches = 5, BranchPage = 6, Activity = 7, Logs = 8, LogPage = 9;
    private const long Settings = 10, ThemeMenu = 11, ThemePage = 12;

    private const string CompanyView = "admin.basic.companies.company.view";
    private const string CompanyCreate = "admin.basic.companies.company.create";
    private const string CompanyEdit = "admin.basic.companies.company.edit";
    private const string CompanyDelete = "admin.basic.companies.company.delete";
    private const string BranchView = "admin.basic.branches.branch.view";
    private const string BranchCreate = "admin.basic.branches.branch.create";
    private const string LogView = "admin.activity.logs.log.view";
    private const string ThemeView = "settings.theme.theme.view";
    private const string ThemeEdit = "settings.theme.theme.edit";

    private static List<CatalogNodeInfo> Nodes() =>
    [
        new(Admin, null, NodeType.Module, "admin", true),
        new(Basic, Admin, NodeType.Section, "admin.basic", true),
        new(Companies, Basic, NodeType.Menu, "admin.basic.companies", true),
        new(CompanyPage, Companies, NodeType.Page, "admin.basic.companies.company", true),
        new(Branches, Basic, NodeType.Menu, "admin.basic.branches", true),
        new(BranchPage, Branches, NodeType.Page, "admin.basic.branches.branch", true),
        new(Activity, Admin, NodeType.Section, "admin.activity", true),
        new(Logs, Activity, NodeType.Menu, "admin.activity.logs", true),
        new(LogPage, Logs, NodeType.Page, "admin.activity.logs.log", true),
        new(Settings, null, NodeType.Module, "settings", true),
        new(ThemeMenu, Settings, NodeType.Menu, "settings.theme", true),
        new(ThemePage, ThemeMenu, NodeType.Page, "settings.theme.theme", true),
    ];

    private static List<CatalogPermissionInfo> Permissions() =>
    [
        new(CompanyPage, "view", CompanyView, true),
        new(CompanyPage, "create", CompanyCreate, true),
        new(CompanyPage, "edit", CompanyEdit, true),
        new(CompanyPage, "delete", CompanyDelete, true),
        new(BranchPage, "view", BranchView, true),
        new(BranchPage, "create", BranchCreate, true),
        new(LogPage, "view", LogView, true),
        new(ThemePage, "view", ThemeView, true),
        new(ThemePage, "edit", ThemeEdit, true),
    ];

    private static EffectivePermissions Evaluate(
        IEnumerable<RoleGrantInfo>? roleGrants = null,
        IEnumerable<UserRuleInfo>? userRules = null,
        Action<List<CatalogNodeInfo>>? changeNodes = null,
        Action<List<CatalogPermissionInfo>>? changePermissions = null)
    {
        var nodes = Nodes();
        changeNodes?.Invoke(nodes);
        var permissions = Permissions();
        changePermissions?.Invoke(permissions);

        return PermissionEvaluator.Evaluate(new PermissionCatalogView(nodes, permissions), [.. roleGrants ?? []], [.. userRules ?? []]);
    }

    private static RoleGrantInfo RoleGrant(string role, long node, string action) => new(role, node, action);

    private static UserRuleInfo Grant(long node, string action) => new(node, action, PermissionEffect.Grant);

    private static UserRuleInfo Deny(long node, string action) => new(node, action, PermissionEffect.Deny);

    private static PermissionDecision Decision(EffectivePermissions result, string code) => result.Decisions.Single(decision => decision.Code == code);

    /// <summary>Codes in the order the engine returns them (ordinal), so a test states the set and not the sorting.</summary>
    private static string[] Sorted(params string[] codes) => [.. codes.Order(StringComparer.Ordinal)];

    private static bool Allowed(EffectivePermissions result, string code) => Decision(result, code).Allowed;

    // --- the specification's table, section 8.5 --------------------------------------------------------------------------------
    //
    // "Role permission: Denied" and "No permission" both mean no role grants it: roles only grant, and denying is something done to one
    // user. The rows differ in the specification only in wording.

    [Theory]
    [InlineData("granted", "no override", true)]
    [InlineData("denied", "explicit grant", true)]
    [InlineData("granted", "explicit deny", false)]
    [InlineData("denied", "no override", false)]
    [InlineData("none", "explicit grant", true)]
    [InlineData("none", "no override", false)]
    public void The_specifications_examples_hold(string rolePermission, string userPermission, bool expected)
    {
        var roleGrants = rolePermission == "granted"
            ? new[] { RoleGrant("accountant", CompanyPage, "view") }
            : rolePermission == "denied"
                ? [RoleGrant("accountant", CompanyPage, "edit")] // a role that exists and grants something else, but not this
                : Array.Empty<RoleGrantInfo>();

        var userRules = userPermission switch
        {
            "explicit grant" => [Grant(CompanyPage, "view")],
            "explicit deny" => new[] { Deny(CompanyPage, "view") },
            _ => Array.Empty<UserRuleInfo>(),
        };

        Allowed(Evaluate(roleGrants, userRules), CompanyView).ShouldBe(expected);
    }

    [Fact]
    public void With_nothing_granted_everything_is_denied_by_default()
    {
        var result = Evaluate();

        result.AllowedCodes.ShouldBeEmpty();
        result.Decisions.ShouldAllBe(decision => decision.Source == DecisionSource.NoGrant);
    }

    // --- precedence ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void An_explicit_user_denial_beats_a_role_grant()
    {
        var result = Evaluate([RoleGrant("admin", Admin, "all")], [Deny(CompanyPage, "delete")]);

        Allowed(result, CompanyDelete).ShouldBeFalse();
        Decision(result, CompanyDelete).Source.ShouldBe(DecisionSource.UserDeny);
        Allowed(result, CompanyEdit).ShouldBeTrue("only the denied permission is taken away");
    }

    [Fact]
    public void An_explicit_user_grant_extends_what_the_roles_give()
    {
        var result = Evaluate([RoleGrant("clerk", CompanyPage, "view")], [Grant(BranchPage, "create")]);

        result.AllowedCodes.ShouldBe(Sorted(BranchCreate, CompanyView));
    }

    [Fact]
    public void A_user_denial_beats_a_user_grant_whenever_both_apply()
    {
        // The same node cannot hold both (one effect per user, node and action), but at different levels both apply.
        var result = Evaluate(userRules: [Grant(CompanyPage, "view"), Deny(Admin, "all")]);

        Allowed(result, CompanyView).ShouldBeFalse();
        Decision(result, CompanyView).Source.ShouldBe(DecisionSource.UserDeny);
    }

    [Fact]
    public void A_user_grant_beats_nothing_but_is_reported_as_a_user_grant_even_when_a_role_also_grants()
    {
        var result = Evaluate([RoleGrant("clerk", CompanyPage, "view")], [Grant(CompanyPage, "view")]);

        Decision(result, CompanyView).Source.ShouldBe(DecisionSource.UserGrant);
    }

    // --- several roles -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_grant_from_any_one_role_is_enough()
    {
        var result = Evaluate([RoleGrant("auditor", CompanyPage, "view"), RoleGrant("editor", CompanyPage, "edit")]);

        result.AllowedCodes.ShouldBe(Sorted(CompanyEdit, CompanyView));
    }

    [Fact]
    public void Several_roles_granting_the_same_thing_are_all_named_once_each_in_order()
    {
        var result = Evaluate([RoleGrant("zeta", CompanyPage, "view"), RoleGrant("alpha", CompanyPage, "view"), RoleGrant("zeta", Admin, "all")]);

        Decision(result, CompanyView).Roles.ShouldBe(["alpha", "zeta"]);
    }

    [Fact]
    public void A_user_denial_overrides_every_role_that_grants()
    {
        var result = Evaluate([RoleGrant("a", Admin, "all"), RoleGrant("b", CompanyPage, "view")], [Deny(CompanyPage, "view")]);

        Allowed(result, CompanyView).ShouldBeFalse();
    }

    // --- the cascade -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_grant_on_a_module_with_all_actions_covers_everything_beneath_it_and_nothing_beside_it()
    {
        var result = Evaluate([RoleGrant("administrator", Admin, "all")]);

        result.AllowedCodes.ShouldBe(Sorted(BranchCreate, BranchView, CompanyCreate, CompanyDelete, CompanyEdit, CompanyView, LogView));
        Allowed(result, ThemeView).ShouldBeFalse("another module is not covered");
    }

    [Theory]
    [InlineData(Admin, "module")]
    [InlineData(Basic, "section")]
    [InlineData(Companies, "menu")]
    [InlineData(CompanyPage, "page")]
    public void A_grant_at_any_level_reaches_the_page_below_it(long node, string level)
    {
        var result = Evaluate([RoleGrant("role", node, "view")]);

        var decision = Decision(result, CompanyView);
        decision.Allowed.ShouldBeTrue(level);
        decision.Source.ShouldBe(DecisionSource.RoleGrant);
        decision.SourceLevel.ShouldBe(Enum.Parse<NodeType>(level, ignoreCase: true));
    }

    [Fact]
    public void A_grant_on_a_section_does_not_reach_its_sibling_section()
    {
        var result = Evaluate([RoleGrant("role", Basic, "all")]);

        Allowed(result, CompanyView).ShouldBeTrue();
        Allowed(result, LogView).ShouldBeFalse();
    }

    [Fact]
    public void A_grant_on_one_action_gives_only_that_action()
    {
        var result = Evaluate([RoleGrant("role", Admin, "view")]);

        result.AllowedCodes.ShouldBe(Sorted(BranchView, CompanyView, LogView));
    }

    [Fact]
    public void A_denial_on_a_module_denies_everything_beneath_it_whatever_the_roles_grant()
    {
        var result = Evaluate([RoleGrant("role", CompanyPage, "all")], [Deny(Admin, "all")]);

        result.AllowedCodes.ShouldBeEmpty();
        Decision(result, CompanyView).SourceLevel.ShouldBe(NodeType.Module);
    }

    [Fact]
    public void A_denial_of_one_action_on_a_menu_leaves_the_other_actions()
    {
        var result = Evaluate([RoleGrant("role", Admin, "all")], [Deny(Companies, "delete")]);

        Allowed(result, CompanyDelete).ShouldBeFalse();
        Allowed(result, CompanyEdit).ShouldBeTrue();
        Allowed(result, BranchView).ShouldBeTrue("a different menu is not affected");
    }

    [Fact]
    public void A_denial_of_all_actions_on_a_page_denies_every_action_of_that_page_only()
    {
        var result = Evaluate([RoleGrant("role", Admin, "all")], [Deny(CompanyPage, "all")]);

        result.AllowedCodes.ShouldNotContain(CompanyView);
        result.AllowedCodes.ShouldNotContain(CompanyEdit);
        Allowed(result, BranchView).ShouldBeTrue();
    }

    [Fact]
    public void A_page_added_later_under_a_granted_module_is_covered_without_touching_the_grant()
    {
        const long newMenu = 20, newPage = 21;
        var grants = new[] { RoleGrant("administrator", Admin, "all") };

        var result = Evaluate(
            grants,
            changeNodes: nodes =>
            {
                nodes.Add(new CatalogNodeInfo(newMenu, Basic, NodeType.Menu, "admin.basic.users", true));
                nodes.Add(new CatalogNodeInfo(newPage, newMenu, NodeType.Page, "admin.basic.users.user", true));
            },
            changePermissions: permissions => permissions.Add(new CatalogPermissionInfo(newPage, "view", "admin.basic.users.user.view", true)));

        Allowed(result, "admin.basic.users.user.view").ShouldBeTrue();
    }

    [Fact]
    public void A_denial_on_a_module_also_covers_pages_added_later()
    {
        const long newMenu = 20, newPage = 21;

        var result = Evaluate(
            [RoleGrant("role", newPage, "all")],
            [Deny(Admin, "all")],
            nodes =>
            {
                nodes.Add(new CatalogNodeInfo(newMenu, Basic, NodeType.Menu, "admin.basic.users", true));
                nodes.Add(new CatalogNodeInfo(newPage, newMenu, NodeType.Page, "admin.basic.users.user", true));
            },
            permissions => permissions.Add(new CatalogPermissionInfo(newPage, "view", "admin.basic.users.user.view", true)));

        Allowed(result, "admin.basic.users.user.view").ShouldBeFalse();
    }

    // --- switched off ----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(Admin)]
    [InlineData(Basic)]
    [InlineData(Companies)]
    [InlineData(CompanyPage)]
    public void A_node_that_is_switched_off_allows_nothing_beneath_it_however_much_is_granted(long switchedOff)
    {
        var result = Evaluate(
            [RoleGrant("administrator", Admin, "all")],
            [Grant(CompanyPage, "all")],
            nodes => nodes[nodes.FindIndex(node => node.Id == switchedOff)] = nodes.Single(node => node.Id == switchedOff) with { IsActive = false });

        var decision = Decision(result, CompanyView);
        decision.Allowed.ShouldBeFalse();
        decision.Source.ShouldBe(DecisionSource.Disabled);
    }

    [Fact]
    public void Switching_off_one_menu_leaves_the_others_working()
    {
        var result = Evaluate(
            [RoleGrant("administrator", Admin, "all")],
            changeNodes: nodes => nodes[nodes.FindIndex(node => node.Id == Companies)] = nodes.Single(node => node.Id == Companies) with { IsActive = false });

        Allowed(result, CompanyView).ShouldBeFalse();
        Allowed(result, BranchView).ShouldBeTrue();
    }

    [Fact]
    public void A_permission_entry_that_is_switched_off_is_never_allowed()
    {
        var result = Evaluate(
            [RoleGrant("administrator", Admin, "all")],
            changePermissions: permissions => permissions[permissions.FindIndex(entry => entry.Code == CompanyDelete)] = permissions.Single(entry => entry.Code == CompanyDelete) with { IsActive = false });

        Allowed(result, CompanyDelete).ShouldBeFalse();
        Allowed(result, CompanyEdit).ShouldBeTrue();
    }

    // --- the reasons -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_reason_names_the_rule_closest_to_the_page()
    {
        var result = Evaluate([RoleGrant("broad", Admin, "all"), RoleGrant("narrow", Companies, "view")]);

        var decision = Decision(result, CompanyView);
        decision.SourceNodeCode.ShouldBe("admin.basic.companies");
        decision.SourceLevel.ShouldBe(NodeType.Menu);
        decision.Roles.ShouldBe(["broad", "narrow"]);
    }

    [Fact]
    public void A_denied_cell_says_whether_it_was_denied_by_a_rule_or_never_granted()
    {
        var result = Evaluate(userRules: [Deny(Basic, "edit")]);

        Decision(result, CompanyEdit).Source.ShouldBe(DecisionSource.UserDeny);
        Decision(result, CompanyEdit).SourceNodeCode.ShouldBe("admin.basic");
        Decision(result, CompanyView).Source.ShouldBe(DecisionSource.NoGrant);
        Decision(result, CompanyView).SourceNodeCode.ShouldBeNull();
    }

    // --- shape of the result -----------------------------------------------------------------------------------------------------

    [Fact]
    public void There_is_a_decision_for_every_permission_in_the_catalog_in_code_order()
    {
        var result = Evaluate([RoleGrant("administrator", Admin, "all")]);

        result.Decisions.Count.ShouldBe(Permissions().Count);
        result.Decisions.Select(decision => decision.Code).ShouldBe(Permissions().Select(entry => entry.Code).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_allowed_codes_are_exactly_the_allowed_decisions_sorted()
    {
        var result = Evaluate([RoleGrant("role", Admin, "view")], [Deny(BranchPage, "view"), Grant(ThemePage, "edit")]);

        result.AllowedCodes.ShouldBe(result.Decisions.Where(decision => decision.Allowed).Select(decision => decision.Code).Order(StringComparer.Ordinal));
        result.AllowedCodes.ShouldBe(Sorted(CompanyView, LogView, ThemeEdit));
    }

    [Fact]
    public void A_rule_on_a_node_that_no_longer_exists_does_nothing()
    {
        var result = Evaluate([RoleGrant("role", 9999, "all")], [Grant(8888, "all")]);

        result.AllowedCodes.ShouldBeEmpty();
    }

    [Fact]
    public void A_damaged_catalog_with_a_cycle_does_not_hang_and_allows_nothing_it_cannot_prove()
    {
        // admin -> basic -> admin: the chain is cut at a fixed depth, and the evaluation still finishes.
        var nodes = new List<CatalogNodeInfo>
        {
            new(1, 2, NodeType.Module, "a", true),
            new(2, 1, NodeType.Page, "a.b", true),
        };
        var catalog = new PermissionCatalogView(nodes, [new CatalogPermissionInfo(2, "view", "a.b.view", true)]);

        var result = PermissionEvaluator.Evaluate(catalog, [], []);

        result.AllowedCodes.ShouldBeEmpty();
    }
}
