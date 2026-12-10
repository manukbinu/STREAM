using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>What a grant covers, and the rule that nobody gives what they do not hold: the codes a grant covers are the ones it would allow, worked out with the one evaluator.</summary>
public sealed class GrantRulesTests
{
    private const string Company = PermissionCodes.Administration.Basic.Companies.Company.Page;
    private const string CompanyMenu = PermissionCodes.Administration.Basic.Companies.Menu;
    private const string Basic = PermissionCodes.Administration.Basic.Section;
    private const string Administration = PermissionCodes.Administration.Module;

    private static readonly TestCatalog Real = TestCatalog.Real();

    private static string[] Covered(TestCatalog catalog, string node, string action) =>
        [.. GrantRules.Covered(catalog.Index, [(catalog.Id(node), action)])];

    // --- what a grant covers ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_grant_on_a_page_covers_that_action_of_that_page_and_nothing_else()
    {
        Covered(Real, Company, "view").ShouldBe([PermissionCodes.Administration.Basic.Companies.Company.View]);
        Covered(Real, Company, "reopen").ShouldBeEmpty("a company has no such action, so the grant covers nothing");
    }

    [Fact]
    public void A_grant_of_all_on_a_page_covers_every_action_of_the_page()
    {
        Covered(Real, Company, "all").ShouldBe(Real.EverythingIn(Company));
        Covered(Real, Company, "all").Length.ShouldBe(7);
    }

    [Fact]
    public void A_grant_on_a_menu_a_section_and_a_module_covers_the_pages_beneath_it()
    {
        Covered(Real, CompanyMenu, "all").ShouldBe(Real.EverythingIn(CompanyMenu));

        var views = Covered(Real, Basic, "view");
        views.ShouldContain(PermissionCodes.Administration.Basic.Companies.Company.View);
        views.ShouldContain(PermissionCodes.Administration.Basic.Roles.Permissions.View);
        views.ShouldContain(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.View);
        views.ShouldAllBe(code => code.StartsWith(Basic + ".", StringComparison.Ordinal) && code.EndsWith(".view", StringComparison.Ordinal));
        views.ShouldNotContain(PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View, "another section");

        Covered(Real, Administration, "all").ShouldBe(Real.EverythingIn(Administration));
        Covered(Real, Administration, "all").ShouldNotContain(PermissionCodes.Settings.LoginPage.View, "another module");
    }

    [Fact]
    public void Reopen_locked_is_covered_by_its_own_grant_and_by_all_on_the_page_the_menu_the_section_and_the_module_and_by_nothing_narrower()
    {
        const string reopenLocked = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked;
        const string year = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page;

        Covered(Real, year, "reopen-locked").ShouldBe([reopenLocked]);
        Covered(Real, year, "all").ShouldContain(reopenLocked);
        Covered(Real, PermissionCodes.Administration.Basic.FinancialManagement.Menu, "all").ShouldContain(reopenLocked);
        Covered(Real, Basic, "all").ShouldContain(reopenLocked);
        Covered(Real, Administration, "all").ShouldContain(reopenLocked);
        Covered(Real, Basic, "reopen-locked").ShouldContain(reopenLocked);

        Covered(Real, year, "reopen").ShouldNotContain(reopenLocked, "reopening what is only closed is not reopening what is locked");
        Covered(Real, year, "close").ShouldNotContain(reopenLocked);
    }

    [Fact]
    public void A_grant_covers_the_pages_added_beneath_its_node_later_and_one_beside_it_does_not()
    {
        var before = Covered(Real, Administration, "all");
        var added = Real.WithPage(CompanyMenu, "audit", "Company audit", "view", "approve");

        var after = Covered(added, Administration, "all");

        after.ShouldContain($"{CompanyMenu}.audit.view");
        after.ShouldContain($"{CompanyMenu}.audit.approve");
        after.Length.ShouldBe(before.Length + 2);
        Covered(added, Basic, "view").ShouldContain($"{CompanyMenu}.audit.view", "a grant of one action across a section reaches the page too");
        Covered(added, Basic, "view").ShouldNotContain($"{CompanyMenu}.audit.approve");
        Covered(added, PermissionCodes.Administration.Basic.Branches.Menu, "all").ShouldNotContain($"{CompanyMenu}.audit.view");
    }

    [Fact]
    public void A_grant_on_a_node_that_is_switched_off_or_for_a_permission_that_is_switched_off_covers_nothing_of_it()
    {
        var menuOff = Real.WithNodeOff(CompanyMenu);
        Covered(menuOff, Administration, "all").ShouldNotContain(PermissionCodes.Administration.Basic.Companies.Company.View);
        Covered(menuOff, CompanyMenu, "all").ShouldBeEmpty();

        var printOff = Real.WithPermissionOff(PermissionCodes.Administration.Basic.Companies.Company.Print);
        Covered(printOff, Company, "all").ShouldNotContain(PermissionCodes.Administration.Basic.Companies.Company.Print);
        Covered(printOff, Company, "all").Length.ShouldBe(6);
    }

    [Fact]
    public void Several_grants_cover_the_union_of_what_each_covers_sorted_and_without_repeats()
    {
        var covered = GrantRules.Covered(Real.Index, [(Real.Id(Company), "view"), (Real.Id(CompanyMenu), "all"), (Real.Id(Company), "view")]);

        covered.ShouldBe(Real.EverythingIn(CompanyMenu));
        covered.ShouldBe([.. covered.Order(StringComparer.Ordinal)]);
    }

    // --- nobody gives what they do not hold -------------------------------------------------------------------------------------------------

    [Fact]
    public void The_permissions_the_caller_does_not_hold_are_the_ones_missing_in_order()
    {
        var caller = TestCatalog.Caller([PermissionCodes.Administration.Basic.Companies.Company.View, PermissionCodes.Administration.Basic.Companies.Company.Edit]);

        GrantRules.NotHeld(Covered(Real, Company, "all"), caller).ShouldBe(
        [
            PermissionCodes.Administration.Basic.Companies.Company.Create,
            PermissionCodes.Administration.Basic.Companies.Company.Delete,
            PermissionCodes.Administration.Basic.Companies.Company.Export,
            PermissionCodes.Administration.Basic.Companies.Company.Print,
            PermissionCodes.Administration.Basic.Companies.Company.Restore,
        ]);
        GrantRules.NotHeld(Covered(Real, Company, "edit"), caller).ShouldBeEmpty();
        GrantRules.NotHeld([], caller).ShouldBeEmpty("a grant that covers nothing gives nothing");
    }

    [Fact]
    public void With_no_caller_nothing_is_held()
    {
        GrantRules.NotHeld(Covered(Real, Company, "view"), holder: null).ShouldBe([PermissionCodes.Administration.Basic.Companies.Company.View]);
    }

    [Fact]
    public void A_person_who_does_not_hold_reopen_locked_cannot_give_it_by_any_grant_that_covers_it()
    {
        const string reopenLocked = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked;
        var everythingButReopenLocked = Real.Everything().Where(code => code != reopenLocked);
        var caller = TestCatalog.Caller(everythingButReopenLocked);

        foreach (var (node, action) in new[]
        {
            (PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page, "reopen-locked"),
            (PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page, "all"),
            (PermissionCodes.Administration.Basic.FinancialManagement.Menu, "all"),
            (Basic, "reopen-locked"),
            (Basic, "all"),
            (Administration, "all"),
        })
        {
            GrantRules.NotHeld(Covered(Real, node, action), caller).ShouldBe([reopenLocked], $"{action} on {node}");
        }

        GrantRules.NotHeld(Covered(Real, PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page, "reopen"), caller).ShouldBeEmpty("reopen is not reopen-locked");
    }

    [Fact]
    public void The_refusal_names_up_to_five_of_the_missing_permissions_and_counts_the_rest()
    {
        var few = GrantRules.Exceeds(["a.view", "b.view"]);

        few.Code.ShouldBe("permissions.exceeds_yours");
        few.Type.ShouldBe(ErrorType.Forbidden);
        few.Message.ShouldContain("a.view, b.view");
        few.Message.ShouldNotContain("more");

        var five = GrantRules.Exceeds(["a", "b", "c", "d", "e"]);
        five.Message.ShouldContain("a, b, c, d, e");
        five.Message.ShouldNotContain("more");

        var many = GrantRules.Exceeds(["x1", "x2", "x3", "x4", "x5", "x6", "x7"]);
        many.Message.ShouldContain("x1, x2, x3, x4, x5");
        many.Message.ShouldNotContain("x6");
        many.Message.ShouldContain("and 2 more");
    }
}
