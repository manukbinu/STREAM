using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>
/// Giving a person a permission directly, taking one away, and lifting a rule, as pure decisions. A grant is held to the rule of every grant; lifting a denial gives back what it took;
/// nobody forbids themselves the means to manage access; and a denial never leaves nobody able to administer.
/// </summary>
public sealed class UserRulePlannerTests
{
    private const long Caller = 1000;
    private const long Target = 2000;

    private const string Company = PermissionCodes.Administration.Basic.Companies.Company.Page;
    private const string Branch = PermissionCodes.Administration.Basic.Branches.Branch.Page;
    private const string Access = PermissionCodes.Administration.Basic.Users.Access.Page;
    private const string RolePermissions = PermissionCodes.Administration.Basic.Roles.Permissions.Page;
    private const string Administration = PermissionCodes.Administration.Module;

    private static readonly TestCatalog Real = TestCatalog.Real();

    private static StoredRule Stored(long id, string node, string action, PermissionEffect effect, string? reason = null) => new(id, Real.Id(node), action, effect, reason);

    private static RulePlanInput Input(
        SecuritySnapshot? caller = null,
        long target = Target,
        IEnumerable<RoleGrantInfo>? roleGrants = null,
        IEnumerable<StoredRule>? rules = null,
        IEnumerable<AdministratorAccess>? administrators = null) =>
        new(Real.Index, caller ?? TestCatalog.Caller(Real.Everything(), Caller), target, [.. roleGrants ?? []], [.. rules ?? []], [.. administrators ?? []]);

    private static SecuritySnapshot Holding(params string[] codes) => TestCatalog.Caller(codes, Caller);

    // --- setting a rule ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_grant_the_caller_holds_is_added_and_is_a_grant_permission()
    {
        var plan = UserRulePlanner.PlanSet(Input(), Company, "view", PermissionEffect.Grant, "covers for Ada").Value;

        plan.Kind.ShouldBe(RuleChangeKind.Added);
        plan.ActivityType.ShouldBe(ActivityTypes.GrantPermission);
        plan.Place.NodeCode.ShouldBe(Company);
        plan.Place.ActionCode.ShouldBe("view");
        plan.Before.ShouldBe(RuleState.None);
        plan.After.ShouldBe(new RuleState(PermissionEffect.Grant, "covers for Ada"));
        plan.Existing.ShouldBeNull();
    }

    [Fact]
    public void A_grant_the_caller_does_not_hold_is_refused_and_names_what_is_missing()
    {
        var result = UserRulePlanner.PlanSet(Input(Holding(PermissionCodes.Administration.Basic.Companies.Company.View)), Company, "all", PermissionEffect.Grant, null);

        result.Error.Code.ShouldBe("permissions.exceeds_yours");
        result.Error.Type.ShouldBe(ErrorType.Forbidden);
        result.Error.Message.ShouldContain(PermissionCodes.Administration.Basic.Companies.Company.Edit);
    }

    [Fact]
    public void A_grant_on_a_higher_node_needs_everything_it_covers_and_reopen_locked_is_not_given_by_one_who_lacks_it()
    {
        const string reopenLocked = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked;
        var caller = TestCatalog.Caller(Real.Everything().Where(code => code != reopenLocked), Caller);

        foreach (var (node, action) in new[] { (PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page, "reopen-locked"), (Administration, "all"), (PermissionCodes.Administration.Basic.Section, "all") })
        {
            var result = UserRulePlanner.PlanSet(Input(caller), node, action, PermissionEffect.Grant, null);

            result.Error.Code.ShouldBe("permissions.exceeds_yours", $"{action} on {node}");
            result.Error.Message.ShouldContain(reopenLocked);
        }

        UserRulePlanner.PlanSet(Input(caller), PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page, "reopen", PermissionEffect.Grant, null).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_denial_needs_no_permission_to_give_and_is_a_revoke_permission()
    {
        var plan = UserRulePlanner.PlanSet(Input(Holding()), Company, "all", PermissionEffect.Deny, "left the company").Value;

        plan.Kind.ShouldBe(RuleChangeKind.Added);
        plan.ActivityType.ShouldBe(ActivityTypes.RevokePermission);
        plan.After.ShouldBe(new RuleState(PermissionEffect.Deny, "left the company"));
    }

    [Fact]
    public void A_rule_for_a_node_and_action_that_already_has_one_replaces_it_and_the_activity_follows_the_direction()
    {
        var grant = Stored(7, Company, "view", PermissionEffect.Grant, "was needed");
        var deny = Stored(8, Company, "edit", PermissionEffect.Deny, "no more");

        var toDeny = UserRulePlanner.PlanSet(Input(rules: [grant]), Company, "view", PermissionEffect.Deny, "changed my mind").Value;
        toDeny.Kind.ShouldBe(RuleChangeKind.Changed);
        toDeny.ActivityType.ShouldBe(ActivityTypes.RevokePermission);
        toDeny.Existing.ShouldBe(grant);
        toDeny.Before.ShouldBe(new RuleState(PermissionEffect.Grant, "was needed"));

        var toGrant = UserRulePlanner.PlanSet(Input(rules: [deny]), Company, "edit", PermissionEffect.Grant, null).Value;
        toGrant.Kind.ShouldBe(RuleChangeKind.Changed);
        toGrant.ActivityType.ShouldBe(ActivityTypes.GrantPermission);
        toGrant.Existing.ShouldBe(deny);
    }

    [Fact]
    public void Turning_a_denial_into_a_grant_is_held_to_the_rule_of_a_grant()
    {
        var deny = Stored(8, Company, "edit", PermissionEffect.Deny, "no more");

        var result = UserRulePlanner.PlanSet(Input(Holding(), rules: [deny]), Company, "edit", PermissionEffect.Grant, null);

        result.Error.Code.ShouldBe("permissions.exceeds_yours");
    }

    [Fact]
    public void The_same_rule_again_changes_nothing_and_asks_nothing_of_the_caller()
    {
        var grant = Stored(7, Company, "view", PermissionEffect.Grant, "covers");

        var plan = UserRulePlanner.PlanSet(Input(Holding(), rules: [grant]), Company, "view", PermissionEffect.Grant, "  covers ").Value;

        plan.IsEmpty.ShouldBeTrue();
        plan.Kind.ShouldBe(RuleChangeKind.Unchanged);
    }

    [Fact]
    public void Only_the_reason_changing_gives_and_takes_nothing_so_none_of_the_rules_about_giving_apply()
    {
        var grant = Stored(7, Company, "view", PermissionEffect.Grant, "old");
        var deny = Stored(8, Access, "edit", PermissionEffect.Deny, "old");

        var grantReason = UserRulePlanner.PlanSet(Input(Holding(), rules: [grant]), Company, "view", PermissionEffect.Grant, "new").Value;
        grantReason.Kind.ShouldBe(RuleChangeKind.Changed);
        grantReason.ActivityType.ShouldBe(ActivityTypes.GrantPermission, "an explanation of a grant is of the grant");

        // Their own denial of the means to manage access, only explained better: not a new lock-out, because it is already in place.
        var denyReason = UserRulePlanner.PlanSet(Input(Holding(), target: Caller, rules: [deny]), Access, "edit", PermissionEffect.Deny, "new").Value;
        denyReason.Kind.ShouldBe(RuleChangeKind.Changed);
        denyReason.ActivityType.ShouldBe(ActivityTypes.RevokePermission);
    }

    [Fact]
    public void A_blank_reason_is_no_reason_and_a_reason_is_kept_trimmed()
    {
        UserRulePlanner.CleanReason("  ").ShouldBeNull();
        UserRulePlanner.CleanReason(null).ShouldBeNull();
        UserRulePlanner.CleanReason("  because ").ShouldBe("because");
        UserRulePlanner.PlanSet(Input(), Company, "view", PermissionEffect.Grant, "   ").Value.After.Reason.ShouldBeNull();
    }

    // --- what the rule is about --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_node_that_is_not_in_the_catalog_is_unknown_and_the_field_is_node()
    {
        var result = UserRulePlanner.PlanSet(Input(), "administration.nowhere", "view", PermissionEffect.Grant, null);

        result.Error.Code.ShouldBe("permissions.unknown_node");
        result.Error.Type.ShouldBe(ErrorType.BusinessRule);
        result.Error.FieldErrors!.Keys.ShouldBe(["node"]);
        UserRulePlanner.PlanSet(Input(), null, "view", PermissionEffect.Grant, null).Error.Code.ShouldBe("permissions.unknown_node");
    }

    [Fact]
    public void A_node_that_is_switched_off_is_unknown()
    {
        var off = Real.WithNodeOff(PermissionCodes.Administration.Basic.Companies.Menu);
        var input = new RulePlanInput(off.Index, TestCatalog.Caller(off.Everything(), Caller), Target, [], [], []);

        UserRulePlanner.PlanSet(input, Company, "view", PermissionEffect.Grant, null).Error.Code.ShouldBe("permissions.unknown_node");
    }

    [Fact]
    public void An_action_that_does_not_apply_to_the_node_is_invalid_and_the_field_is_action()
    {
        var result = UserRulePlanner.PlanSet(Input(), Company, "reopen", PermissionEffect.Grant, null);

        result.Error.Code.ShouldBe("permissions.invalid_action");
        result.Error.Type.ShouldBe(ErrorType.BusinessRule);
        result.Error.FieldErrors!.Keys.ShouldBe(["action"]);
        UserRulePlanner.PlanSet(Input(), Company, null, PermissionEffect.Grant, null).Error.Code.ShouldBe("permissions.invalid_action");
        UserRulePlanner.PlanSet(Input(), Company, "all", PermissionEffect.Grant, null).IsSuccess.ShouldBeTrue("all applies everywhere");
    }

    // --- nobody locks themselves out ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(Access, "edit")]
    [InlineData(Access, "all")]
    [InlineData(RolePermissions, "edit")]
    [InlineData(RolePermissions, "all")]
    [InlineData(PermissionCodes.Administration.Basic.Users.Menu, "all")]
    [InlineData(PermissionCodes.Administration.Basic.Roles.Menu, "edit")]
    [InlineData(PermissionCodes.Administration.Basic.Section, "all")]
    [InlineData(PermissionCodes.Administration.Basic.Section, "edit")]
    [InlineData(Administration, "all")]
    [InlineData(Administration, "edit")]
    public void A_denial_that_covers_managing_access_on_the_callers_own_account_is_refused(string node, string action)
    {
        var result = UserRulePlanner.PlanSet(Input(target: Caller), node, action, PermissionEffect.Deny, "testing");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("permissions.cannot_lock_yourself_out");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
    }

    [Theory]
    [InlineData(Access, "view")]
    [InlineData(RolePermissions, "view")]
    [InlineData(PermissionCodes.Administration.Basic.Companies.Company.Page, "all")]
    [InlineData(PermissionCodes.Administration.Basic.Users.User.Page, "edit")]
    [InlineData(PermissionCodes.Administration.Basic.Section, "view")]
    [InlineData(PermissionCodes.Administration.Basic.Section, "delete")]
    [InlineData(PermissionCodes.Settings.LoginPage.Page, "all")]
    public void A_denial_that_leaves_managing_access_alone_is_fine_on_the_callers_own_account(string node, string action)
    {
        UserRulePlanner.PlanSet(Input(target: Caller), node, action, PermissionEffect.Deny, "testing").IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Somebody_elses_means_of_managing_access_may_be_denied_by_the_caller()
    {
        UserRulePlanner.PlanSet(Input(target: Target), Access, "edit", PermissionEffect.Deny, "left the company").IsSuccess.ShouldBeTrue();
        UserRulePlanner.PlanSet(Input(target: Target), Administration, "all", PermissionEffect.Deny, "left the company").IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void The_lock_out_rule_looks_at_what_the_denial_covers_whether_or_not_the_caller_holds_it_today()
    {
        var caller = Holding(PermissionCodes.Administration.Basic.Users.Access.View);

        UserRulePlanner.PlanSet(Input(caller, target: Caller), Access, "edit", PermissionEffect.Deny, "testing").Error.Code.ShouldBe("permissions.cannot_lock_yourself_out");
    }

    // --- somebody is always able to administer ------------------------------------------------------------------------------------------------

    private static AdministratorAccess Administrator(long id, params UserRuleInfo[] rules) =>
        new(id, [Real.RoleGrant(SystemRoles.SystemAdministrator, Administration, "all"), Real.RoleGrant(SystemRoles.SystemAdministrator, "settings", "all")], rules);

    [Fact]
    public void A_denial_that_would_leave_nobody_able_to_administer_is_refused_with_the_last_administrator_code()
    {
        var input = Input(target: Target, administrators: [Administrator(Target)]);

        var result = UserRulePlanner.PlanSet(input, Company, "delete", PermissionEffect.Deny, "no more deleting");

        result.Error.Code.ShouldBe("user.last_administrator");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
    }

    [Fact]
    public void The_same_denial_is_fine_while_another_administrator_keeps_everything_and_for_somebody_who_is_not_one()
    {
        UserRulePlanner.PlanSet(Input(administrators: [Administrator(Target), Administrator(3000)]), Company, "delete", PermissionEffect.Deny, "no more deleting").IsSuccess.ShouldBeTrue();
        UserRulePlanner.PlanSet(Input(administrators: [Administrator(3000)]), Company, "delete", PermissionEffect.Deny, "no more deleting").IsSuccess.ShouldBeTrue();
        UserRulePlanner.PlanSet(Input(administrators: [Administrator(Target)]), PermissionCodes.Settings.LoginPage.Page, "edit", PermissionEffect.Deny, "not theirs to change").IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Changing_a_grant_into_a_denial_is_judged_as_a_denial_and_a_denial_that_replaces_one_is_judged_with_the_rest_of_their_rules()
    {
        var existing = Stored(7, Company, "delete", PermissionEffect.Grant);
        var admin = Administrator(Target, Real.Rule(Company, "delete", PermissionEffect.Grant));

        UserRulePlanner.PlanSet(Input(rules: [existing], administrators: [admin]), Company, "delete", PermissionEffect.Deny, "no more").Error.Code.ShouldBe("user.last_administrator");
    }

    // --- lifting a rule -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Lifting_a_grant_takes_the_permission_away_and_is_a_revoke_permission_that_needs_nothing_of_the_caller()
    {
        var grant = Stored(7, Company, "view", PermissionEffect.Grant, "covers");

        var plan = UserRulePlanner.PlanRemove(Input(Holding(), rules: [grant]), grant).Value;

        plan.Kind.ShouldBe(RuleChangeKind.Removed);
        plan.ActivityType.ShouldBe(ActivityTypes.RevokePermission);
        plan.Before.ShouldBe(new RuleState(PermissionEffect.Grant, "covers"));
        plan.After.ShouldBe(RuleState.None);
        plan.Place.NodeCode.ShouldBe(Company);
    }

    [Fact]
    public void Lifting_a_denial_gives_back_what_it_took_so_the_caller_must_hold_that_and_it_is_a_grant_permission()
    {
        var deny = Stored(7, Company, "view", PermissionEffect.Deny, "no more");
        var roles = new[] { Real.RoleGrant("clerk", Company, "view") };

        var refused = UserRulePlanner.PlanRemove(Input(Holding(), roleGrants: roles, rules: [deny]), deny);
        refused.Error.Code.ShouldBe("permissions.exceeds_yours");
        refused.Error.Message.ShouldContain(PermissionCodes.Administration.Basic.Companies.Company.View);

        var allowed = UserRulePlanner.PlanRemove(Input(Holding(PermissionCodes.Administration.Basic.Companies.Company.View), roleGrants: roles, rules: [deny]), deny).Value;
        allowed.ActivityType.ShouldBe(ActivityTypes.GrantPermission);
        allowed.Before.Effect.ShouldBe(PermissionEffect.Deny);
    }

    [Fact]
    public void Lifting_a_denial_that_gives_back_nothing_because_no_role_grants_it_asks_nothing()
    {
        var deny = Stored(7, Company, "view", PermissionEffect.Deny, "no more");

        UserRulePlanner.PlanRemove(Input(Holding(), rules: [deny]), deny).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Nobody_can_lift_a_denial_given_to_themselves_that_takes_something_they_would_then_hold_beyond_the_denier()
    {
        // They are denied what their role grants, so they do not hold it: lifting their own denial would give it back, and they cannot give what they do not hold.
        var deny = Stored(7, Company, "view", PermissionEffect.Deny, "restricted by the owner");
        var roles = new[] { Real.RoleGrant("clerk", Company, "view") };

        var result = UserRulePlanner.PlanRemove(Input(Holding(), target: Caller, roleGrants: roles, rules: [deny]), deny);

        result.Error.Code.ShouldBe("permissions.exceeds_yours");
    }

    [Fact]
    public void Lifting_one_of_two_denials_that_cover_the_same_permission_gives_back_nothing()
    {
        var narrow = Stored(7, Company, "view", PermissionEffect.Deny, "narrow");
        var wide = Stored(8, Administration, "all", PermissionEffect.Deny, "wide");
        var roles = new[] { Real.RoleGrant("clerk", Company, "view") };

        UserRulePlanner.PlanRemove(Input(Holding(), roleGrants: roles, rules: [narrow, wide]), narrow).IsSuccess.ShouldBeTrue("the wide denial still holds");
    }

    // --- the activity -----------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null, PermissionEffect.Grant, ActivityTypes.GrantPermission)]
    [InlineData(null, PermissionEffect.Deny, ActivityTypes.RevokePermission)]
    [InlineData(PermissionEffect.Grant, PermissionEffect.Deny, ActivityTypes.RevokePermission)]
    [InlineData(PermissionEffect.Deny, PermissionEffect.Grant, ActivityTypes.GrantPermission)]
    [InlineData(PermissionEffect.Grant, null, ActivityTypes.RevokePermission)]
    [InlineData(PermissionEffect.Deny, null, ActivityTypes.GrantPermission)]
    [InlineData(PermissionEffect.Grant, PermissionEffect.Grant, ActivityTypes.GrantPermission)]
    [InlineData(PermissionEffect.Deny, PermissionEffect.Deny, ActivityTypes.RevokePermission)]
    public void The_activity_says_whether_the_change_gives_the_person_more_or_less(PermissionEffect? before, PermissionEffect? after, string expected)
    {
        UserRulePlanner.ActivityTypeOf(before, after).ShouldBe(expected);
    }
}
