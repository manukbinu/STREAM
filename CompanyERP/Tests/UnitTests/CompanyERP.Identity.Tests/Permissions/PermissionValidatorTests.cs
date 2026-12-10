using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.SharedKernel.Paging;
using FluentValidation;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>Every field rule of the permission endpoints: what is wrong with a request as it is sent, before anything is looked up.</summary>
public sealed class PermissionValidatorTests
{
    private static readonly SaveRolePermissionsCommandValidator Role = new();
    private static readonly SaveUserRuleCommandValidator Rule = new();
    private static readonly AddRoleMemberCommandValidator Member = new();
    private static readonly ListRoleMembersQueryValidator Members = new();

    private static Dictionary<string, string[]> Problems<T>(IValidator<T> validator, T instance) =>
        validator.Validate(instance).Errors
            .GroupBy(error => CompanyERP.SharedKernel.Results.FieldKeys.Normalize(error.PropertyName))
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());

    // --- what a role grants -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_role_is_saved_with_the_version_it_was_read_at_and_every_grant_it_is_to_have()
    {
        Problems(Role, new SaveRolePermissionsCommand(1, 7, [new GrantItem("a.b", "view")])).ShouldBeEmpty();
        Problems(Role, new SaveRolePermissionsCommand(1, 0, [])).ShouldBeEmpty("an empty list is a role that grants nothing");
    }

    [Fact]
    public void The_version_and_the_list_must_be_sent_because_leaving_them_out_would_be_taken_for_a_clear_or_an_overwrite()
    {
        Problems(Role, new SaveRolePermissionsCommand(1, null, [])).Keys.ShouldBe(["version"]);
        Problems(Role, new SaveRolePermissionsCommand(1, 7, null)).Keys.ShouldBe(["grants"]);
        Problems(Role, new SaveRolePermissionsCommand(1, null, null)).Keys.Order().ToList().ShouldBe(["grants", "version"]);
    }

    [Fact]
    public void A_grant_that_is_null_is_named_by_its_place_and_there_are_never_more_than_two_thousand()
    {
        Problems(Role, new SaveRolePermissionsCommand(1, 7, [new GrantItem("a", "view"), null!])).Keys.ShouldBe(["grants[1]"]);
        Problems(Role, new SaveRolePermissionsCommand(1, 7, [.. Enumerable.Repeat(new GrantItem("a", "view"), 2000)])).ShouldBeEmpty();
        Problems(Role, new SaveRolePermissionsCommand(1, 7, [.. Enumerable.Repeat(new GrantItem("a", "view"), 2001)])).Keys.ShouldBe(["grants"]);
    }

    // --- a person's rule --------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("grant")]
    [InlineData("deny")]
    [InlineData("Grant")]
    [InlineData(" DENY ")]
    public void The_effect_is_grant_or_deny_whatever_its_case(string effect)
    {
        Problems(Rule, new SaveUserRuleCommand(1, "a.b", "view", effect, "because")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("allow")]
    [InlineData("revoke")]
    public void Anything_else_is_not_an_effect(string? effect)
    {
        Problems(Rule, new SaveUserRuleCommand(1, "a.b", "view", effect, "because"))["effect"].ShouldBe(["The effect is grant or deny."]);
    }

    [Fact]
    public void The_node_and_the_action_must_be_sent()
    {
        Problems(Rule, new SaveUserRuleCommand(1, null, null, "grant", null)).Keys.Order().ToList().ShouldBe(["action", "node"]);
        Problems(Rule, new SaveUserRuleCommand(1, " ", "", "grant", null)).Keys.Order().ToList().ShouldBe(["action", "node"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_denial_needs_a_reason_and_a_grant_does_not(string? reason)
    {
        Problems(Rule, new SaveUserRuleCommand(1, "a.b", "view", "deny", reason))["reason"].ShouldBe(["Give the reason for taking this permission away."]);
        Problems(Rule, new SaveUserRuleCommand(1, "a.b", "view", "grant", reason)).ShouldBeEmpty();
    }

    [Fact]
    public void A_reason_is_at_most_five_hundred_characters_whatever_the_effect()
    {
        Problems(Rule, new SaveUserRuleCommand(1, "a.b", "view", "deny", new string('x', 500))).ShouldBeEmpty();
        Problems(Rule, new SaveUserRuleCommand(1, "a.b", "view", "deny", new string('x', 501))).Keys.ShouldBe(["reason"]);
        Problems(Rule, new SaveUserRuleCommand(1, "a.b", "view", "grant", new string('x', 501))).Keys.ShouldBe(["reason"]);
        Problems(Rule, new SaveUserRuleCommand(1, "a.b", "view", "deny", " " + new string('x', 500) + " ")).ShouldBeEmpty("the spaces around a reason are not part of it");
    }

    // --- the people of a role ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_person_must_be_chosen_to_be_given_a_role()
    {
        Problems(Member, new AddRoleMemberCommand(1, 5)).ShouldBeEmpty();
        Problems(Member, new AddRoleMemberCommand(1, null)).Keys.ShouldBe(["userId"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("all")]
    [InlineData("ACTIVE")]
    [InlineData("inactive")]
    [InlineData("deleted")]
    public void The_people_of_a_role_are_listed_by_the_status_of_the_lists(string? status)
    {
        Problems(Members, new ListRoleMembersQuery(1, new PageRequest(), status)).ShouldBeEmpty();
    }

    [Fact]
    public void A_status_that_is_none_of_the_four_is_a_400_on_the_status()
    {
        Problems(Members, new ListRoleMembersQuery(1, new PageRequest(), "nonsense")).Keys.ShouldBe(["status"]);
    }
}
