using System.Reflection;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Branches;

public sealed class BranchTests
{
    private static BranchProfile Profile(string code = "DXB", string name = "Dubai Branch") => new(code, name);

    [Fact]
    public void A_new_branch_holds_what_it_was_given_and_is_switched_on()
    {
        var branch = Branch.Create(new BranchProfile("DXB-1", "Dubai Branch", "dxb@abc.example", "+971 4 000 0000", "Street 1", "Floor 2", "Dubai", "Dubai", "00000", "AE"));

        branch.Code.ShouldBe("DXB-1");
        branch.NormalizedCode.ShouldBe("DXB-1");
        branch.Name.ShouldBe("Dubai Branch");
        branch.Email.ShouldBe("dxb@abc.example");
        branch.Phone.ShouldBe("+971 4 000 0000");
        branch.AddressLine1.ShouldBe("Street 1");
        branch.AddressLine2.ShouldBe("Floor 2");
        branch.City.ShouldBe("Dubai");
        branch.State.ShouldBe("Dubai");
        branch.PostalCode.ShouldBe("00000");
        branch.CountryCode.ShouldBe("AE");
        branch.IsActive.ShouldBeTrue();
        branch.HasRaisedActivities.ShouldBeFalse();
    }

    [Fact]
    public void A_new_branch_names_no_company_because_the_platform_stamps_the_one_being_worked_in()
    {
        Branch.Create(Profile()).CompanyId.ShouldBe(0);
    }

    [Fact]
    public void What_is_typed_is_tidied_before_it_is_kept()
    {
        var branch = Branch.Create(new BranchProfile("  dxb ", "  Dubai  ", Email: "", Phone: "  ", CountryCode: " ae ", City: "\t"));

        branch.Code.ShouldBe("dxb");
        branch.NormalizedCode.ShouldBe("DXB");
        branch.Name.ShouldBe("Dubai");
        branch.Email.ShouldBeNull();
        branch.Phone.ShouldBeNull();
        branch.CountryCode.ShouldBe("AE");
        branch.City.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("a.b")]
    public void A_code_that_is_not_one_is_refused_as_a_bug_not_a_mistake(string code)
    {
        Should.Throw<DomainException>(() => Branch.Create(Profile(code))).Code.ShouldBe("branch.invalid_code");
    }

    [Fact]
    public void A_branch_needs_a_name()
    {
        Should.Throw<DomainException>(() => Branch.Create(Profile(name: " "))).Code.ShouldBe("branch.invalid_name");
    }

    [Fact]
    public void Updating_replaces_everything_the_branch_says_about_itself()
    {
        var branch = Branch.Create(new BranchProfile("DXB", "Dubai Branch", Email: "old@abc.example", City: "Dubai"));

        branch.Update(new BranchProfile("DXB2", "Dubai Main", City: "Abu Dhabi", CountryCode: "ae"));

        branch.Code.ShouldBe("DXB2");
        branch.NormalizedCode.ShouldBe("DXB2");
        branch.Name.ShouldBe("Dubai Main");
        branch.Email.ShouldBeNull();
        branch.City.ShouldBe("Abu Dhabi");
        branch.CountryCode.ShouldBe("AE");
    }

    [Fact]
    public void Switching_off_and_on_records_a_named_activity_each_time()
    {
        var branch = Branch.Create(Profile(name: "Dubai Branch"));

        branch.Deactivate().ShouldBeTrue();
        var off = branch.TakeRaisedActivities().ShouldHaveSingleItem();
        off.ActivityType.ShouldBe("ChangeStatus");
        off.Description.ShouldBe("Deactivated Branch 'Dubai Branch'");
        off.OldValues!.Value.GetRawText().ShouldBe("""{"isActive":true}""");
        off.NewValues!.Value.GetRawText().ShouldBe("""{"isActive":false}""");

        branch.Activate().ShouldBeTrue();
        branch.TakeRaisedActivities().ShouldHaveSingleItem().Description.ShouldBe("Activated Branch 'Dubai Branch'");
    }

    [Fact]
    public void Asking_for_the_state_it_already_has_changes_nothing_and_records_nothing()
    {
        var branch = Branch.Create(Profile());

        branch.Activate().ShouldBeFalse();
        branch.HasRaisedActivities.ShouldBeFalse();
    }

    [Fact]
    public void It_belongs_to_one_company_and_nothing_can_set_that_from_outside()
    {
        typeof(Branch).IsAssignableTo(typeof(CompanyEntity)).ShouldBeTrue();
        typeof(Branch).IsAssignableTo(typeof(ICompanyScoped)).ShouldBeTrue();
        typeof(Branch).IsAssignableTo(typeof(IBranchScoped)).ShouldBeFalse("it is the table branches refer to, not a record made in one");

        // A protected setter: the platform stamps it, a request can never bind it.
        typeof(Branch).GetProperty(nameof(Branch.CompanyId))!.SetMethod!.IsPublic.ShouldBeFalse();
    }

    [Fact]
    public void The_status_is_left_out_of_the_generic_update_and_the_activity_log_names_it_by_its_name()
    {
        typeof(Branch).GetProperty(nameof(Branch.IsActive))!.IsDefined(typeof(RecordedByActivityAttribute), inherit: true).ShouldBeTrue();
        typeof(Branch).GetProperty(nameof(Branch.NormalizedCode))!.IsDefined(typeof(OperationalDataAttribute), inherit: true).ShouldBeTrue();

        var scope = typeof(Branch).GetCustomAttribute<ActivityScopeAttribute>().ShouldNotBeNull();
        scope.Module.ShouldBe("Administration");
        scope.Section.ShouldBe("Basic");
        Branch.Create(Profile(name: "Dubai Branch")).AuditLabel.ShouldBe("Dubai Branch");
    }
}
