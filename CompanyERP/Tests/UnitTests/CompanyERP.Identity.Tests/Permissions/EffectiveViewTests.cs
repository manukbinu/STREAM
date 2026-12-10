using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>
/// The effective view of a person, one row for every permission of the catalog that is switched on: what is allowed is exactly what the evaluator allows, and the source and the
/// words that say what decided it are mapped from the evaluator's own decision.
/// </summary>
public sealed class EffectiveViewTests
{
    private const string Company = PermissionCodes.Administration.Basic.Companies.Company.Page;
    private const string Branch = PermissionCodes.Administration.Basic.Branches.Branch.Page;
    private const string Basic = PermissionCodes.Administration.Basic.Section;
    private const string Administration = PermissionCodes.Administration.Module;

    private static readonly TestCatalog Real = TestCatalog.Real();

    private static readonly IReadOnlyDictionary<string, string> RoleNames = new Dictionary<string, string>
    {
        ["accountant"] = "Accountant",
        ["auditor"] = "auditor on duty",
        ["clerk"] = "Clerk",
    };

    private static IReadOnlyList<EffectivePermissionRow> Rows(TestCatalog catalog, IEnumerable<RoleGrantInfo>? roleGrants = null, IEnumerable<UserRuleInfo>? rules = null)
    {
        var effective = catalog.Evaluate(roleGrants, rules);
        return EffectiveView.Rows(catalog.Index, effective, RoleNames);
    }

    private static IReadOnlyList<EffectivePermissionRow> Rows(IEnumerable<RoleGrantInfo>? roleGrants = null, IEnumerable<UserRuleInfo>? rules = null) => Rows(Real, roleGrants, rules);

    private static EffectivePermissionRow Row(IEnumerable<EffectivePermissionRow> rows, string page, string action) => rows.Single(row => row.Page == page && row.Action == action);

    // --- what is listed ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void There_is_one_row_for_every_permission_of_the_catalog_and_none_for_all()
    {
        var rows = Rows();

        rows.Count.ShouldBe(Real.Everything().Length);
        rows.Select(row => $"{row.Page}.{row.Action}").Order(StringComparer.Ordinal).ToList().ShouldBe(Real.Everything());
        rows.ShouldNotContain(row => row.Action == "all");
        rows.Select(row => (row.Page, row.Action)).Distinct().Count().ShouldBe(rows.Count, "every pair once");
    }

    [Fact]
    public void A_permission_that_is_switched_off_or_beneath_a_node_that_is_has_no_row()
    {
        var printOff = Real.WithPermissionOff(PermissionCodes.Administration.Basic.Companies.Company.Print);
        Rows(printOff).ShouldNotContain(row => row.Page == Company && row.Action == "print");
        Rows(printOff).ShouldContain(row => row.Page == Company && row.Action == "view");

        var menuOff = Real.WithNodeOff(PermissionCodes.Administration.Basic.Companies.Menu);
        Rows(menuOff).ShouldNotContain(row => row.Page == Company);
        Rows(menuOff).ShouldContain(row => row.Page == Branch);
    }

    [Fact]
    public void The_rows_are_in_the_order_of_the_menu_and_then_of_the_actions()
    {
        var rows = Rows();

        rows[0].Page.ShouldBe(Company);
        rows[0].Action.ShouldBe("view");
        rows.Where(row => row.Page == Company).Select(row => row.Action).ShouldBe(["view", "create", "edit", "delete", "restore", "export", "print"]);

        var pages = rows.Select(row => row.Page).Distinct().ToList();
        pages.IndexOf(Company).ShouldBeLessThan(pages.IndexOf(Branch));
        pages.IndexOf(PermissionCodes.Administration.Basic.Roles.Role.Page).ShouldBeLessThan(pages.IndexOf(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page));
        pages.IndexOf(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page).ShouldBeLessThan(pages.IndexOf(PermissionCodes.Settings.LoginPage.Page));
        rows.Where(row => row.Page == PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page).Select(row => row.Action).ShouldContain("reopen-locked");
    }

    // --- what is shown is what is enforced -----------------------------------------------------------------------------------------------

    [Fact]
    public void The_allowed_rows_are_exactly_the_codes_the_evaluator_allows_which_is_what_a_security_snapshot_holds()
    {
        var roleGrants = new[] { Real.RoleGrant("accountant", Basic, "view"), Real.RoleGrant("clerk", Company, "all"), Real.RoleGrant("accountant", Administration, "export") };
        var rules = new[]
        {
            Real.Rule(PermissionCodes.Administration.Basic.Roles.Menu, "all", PermissionEffect.Grant, "temporary cover"),
            Real.Rule(Company, "delete", PermissionEffect.Deny, "not trusted with it"),
            Real.Rule(Branch, "view", PermissionEffect.Deny),
        };

        var effective = Real.Evaluate(roleGrants, rules);
        var rows = EffectiveView.Rows(Real.Index, effective, RoleNames);

        rows.Where(row => row.Allowed).Select(row => $"{row.Page}.{row.Action}").Order(StringComparer.Ordinal).ToList().ShouldBe(effective.AllowedCodes);
        rows.Count(row => row.Allowed).ShouldBeGreaterThan(10);
        rows.Count(row => !row.Allowed).ShouldBeGreaterThan(10);
    }

    [Fact]
    public void Nothing_granted_means_every_row_is_denied_with_no_source()
    {
        Rows().ShouldAllBe(row => !row.Allowed && row.Source == "none" && row.Via.Count == 0);
    }

    // --- the source and the words ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_role_that_grants_the_page_itself_is_named_alone_and_the_source_is_role()
    {
        var row = Row(Rows([Real.RoleGrant("accountant", Company, "view")]), Company, "view");

        row.Allowed.ShouldBeTrue();
        row.Source.ShouldBe("role");
        row.Via.ShouldBe(["Accountant"]);
    }

    [Fact]
    public void A_role_that_grants_through_a_node_above_the_page_names_that_node()
    {
        var rows = Rows([Real.RoleGrant("accountant", Basic, "view")]);

        Row(rows, Company, "view").Via.ShouldBe([$"Accountant (on {Basic})"]);
        Row(rows, Company, "edit").Allowed.ShouldBeFalse("only view was granted");
        Row(rows, PermissionCodes.Settings.LoginPage.Page, "view").Allowed.ShouldBeFalse("another module");
    }

    [Fact]
    public void A_role_that_grants_at_two_levels_is_named_once_through_the_node_nearest_the_page()
    {
        var rows = Rows([Real.RoleGrant("accountant", Administration, "all"), Real.RoleGrant("accountant", Company, "view")]);

        Row(rows, Company, "view").Via.ShouldBe(["Accountant"]);
        Row(rows, Company, "edit").Via.ShouldBe([$"Accountant (on {Administration})"]);
    }

    [Fact]
    public void Several_roles_are_all_named_by_the_name_they_are_shown_with_in_order_and_an_unknown_one_by_its_code()
    {
        var rows = Rows([Real.RoleGrant("clerk", Company, "view"), Real.RoleGrant("auditor", Administration, "all"), Real.RoleGrant("accountant", Basic, "view"), Real.RoleGrant("ghost", Company, "view")]);

        Row(rows, Company, "view").Via.ShouldBe(["Accountant (on administration.basic)", "auditor on duty (on administration)", "Clerk", "ghost"]);
        Row(rows, Company, "view").Source.ShouldBe("role");
    }

    [Fact]
    public void A_direct_grant_names_the_node_it_was_written_on_and_the_reason_and_is_the_source_even_when_a_role_grants_too()
    {
        var rows = Rows([Real.RoleGrant("clerk", Company, "view")], [Real.Rule(Basic, "view", PermissionEffect.Grant, "covering for Ada")]);

        var row = Row(rows, Company, "view");
        row.Allowed.ShouldBeTrue();
        row.Source.ShouldBe("direct-grant");
        row.Via.ShouldBe([$"{Basic}: covering for Ada"]);
    }

    [Fact]
    public void A_direct_grant_without_a_reason_names_only_the_node()
    {
        Row(Rows(rules: [Real.Rule(Company, "view", PermissionEffect.Grant)]), Company, "view").Via.ShouldBe([Company]);
        Row(Rows(rules: [Real.Rule(Company, "view", PermissionEffect.Grant, "")]), Company, "view").Via.ShouldBe([Company]);
    }

    [Fact]
    public void A_direct_denial_beats_the_roles_and_says_where_and_why()
    {
        var rows = Rows([Real.RoleGrant("accountant", Administration, "all")], [Real.Rule(Company, "delete", PermissionEffect.Deny, "not trusted with it")]);

        var denied = Row(rows, Company, "delete");
        denied.Allowed.ShouldBeFalse();
        denied.Source.ShouldBe("direct-deny");
        denied.Via.ShouldBe([$"{Company}: not trusted with it"]);

        Row(rows, Company, "edit").Allowed.ShouldBeTrue("only the one action was denied");
        Row(rows, Company, "edit").Source.ShouldBe("role");
    }

    [Fact]
    public void A_denial_on_a_higher_node_covers_the_pages_beneath_it_and_names_the_node_it_was_written_on()
    {
        var rows = Rows([Real.RoleGrant("accountant", Administration, "all")], [Real.Rule(Basic, "all", PermissionEffect.Deny, "suspended")]);

        var row = Row(rows, Branch, "view");
        row.Allowed.ShouldBeFalse();
        row.Via.ShouldBe([$"{Basic}: suspended"]);
        Row(rows, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.Page, "view").Allowed.ShouldBeTrue("another section");
    }

    [Fact]
    public void Of_two_direct_rules_on_one_node_the_one_for_the_action_itself_explains_the_decision()
    {
        var rows = Rows(rules: [Real.Rule(Company, "all", PermissionEffect.Grant, "the whole page"), Real.Rule(Company, "view", PermissionEffect.Grant, "this one")]);

        Row(rows, Company, "view").Via.ShouldBe([$"{Company}: this one"]);
        Row(rows, Company, "edit").Via.ShouldBe([$"{Company}: the whole page"]);
    }

    [Fact]
    public void The_sources_are_the_four_words_the_application_switches_on()
    {
        EffectiveSources.Role.ShouldBe("role");
        EffectiveSources.DirectGrant.ShouldBe("direct-grant");
        EffectiveSources.DirectDeny.ShouldBe("direct-deny");
        EffectiveSources.None.ShouldBe("none");
    }
}
