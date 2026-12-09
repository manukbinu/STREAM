using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Tests.Preferences;

public sealed class UserPreferenceTests
{
    [Fact]
    public void A_new_row_belongs_to_one_user_and_holds_what_it_was_given()
    {
        var row = UserPreference.Create(42, """{"appearance.mode":"dark"}""");

        row.UserId.ShouldBe(42);
        row.Settings.ShouldBe("""{"appearance.mode":"dark"}""");
        row.IsDeleted.ShouldBeFalse();
    }

    [Fact]
    public void Replacing_swaps_the_whole_set()
    {
        var row = UserPreference.Create(42, """{"appearance.mode":"dark","typography.scale":"large"}""");

        row.Replace("""{"appearance.density":"compact"}""");

        row.Settings.ShouldBe("""{"appearance.density":"compact"}""");
        row.UserId.ShouldBe(42);
    }

    [Fact]
    public void The_activity_log_names_the_row_by_its_user_and_files_it_under_settings_appearance()
    {
        var row = UserPreference.Create(42, "{}");
        var scope = typeof(UserPreference).GetCustomAttributes(typeof(ActivityScopeAttribute), inherit: true).Cast<ActivityScopeAttribute>().Single();

        row.AuditLabel.ShouldBe("user 42");
        scope.Module.ShouldBe("Settings");
        scope.Section.ShouldBe("Appearance");
    }

    [Fact]
    public void It_is_an_ordinary_audited_entity_with_the_eight_columns()
    {
        typeof(UserPreference).IsAssignableTo(typeof(AuditableEntity)).ShouldBeTrue();
        typeof(UserPreference).IsAssignableTo(typeof(IHasAuditLabel)).ShouldBeTrue();
    }
}
