using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;
using CompanyERP.Identity.Domain.Users;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>What the evaluator says about why, besides what: the node each role grants through, and the reason of the rule that decided. Never a change to what is decided.</summary>
public sealed class EvaluatorExplanationTests
{
    private const string Company = PermissionCodes.Administration.Basic.Companies.Company.Page;
    private const string Basic = PermissionCodes.Administration.Basic.Section;
    private const string Administration = PermissionCodes.Administration.Module;

    private static readonly TestCatalog Real = TestCatalog.Real();

    private static PermissionDecision Decision(EffectivePermissions result, string code) => result.Decisions.Single(decision => decision.Code == code);

    [Fact]
    public void Each_role_is_listed_once_with_the_node_nearest_the_page_it_grants_through()
    {
        var result = Real.Evaluate([Real.RoleGrant("zeta", Administration, "all"), Real.RoleGrant("alpha", Basic, "view"), Real.RoleGrant("alpha", Company, "view"), Real.RoleGrant("alpha", Administration, "all")]);

        var decision = Decision(result, PermissionCodes.Administration.Basic.Companies.Company.View);

        decision.Roles.ShouldBe(["alpha", "zeta"]);
        decision.RoleSources.Select(source => (source.RoleCode, source.NodeCode, source.NodeLevel)).ShouldBe(
        [
            ("alpha", Company, NodeType.Page),
            ("zeta", Administration, NodeType.Module),
        ]);
        decision.SourceNodeCode.ShouldBe(Company, "the decision as a whole still names the nearest node of all");
        decision.Source.ShouldBe(DecisionSource.RoleGrant);
    }

    [Fact]
    public void A_decision_that_is_not_a_role_grant_names_no_role_sources()
    {
        Decision(Real.Evaluate(), PermissionCodes.Administration.Basic.Companies.Company.View).RoleSources.ShouldBeEmpty();
        Decision(Real.Evaluate(rules: [Real.Rule(Company, "view", PermissionEffect.Grant, "r")]), PermissionCodes.Administration.Basic.Companies.Company.View).RoleSources.ShouldBeEmpty();
    }

    [Fact]
    public void The_reason_is_that_of_the_rule_that_decided_the_nearest_node_first_and_on_it_the_rule_for_the_action_itself()
    {
        var result = Real.Evaluate(rules:
        [
            Real.Rule(Administration, "all", PermissionEffect.Deny, "far away"),
            Real.Rule(Basic, "all", PermissionEffect.Deny, "section, any action"),
            Real.Rule(Basic, "view", PermissionEffect.Deny, "section, this action"),
        ]);

        var decision = Decision(result, PermissionCodes.Administration.Basic.Companies.Company.View);
        decision.Source.ShouldBe(DecisionSource.UserDeny);
        decision.SourceNodeCode.ShouldBe(Basic);
        decision.Reason.ShouldBe("section, this action");

        Decision(result, PermissionCodes.Administration.Basic.Companies.Company.Edit).Reason.ShouldBe("section, any action");
    }

    [Fact]
    public void A_denial_decides_before_a_grant_and_a_grant_carries_its_own_reason()
    {
        var grantOnly = Real.Evaluate(rules: [Real.Rule(Company, "view", PermissionEffect.Grant, "cover")]);
        Decision(grantOnly, PermissionCodes.Administration.Basic.Companies.Company.View).Reason.ShouldBe("cover");

        var both = Real.Evaluate(rules: [Real.Rule(Company, "view", PermissionEffect.Grant, "cover"), Real.Rule(Administration, "all", PermissionEffect.Deny, "suspended")]);
        var decision = Decision(both, PermissionCodes.Administration.Basic.Companies.Company.View);
        decision.Source.ShouldBe(DecisionSource.UserDeny);
        decision.Reason.ShouldBe("suspended");
    }

    [Fact]
    public void A_role_decision_has_no_reason_and_a_rule_without_one_has_none()
    {
        Decision(Real.Evaluate([Real.RoleGrant("clerk", Company, "view")]), PermissionCodes.Administration.Basic.Companies.Company.View).Reason.ShouldBeNull();
        Decision(Real.Evaluate(rules: [Real.Rule(Company, "view", PermissionEffect.Grant)]), PermissionCodes.Administration.Basic.Companies.Company.View).Reason.ShouldBeNull();
    }

    [Fact]
    public void Knowing_the_reason_never_changes_what_is_allowed()
    {
        var roleGrants = new[] { Real.RoleGrant("clerk", Basic, "view") };
        var withReasons = new[] { Real.Rule(Company, "edit", PermissionEffect.Grant, "reason"), Real.Rule(Company, "view", PermissionEffect.Deny, "reason") };
        var without = new[] { Real.Rule(Company, "edit", PermissionEffect.Grant), Real.Rule(Company, "view", PermissionEffect.Deny) };

        Real.Evaluate(roleGrants, withReasons).AllowedCodes.ShouldBe(Real.Evaluate(roleGrants, without).AllowedCodes);
    }
}

/// <summary>The activity names the domain raises for permissions are the platform's own: the domain does not reference the contracts, so a test keeps the two together.</summary>
public sealed class PermissionActivityNameTests
{
    [Fact]
    public void The_domains_names_for_granting_and_revoking_are_the_activity_types_of_the_contracts()
    {
        RoleActivities.GrantPermission.ShouldBe(ActivityTypes.GrantPermission);
        RoleActivities.RevokePermission.ShouldBe(ActivityTypes.RevokePermission);
        UserActivities.GrantPermission.ShouldBe(ActivityTypes.GrantPermission);
        UserActivities.RevokePermission.ShouldBe(ActivityTypes.RevokePermission);
    }

    [Fact]
    public void A_role_and_a_person_each_raise_the_entry_they_are_asked_to_record_with_the_values_before_and_after()
    {
        var role = Role.Create("viewer", "Viewer", null);
        role.RecordGrantChange(RoleActivities.GrantPermission, "Granted", new { effect = "none" }, new { effect = "grant" }, new { nodeName = "Company" });

        var raised = role.TakeRaisedActivities().ShouldHaveSingleItem();
        raised.ActivityType.ShouldBe(ActivityTypes.GrantPermission);
        raised.OldValues!.Value.GetProperty("effect").GetString().ShouldBe("none");
        raised.NewValues!.Value.GetProperty("effect").GetString().ShouldBe("grant");
        raised.Details!.Value.GetProperty("nodeName").GetString().ShouldBe("Company");

        var user = User.Create("ada", "Ada", null);
        user.RecordRuleChange(UserActivities.RevokePermission, "Took away", new { effect = "grant" }, new { effect = "deny" });

        user.TakeRaisedActivities().ShouldHaveSingleItem().ActivityType.ShouldBe(ActivityTypes.RevokePermission);
    }
}
