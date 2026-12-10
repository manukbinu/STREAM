using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>
/// Saving what a role grants, as a pure decision: what is added and taken away, what is refused and with which code. A caller gives only what they hold, and edits only a
/// role that grants no more than they hold.
/// </summary>
public sealed class RolePermissionPlannerTests
{
    private const string Company = PermissionCodes.Administration.Basic.Companies.Company.Page;
    private const string Branch = PermissionCodes.Administration.Basic.Branches.Branch.Page;
    private const string Basic = PermissionCodes.Administration.Basic.Section;
    private const string Administration = PermissionCodes.Administration.Module;
    private const string Year = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page;

    private static readonly TestCatalog Real = TestCatalog.Real();

    private static SecuritySnapshot Everyone => TestCatalog.Caller(Real.Everything());

    private static StoredGrant Stored(string node, string action) => new(Real.Id(node), action);

    private static GrantItem Item(string node, string action) => new(node, action);

    private static Result<RolePermissionPlan> Plan(
        IEnumerable<StoredGrant>? current = null,
        IEnumerable<GrantItem>? requested = null,
        SecuritySnapshot? caller = null,
        TestCatalog? catalog = null) =>
        RolePermissionPlanner.Plan((catalog ?? Real).Index, [.. current ?? []], [.. requested ?? []], caller ?? Everyone);

    private static string[] Shown(IEnumerable<ResolvedGrant> grants) => [.. grants.Select(grant => $"{grant.NodeCode}|{grant.ActionCode}")];

    // --- what changes ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_role_that_grants_nothing_is_given_what_is_asked_for()
    {
        var plan = Plan(requested: [Item(Company, "view"), Item(Branch, "all")]).Value;

        Shown(plan.ToAdd).ShouldBe([$"{Company}|view", $"{Branch}|all"]);
        plan.ToRemove.ShouldBeEmpty();
        Shown(plan.After).ShouldBe([$"{Company}|view", $"{Branch}|all"]);
        plan.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public void The_request_is_the_whole_list_so_what_it_leaves_out_is_taken_away_and_what_it_repeats_is_kept()
    {
        var current = new[] { Stored(Company, "view"), Stored(Company, "edit"), Stored(Branch, "view") };

        var plan = Plan(current, [Item(Company, "view"), Item(Company, "delete")]).Value;

        Shown(plan.ToAdd).ShouldBe([$"{Company}|delete"]);
        Shown(plan.ToRemove).ShouldBe([$"{Company}|edit", $"{Branch}|view"]);
        Shown(plan.After).ShouldBe([$"{Company}|view", $"{Company}|delete"]);
    }

    [Fact]
    public void An_empty_request_takes_everything_away_and_the_same_request_again_changes_nothing()
    {
        var current = new[] { Stored(Company, "view"), Stored(Branch, "all") };

        var clear = Plan(current, []).Value;
        Shown(clear.ToRemove).ShouldBe([$"{Company}|view", $"{Branch}|all"]);
        clear.After.ShouldBeEmpty();

        var same = Plan(current, [Item(Branch, "all"), Item(Company, "view")]).Value;
        same.IsEmpty.ShouldBeTrue("the same grants in another order are the same grants");
        Plan([], []).Value.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_grant_sent_twice_is_one_grant()
    {
        var plan = Plan(requested: [Item(Company, "view"), Item(Company, "view"), Item(Company, " view ")]).Value;

        Shown(plan.ToAdd).ShouldBe([$"{Company}|view"]);
    }

    [Fact]
    public void The_grants_come_back_in_the_order_of_the_menu_whatever_order_they_were_sent_in()
    {
        var plan = Plan(requested: [Item(Year, "view"), Item(Branch, "edit"), Item(Branch, "view"), Item(Administration, "all"), Item(Company, "view")]).Value;

        Shown(plan.After).ShouldBe([$"{Administration}|all", $"{Company}|view", $"{Branch}|view", $"{Branch}|edit", $"{Year}|view"]);
    }

    [Fact]
    public void A_grant_on_a_module_a_section_and_a_menu_is_a_grant_like_any_other()
    {
        var plan = Plan(requested: [Item(Administration, "view"), Item(Basic, "edit"), Item(PermissionCodes.Administration.Basic.Roles.Menu, "all")]).Value;

        plan.ToAdd.Count.ShouldBe(3);
    }

    // --- what is refused as invalid ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_node_that_is_not_in_the_catalog_is_unknown_and_the_item_is_named_by_its_place_in_the_list()
    {
        var result = Plan(requested: [Item(Company, "view"), Item("administration.nowhere", "view"), Item(Branch, "view")]);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("permissions.unknown_node");
        result.Error.Type.ShouldBe(ErrorType.BusinessRule);
        result.Error.FieldErrors!.Keys.ShouldBe(["grants[1]"]);
        result.Error.FieldErrors["grants[1]"].Single().ShouldContain("administration.nowhere");
    }

    [Fact]
    public void A_node_that_is_switched_off_is_unknown_too_and_so_is_one_beneath_a_node_that_is()
    {
        var off = Real.WithNodeOff(PermissionCodes.Administration.Basic.Companies.Menu);

        foreach (var node in new[] { PermissionCodes.Administration.Basic.Companies.Menu, Company })
        {
            var result = RolePermissionPlanner.Plan(off.Index, [], [Item(node, "view")], Everyone);

            result.Error.Code.ShouldBe("permissions.unknown_node", node);
        }
    }

    [Fact]
    public void A_blank_node_is_unknown()
    {
        Plan(requested: [new GrantItem(null, "view")]).Error.Code.ShouldBe("permissions.unknown_node");
        Plan(requested: [new GrantItem("  ", "view")]).Error.Code.ShouldBe("permissions.unknown_node");
    }

    [Fact]
    public void An_action_the_node_does_not_offer_is_invalid_for_it_and_the_item_is_named()
    {
        var result = Plan(requested: [Item(Company, "view"), Item(Company, "reopen"), Item(Year, "nonsense")]);

        result.Error.Code.ShouldBe("permissions.invalid_action");
        result.Error.Type.ShouldBe(ErrorType.BusinessRule);
        result.Error.FieldErrors!.Keys.Order().ToList().ShouldBe(["grants[1]", "grants[2]"], customMessage: "every item that cannot be given is named, not only the first");
        result.Error.FieldErrors["grants[1]"].Single().ShouldContain("reopen");
    }

    [Fact]
    public void A_blank_action_is_invalid_and_all_is_valid_on_every_node_that_is_live_even_one_with_no_page_yet()
    {
        Plan(requested: [new GrantItem(Company, null)]).Error.Code.ShouldBe("permissions.invalid_action");
        Plan(requested: [Item("administration.report", "all")]).IsSuccess.ShouldBeTrue("all covers the pages the section will hold");
        Plan(requested: [Item("administration.report", "view")]).Error.Code.ShouldBe("permissions.invalid_action");
    }

    [Fact]
    public void When_some_items_have_an_unknown_node_and_others_an_invalid_action_every_one_is_reported_and_the_first_kind_names_the_error()
    {
        var result = Plan(requested: [Item(Company, "reopen"), Item("nowhere", "view")]);

        result.Error.Code.ShouldBe("permissions.invalid_action");
        result.Error.FieldErrors!.Keys.Order().ShouldBe(["grants[0]", "grants[1]"]);
    }

    [Fact]
    public void An_invalid_item_refuses_the_whole_request()
    {
        var result = Plan(current: [Stored(Company, "view")], requested: [Item(Branch, "view"), Item(Company, "reopen")]);

        result.IsFailure.ShouldBeTrue();
    }

    // --- nobody gives what they do not hold ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_caller_cannot_give_a_permission_they_do_not_hold_and_the_answer_names_it()
    {
        var caller = TestCatalog.Caller([PermissionCodes.Administration.Basic.Companies.Company.View]);

        var result = Plan(requested: [Item(Company, "view"), Item(Company, "delete")], caller: caller);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("permissions.exceeds_yours");
        result.Error.Type.ShouldBe(ErrorType.Forbidden);
        result.Error.Message.ShouldContain(PermissionCodes.Administration.Basic.Companies.Company.Delete);
        result.Error.Message.ShouldNotContain(PermissionCodes.Administration.Basic.Companies.Company.View, customMessage: "what the caller holds is not named as missing");
    }

    [Fact]
    public void A_grant_on_a_higher_node_needs_every_permission_it_covers()
    {
        var views = Real.Everything().Where(code => code.StartsWith(Basic + ".", StringComparison.Ordinal) && code.EndsWith(".view", StringComparison.Ordinal)).ToArray();

        Plan(requested: [Item(Basic, "view")], caller: TestCatalog.Caller(views)).IsSuccess.ShouldBeTrue();
        Plan(requested: [Item(Basic, "view")], caller: TestCatalog.Caller(views.Skip(1))).Error.Code.ShouldBe("permissions.exceeds_yours");
        Plan(requested: [Item(Basic, "all")], caller: TestCatalog.Caller(views)).Error.Code.ShouldBe("permissions.exceeds_yours");
    }

    [Fact]
    public void A_person_who_does_not_hold_reopen_locked_cannot_grant_it_to_a_role_however_they_phrase_it()
    {
        const string reopenLocked = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked;
        var caller = TestCatalog.Caller(Real.Everything().Where(code => code != reopenLocked));

        foreach (var (node, action) in new[] { (Year, "reopen-locked"), (Year, "all"), (PermissionCodes.Administration.Basic.FinancialManagement.Menu, "all"), (Basic, "all"), (Administration, "all") })
        {
            var result = Plan(requested: [Item(node, action)], caller: caller);

            result.Error.Code.ShouldBe("permissions.exceeds_yours", $"{action} on {node}");
            result.Error.Message.ShouldContain(reopenLocked);
        }

        Plan(requested: [Item(Year, "reopen"), Item(Year, "close"), Item(Year, "lock")], caller: caller).IsSuccess.ShouldBeTrue("the other actions of the life cycle are theirs to give");

        var holder = TestCatalog.Caller(Real.Everything());
        Plan(requested: [Item(Year, "reopen-locked")], caller: holder).IsSuccess.ShouldBeTrue("a person who holds it can give it");
    }

    [Fact]
    public void The_refusal_names_at_most_five_permissions_however_many_are_missing()
    {
        var result = Plan(requested: [Item(Administration, "all")], caller: TestCatalog.Caller([]));

        result.Error.Code.ShouldBe("permissions.exceeds_yours");
        result.Error.Message.ShouldContain("more");
        result.Error.Message.Split(',').Length.ShouldBe(5, "five names and the count of the rest");
    }

    [Fact]
    public void A_caller_holding_nothing_can_still_save_a_request_that_gives_nothing_to_a_role_that_grants_nothing()
    {
        Plan(current: [], requested: [], caller: TestCatalog.Caller([])).IsSuccess.ShouldBeTrue();
        RolePermissionPlanner.Plan(Real.Index, [], [], caller: null).IsSuccess.ShouldBeTrue();
        RolePermissionPlanner.Plan(Real.Index, [], [Item(Company, "view")], caller: null).IsFailure.ShouldBeTrue("no caller holds nothing");
    }

    // --- nobody edits a role that is more than they hold ---------------------------------------------------------------------------------------

    [Fact]
    public void A_caller_cannot_edit_a_role_that_already_grants_more_than_they_hold_even_to_take_something_away()
    {
        var caller = TestCatalog.Caller([PermissionCodes.Administration.Basic.Companies.Company.View]);
        var role = new[] { Stored(Company, "view"), Stored(Company, "delete") };

        foreach (var request in new[] { Array.Empty<GrantItem>(), [Item(Company, "view")], [Item(Company, "view"), Item(Company, "delete")] })
        {
            var result = Plan(role, request, caller);

            result.Error.Code.ShouldBe("role.exceeds_your_permissions");
            result.Error.Type.ShouldBe(ErrorType.Forbidden);
        }
    }

    [Fact]
    public void A_caller_who_holds_everything_a_role_grants_may_edit_it_and_may_change_it_only_within_what_they_hold()
    {
        var caller = TestCatalog.Caller([PermissionCodes.Administration.Basic.Companies.Company.View, PermissionCodes.Administration.Basic.Companies.Company.Edit]);
        var role = new[] { Stored(Company, "view") };

        var plan = Plan(role, [Item(Company, "view"), Item(Company, "edit")], caller).Value;
        Shown(plan.ToAdd).ShouldBe([$"{Company}|edit"]);

        Plan(role, [Item(Company, "view"), Item(Company, "delete")], caller).Error.Code.ShouldBe("permissions.exceeds_yours");
    }

    [Fact]
    public void A_role_is_judged_by_what_it_grants_now_so_a_role_granting_a_whole_module_needs_the_whole_module()
    {
        var role = new[] { Stored(Administration, "all") };
        var short1 = TestCatalog.Caller(Real.EverythingIn(Administration).Skip(1));

        Plan(role, [], short1).Error.Code.ShouldBe("role.exceeds_your_permissions");
        Plan(role, [], TestCatalog.Caller(Real.EverythingIn(Administration))).IsSuccess.ShouldBeTrue();
    }

    // --- what a save can see ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_grant_on_a_node_that_has_been_switched_off_is_neither_listed_nor_taken_away_by_a_save()
    {
        var off = Real.WithNodeOff(PermissionCodes.Administration.Basic.Branches.Menu);
        var stored = new[] { new StoredGrant(off.Id(Company), "view"), new StoredGrant(off.Id(Branch), "view") };

        RolePermissionPlanner.Manageable(off.Index, stored).Select(grant => grant.NodeCode).ShouldBe([Company]);

        var plan = RolePermissionPlanner.Plan(off.Index, stored, [new GrantItem(Company, "view")], TestCatalog.Caller(off.Everything())).Value;

        plan.IsEmpty.ShouldBeTrue("the grant that cannot be seen is left exactly as it is");
        plan.ToRemove.ShouldBeEmpty();
    }

    [Fact]
    public void A_grant_for_an_action_the_node_no_longer_offers_is_left_alone_too()
    {
        var off = Real.WithPermissionOff(PermissionCodes.Administration.Basic.Companies.Company.Print);
        var stored = new[] { new StoredGrant(off.Id(Company), "print"), new StoredGrant(off.Id(Company), "view") };

        RolePermissionPlanner.Manageable(off.Index, stored).Select(grant => grant.ActionCode).ShouldBe(["view"]);
        RolePermissionPlanner.Plan(off.Index, stored, [new GrantItem(Company, "view")], TestCatalog.Caller(off.Everything())).Value.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void The_grants_a_screen_may_manage_are_in_the_order_of_the_menu_without_repeats()
    {
        var stored = new[] { Stored(Year, "view"), Stored(Branch, "edit"), Stored(Company, "view"), Stored(Branch, "view"), Stored(Company, "view") };

        Shown(RolePermissionPlanner.Manageable(Real.Index, stored)).ShouldBe([$"{Company}|view", $"{Branch}|view", $"{Branch}|edit", $"{Year}|view"]);
    }
}
