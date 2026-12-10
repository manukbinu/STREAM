using System.Reflection;
using System.Text.Json;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Tests.Users;

/// <summary>What a person's record does when an administrator works on it: each change of state is one named activity, raised by the record itself, only when something changed.</summary>
public sealed class UserAdministrationDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private static User Ada() => User.Create("Ada", "Ada Lovelace", "ada@example.test", "hash");

    private static IReadOnlyList<RaisedActivity> Raised(User user) => user.TakeRaisedActivities();

    // --- switching on and off -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Switching_a_person_off_raises_one_activity_with_the_old_and_new_state()
    {
        var user = Ada();

        user.Deactivate().IsSuccess.ShouldBeTrue();

        user.IsActive.ShouldBeFalse();
        var activity = Raised(user).ShouldHaveSingleItem();
        activity.ActivityType.ShouldBe(ActivityTypes.ChangeUserStatus);
        activity.Description.ShouldContain("'Ada'");
        activity.OldValues!.Value.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        activity.NewValues!.Value.GetProperty("isActive").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public void Switching_them_on_again_raises_another_and_repeating_either_raises_nothing()
    {
        var user = Ada();
        user.Deactivate();
        Raised(user);

        user.Deactivate().IsSuccess.ShouldBeTrue();
        Raised(user).ShouldBeEmpty("already off");

        user.Activate().IsSuccess.ShouldBeTrue();
        Raised(user).ShouldHaveSingleItem().NewValues!.Value.GetProperty("isActive").GetBoolean().ShouldBeTrue();

        user.Activate().IsSuccess.ShouldBeTrue();
        Raised(user).ShouldBeEmpty("already on");
    }

    [Fact]
    public void The_system_identity_cannot_be_changed_in_any_way_and_raises_nothing()
    {
        var system = User.CreateSystem();

        system.Activate().Error.Code.ShouldBe("user.system_immutable");
        system.Deactivate().Error.Code.ShouldBe("user.system_immutable");
        system.ResetPassword("hash").Error.Code.ShouldBe("user.system_immutable");
        system.ChangeAccess(1, null, "x", new { }, new { }).Error.Code.ShouldBe("user.system_immutable");
        Raised(system).ShouldBeEmpty();
        system.PasswordHash.ShouldBeNull();
        system.DefaultCompanyId.ShouldBeNull();
    }

    // --- resetting the password -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_reset_sets_the_hash_demands_a_new_password_ends_a_lockout_and_raises_one_activity_without_any_secret()
    {
        var user = Ada();
        for (var i = 0; i < 5; i++)
        {
            user.RegisterFailedLogin(Now, 5, TimeSpan.FromMinutes(15));
        }

        user.IsLockedOut(Now).ShouldBeTrue();

        user.ResetPassword("the-new-hash").IsSuccess.ShouldBeTrue();

        user.PasswordHash.ShouldBe("the-new-hash");
        user.MustChangePassword.ShouldBeTrue();
        user.IsLockedOut(Now).ShouldBeFalse();
        user.FailedLoginCount.ShouldBe(0);

        var activity = Raised(user).ShouldHaveSingleItem();
        activity.ActivityType.ShouldBe(ActivityTypes.ResetPassword);
        JsonSerializer.Serialize(activity).ShouldNotContain("the-new-hash");
        activity.OldValues.ShouldBeNull();
        activity.NewValues.ShouldBeNull();
    }

    // --- where they start -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Changing_the_access_sets_where_the_person_starts_and_raises_one_activity_with_what_it_was_and_is()
    {
        var user = Ada();

        user.ChangeAccess(10, 101, "Changed the companies", new { before = 1 }, new { after = 2 }).IsSuccess.ShouldBeTrue();

        user.DefaultCompanyId.ShouldBe(10);
        user.DefaultBranchId.ShouldBe(101);
        var activity = Raised(user).ShouldHaveSingleItem();
        activity.ActivityType.ShouldBe(ActivityTypes.ChangeUserAccess);
        activity.Description.ShouldBe("Changed the companies");
        activity.OldValues!.Value.GetProperty("before").GetInt32().ShouldBe(1);
        activity.NewValues!.Value.GetProperty("after").GetInt32().ShouldBe(2);
    }

    [Fact]
    public void A_default_can_be_cleared()
    {
        var user = Ada();
        user.ChangeAccess(10, 101, "x", new { }, new { });

        user.ChangeAccess(null, null, "y", new { }, new { }).IsSuccess.ShouldBeTrue();

        user.DefaultCompanyId.ShouldBeNull();
        user.DefaultBranchId.ShouldBeNull();
    }

    [Fact]
    public void A_default_branch_without_a_default_company_is_refused_and_nothing_changes()
    {
        var user = Ada();

        var result = user.ChangeAccess(null, 101, "x", new { }, new { });

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("access.invalid_default");
        user.DefaultBranchId.ShouldBeNull();
        Raised(user).ShouldBeEmpty();
    }

    [Fact]
    public void A_change_of_roles_is_one_activity_against_the_person()
    {
        var user = Ada();

        user.RecordRoleChange("Changed the roles", new { roles = Array.Empty<string>() }, new { roles = new[] { "viewer" } });

        var activity = Raised(user).ShouldHaveSingleItem();
        activity.ActivityType.ShouldBe(ActivityTypes.ChangeUserRole);
        activity.Description.ShouldBe("Changed the roles");
    }

    [Fact]
    public void Raised_activities_are_handed_over_once()
    {
        var user = Ada();
        user.Deactivate();

        user.HasRaisedActivities.ShouldBeTrue();
        Raised(user).Count.ShouldBe(1);
        user.HasRaisedActivities.ShouldBeFalse();
    }

    // --- every company ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_new_person_does_not_have_every_company_and_starts_nowhere()
    {
        var user = Ada();

        user.HasAllCompaniesAccess.ShouldBeFalse();
        user.DefaultCompanyId.ShouldBeNull();
        user.DefaultBranchId.ShouldBeNull();
    }

    [Fact]
    public void Giving_every_company_is_possible_only_from_the_seed_and_the_migrator_and_is_idempotent()
    {
        var user = Ada();

        user.GrantAllCompaniesAccess();
        user.GrantAllCompaniesAccess();

        user.HasAllCompaniesAccess.ShouldBeTrue();

        // Nothing public does it: no property setter, and the method is not visible to the application project (which is what every request runs in).
        var grant = typeof(User).GetMethod(nameof(User.GrantAllCompaniesAccess), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        grant.ShouldNotBeNull();
        grant.IsPublic.ShouldBeFalse();
        typeof(User).GetProperty(nameof(User.HasAllCompaniesAccess))!.SetMethod!.IsPublic.ShouldBeFalse();
    }

    [Fact]
    public void The_application_project_cannot_see_the_domains_internals()
    {
        // The domain makes its internals visible to Infrastructure and to tests, and to nobody else.
        var visibleTo = typeof(User).Assembly
            .GetCustomAttributes(typeof(System.Runtime.CompilerServices.InternalsVisibleToAttribute), inherit: false)
            .Cast<System.Runtime.CompilerServices.InternalsVisibleToAttribute>()
            .Select(attribute => attribute.AssemblyName)
            .Order()
            .ToList();

        visibleTo.ShouldBe(["CompanyERP.Identity.Infrastructure", "CompanyERP.Identity.Tests", "CompanyERP.Services.IntegrationTests"]);
    }

    // --- passwords and activities -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_properties_that_hold_secrets_or_noise_stay_out_of_the_activity_log_and_the_ones_recorded_by_activities_say_so()
    {
        static bool Has<T>(string property) where T : class => Attribute.IsDefined(typeof(T).GetProperty(property)!, typeof(RecordedByActivityAttribute));

        Has<User>(nameof(User.IsActive)).ShouldBeTrue();
        Has<User>(nameof(User.MustChangePassword)).ShouldBeTrue();
        Has<User>(nameof(User.DefaultCompanyId)).ShouldBeTrue();
        Has<User>(nameof(User.DefaultBranchId)).ShouldBeTrue();
        Has<Role>(nameof(Role.IsActive)).ShouldBeTrue();
        Attribute.IsDefined(typeof(User).GetProperty(nameof(User.PasswordHash))!, typeof(SensitiveDataAttribute)).ShouldBeTrue();
    }
}

/// <summary>The activity names the domain raises are the platform's own: the domain does not reference the contracts, so a test keeps the two together.</summary>
public sealed class ActivityNameAgreementTests
{
    [Fact]
    public void The_domains_activity_names_are_the_activity_types_of_the_contracts()
    {
        UserActivities.ChangeStatus.ShouldBe(ActivityTypes.ChangeUserStatus);
        UserActivities.ResetPassword.ShouldBe(ActivityTypes.ResetPassword);
        UserActivities.ChangePassword.ShouldBe(ActivityTypes.ChangePassword);
        UserActivities.ChangeRoles.ShouldBe(ActivityTypes.ChangeUserRole);
        UserActivities.ChangeAccess.ShouldBe(ActivityTypes.ChangeUserAccess);
        RoleActivities.ChangeStatus.ShouldBe(ActivityTypes.ChangeStatus);
    }

    [Fact]
    public void The_application_lifts_the_soft_delete_filter_by_the_platforms_own_name()
    {
        SoftDeleted.FilterName.ShouldBe(ErpFilters.SoftDelete);
    }
}

/// <summary>A role switched on or off is one activity, and a role a person does not hold is not their business.</summary>
public sealed class RoleStatusDomainTests
{
    private static Role Viewer() => Role.Create("viewer", "Viewer", "Reads");

    [Fact]
    public void Switching_a_role_off_and_on_raises_one_activity_each_and_repeating_raises_none()
    {
        var role = Viewer();

        role.Deactivate().IsSuccess.ShouldBeTrue();
        var off = role.TakeRaisedActivities().ShouldHaveSingleItem();
        off.ActivityType.ShouldBe(ActivityTypes.ChangeStatus);
        off.Description.ShouldContain("Viewer");
        off.NewValues!.Value.GetProperty("isActive").GetBoolean().ShouldBeFalse();

        role.Deactivate().IsSuccess.ShouldBeTrue();
        role.TakeRaisedActivities().ShouldBeEmpty();

        role.Activate().IsSuccess.ShouldBeTrue();
        role.TakeRaisedActivities().ShouldHaveSingleItem().NewValues!.Value.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        role.Activate().IsSuccess.ShouldBeTrue();
        role.TakeRaisedActivities().ShouldBeEmpty();
    }

    [Fact]
    public void A_system_role_cannot_be_edited_or_switched_and_raises_nothing()
    {
        var system = Role.Create(SystemRoles.SystemAdministrator, "System Administrator", null, isSystem: true);

        system.Edit("x", null).Error.Code.ShouldBe("role.system_immutable");
        system.Deactivate().Error.Code.ShouldBe("role.system_immutable");
        system.Activate().Error.Code.ShouldBe("role.system_immutable");
        system.TakeRaisedActivities().ShouldBeEmpty();
        system.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void Editing_a_role_changes_its_name_and_description_but_never_its_code()
    {
        var role = Viewer();

        role.Edit("Reader", null).IsSuccess.ShouldBeTrue();

        role.Name.ShouldBe("Reader");
        role.Description.ShouldBeNull();
        role.Code.ShouldBe("viewer");
    }
}
