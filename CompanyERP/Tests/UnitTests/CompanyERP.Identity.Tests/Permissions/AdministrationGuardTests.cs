using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>
/// There is always somebody who can administer: a denial given to a person never leaves nobody able to. Asked of the whole group, so two administrators cannot take the
/// platform from themselves one after the other.
/// </summary>
public sealed class AdministrationGuardTests
{
    private const string Administration = PermissionCodes.Administration.Module;
    private const string Access = PermissionCodes.Administration.Basic.Users.Access.Page;
    private const string Company = PermissionCodes.Administration.Basic.Companies.Company.Page;
    private const string LoginPage = PermissionCodes.Settings.LoginPage.Page;

    private static readonly TestCatalog Real = TestCatalog.Real();

    /// <summary>Somebody who holds the System Administrator role: every action on every module.</summary>
    private static AdministratorAccess Administrator(long id, params UserRuleInfo[] rules) =>
        new(id, [Real.RoleGrant(SystemRoles.SystemAdministrator, Administration, "all"), Real.RoleGrant(SystemRoles.SystemAdministrator, "settings", "all")], rules);

    /// <summary>Somebody who holds a lesser role: they do not administer, whatever else they hold.</summary>
    private static AdministratorAccess Clerk(long id) => new(id, [Real.RoleGrant("clerk", Company, "all")], []);

    private static bool WouldLeaveNobody(IReadOnlyList<AdministratorAccess> administrators, long target, params UserRuleInfo[] rulesAfter) =>
        AdministrationGuard.WouldLeaveNobody(Real.Index, administrators, target, rulesAfter);

    private static UserRuleInfo Deny(string node, string action) => Real.Rule(node, action, PermissionEffect.Deny, "no longer needed");

    [Fact]
    public void Being_able_to_administer_is_holding_every_switched_on_permission_of_the_administration_module()
    {
        AdministrationGuard.RequiredCodes(Real.Index).ShouldBe(Real.EverythingIn(Administration));
        AdministrationGuard.RequiredCodes(Real.Index).ShouldNotContain(LoginPage + ".view", "another module");
        AdministrationGuard.RequiredCodes(Real.WithPermissionOff(PermissionCodes.Administration.Basic.Companies.Company.Print).Index)
            .ShouldNotContain(PermissionCodes.Administration.Basic.Companies.Company.Print, "a permission that is switched off is not one anybody holds");
        AdministrationGuard.RequiredCodes(TestCatalog.Of([PermissionManifests.Settings]).Index).ShouldBeEmpty("a catalog without the module has nothing to hold");
    }

    [Fact]
    public void A_denial_that_takes_the_whole_module_from_the_only_administrator_leaves_nobody()
    {
        WouldLeaveNobody([Administrator(1)], 1, Deny(Administration, "all")).ShouldBeTrue();
    }

    [Fact]
    public void So_does_a_denial_that_takes_a_part_of_it_even_the_means_to_manage_access_or_one_action_of_one_page()
    {
        WouldLeaveNobody([Administrator(1)], 1, Deny(Access, "edit")).ShouldBeTrue();
        WouldLeaveNobody([Administrator(1)], 1, Deny(Company, "export")).ShouldBeTrue("losing any of the module is losing administration");
        WouldLeaveNobody([Administrator(1)], 1, Deny(PermissionCodes.Administration.Basic.Section, "view")).ShouldBeTrue();
    }

    [Fact]
    public void A_denial_in_another_module_takes_nothing_of_administration_and_is_not_refused()
    {
        WouldLeaveNobody([Administrator(1)], 1, Deny(LoginPage, "edit")).ShouldBeFalse();
        WouldLeaveNobody([Administrator(1)], 1, Deny("settings", "all")).ShouldBeFalse();
    }

    [Fact]
    public void A_rule_that_takes_nothing_does_not_matter_a_grant_or_none_at_all()
    {
        WouldLeaveNobody([Administrator(1)], 1).ShouldBeFalse();
        WouldLeaveNobody([Administrator(1)], 1, Real.Rule(Company, "view", PermissionEffect.Grant)).ShouldBeFalse();
    }

    [Fact]
    public void While_another_administrator_keeps_everything_a_denial_is_fine()
    {
        WouldLeaveNobody([Administrator(1), Administrator(2)], 1, Deny(Administration, "all")).ShouldBeFalse();
        WouldLeaveNobody([Administrator(1), Administrator(2)], 2, Deny(Access, "edit")).ShouldBeFalse();
    }

    [Fact]
    public void The_second_denial_is_the_one_that_leaves_nobody_however_the_two_come_about()
    {
        var first = Deny(Access, "edit");

        // The first was allowed while the second administrator was whole; with it in place, denying the second would leave nobody.
        WouldLeaveNobody([Administrator(1), Administrator(2)], 1, first).ShouldBeFalse();
        WouldLeaveNobody([Administrator(1, first), Administrator(2)], 2, Deny(Access, "edit")).ShouldBeTrue();
        WouldLeaveNobody([Administrator(1, first), Administrator(2)], 2, Deny(LoginPage, "edit")).ShouldBeFalse("this one takes nothing of administration");
    }

    [Fact]
    public void An_administrator_who_has_already_lost_part_of_it_does_not_count_as_able_so_the_other_is_the_last()
    {
        var partial = Administrator(1, Deny(Company, "delete"));

        WouldLeaveNobody([partial, Administrator(2)], 2, Deny(Company, "export")).ShouldBeTrue();
        WouldLeaveNobody([partial, Administrator(2)], 1, Deny(Company, "export")).ShouldBeFalse("they were not able before, so this changes nothing about that");
    }

    [Fact]
    public void Lifting_a_denial_can_never_leave_nobody()
    {
        var denied = Deny(Access, "edit");

        WouldLeaveNobody([Administrator(1, denied)], 1).ShouldBeFalse("nobody was able, and this makes nobody less able");
        WouldLeaveNobody([Administrator(1, denied), Administrator(2)], 2).ShouldBeFalse();
    }

    [Fact]
    public void A_person_who_is_not_one_of_the_administrators_changes_nothing_about_them()
    {
        WouldLeaveNobody([Administrator(1)], 99, Deny(Administration, "all")).ShouldBeFalse();
        WouldLeaveNobody([Administrator(1), Clerk(3)], 3, Deny(Company, "all")).ShouldBeFalse();
    }

    [Fact]
    public void Without_any_administrator_or_with_none_able_nothing_is_refused()
    {
        WouldLeaveNobody([], 1, Deny(Administration, "all")).ShouldBeFalse();
        WouldLeaveNobody([Clerk(3)], 3, Deny(Company, "all")).ShouldBeFalse("nobody could administer before");
    }

    [Fact]
    public void A_catalog_with_no_administration_module_has_nothing_to_protect()
    {
        var settingsOnly = TestCatalog.Of([PermissionManifests.Settings]);

        AdministrationGuard.WouldLeaveNobody(settingsOnly.Index, [new AdministratorAccess(1, [settingsOnly.RoleGrant("system-administrator", "settings", "all")], [])], 1, [settingsOnly.Rule("settings", "all", PermissionEffect.Deny)])
            .ShouldBeFalse();
    }
}
