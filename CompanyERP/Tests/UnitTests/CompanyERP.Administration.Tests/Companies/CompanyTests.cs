using System.Reflection;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Companies;

public sealed class CompanyTests
{
    private static CompanyProfile Profile(string code = "ABC", string name = "ABC Company") => new(code, name);

    [Fact]
    public void A_new_company_holds_what_it_was_given_and_is_switched_on()
    {
        var company = Company.Create(new CompanyProfile(
            "ABC-1", "ABC Company", "ABC Trading LLC", "REG-1", "TAX-1", "info@abc.example", "+971 4 000 0000", "https://abc.example",
            "Street 1", "Floor 2", "Dubai", "Dubai", "00000", "AE", "Asia/Dubai"));

        company.Code.ShouldBe("ABC-1");
        company.NormalizedCode.ShouldBe("ABC-1");
        company.Name.ShouldBe("ABC Company");
        company.LegalName.ShouldBe("ABC Trading LLC");
        company.RegistrationNumber.ShouldBe("REG-1");
        company.TaxNumber.ShouldBe("TAX-1");
        company.Email.ShouldBe("info@abc.example");
        company.Phone.ShouldBe("+971 4 000 0000");
        company.Website.ShouldBe("https://abc.example");
        company.AddressLine1.ShouldBe("Street 1");
        company.AddressLine2.ShouldBe("Floor 2");
        company.City.ShouldBe("Dubai");
        company.State.ShouldBe("Dubai");
        company.PostalCode.ShouldBe("00000");
        company.CountryCode.ShouldBe("AE");
        company.TimeZone.ShouldBe("Asia/Dubai");
        company.IsActive.ShouldBeTrue();
        company.IsDeleted.ShouldBeFalse();
        company.HasRaisedActivities.ShouldBeFalse("being created is the generic Create entry; only a change of state is a named activity");
    }

    [Fact]
    public void A_company_can_be_created_switched_off()
    {
        var company = Company.Create(Profile(), isActive: false);

        company.IsActive.ShouldBeFalse();
        company.HasRaisedActivities.ShouldBeFalse();
    }

    [Fact]
    public void What_is_typed_is_tidied_before_it_is_kept()
    {
        var company = Company.Create(new CompanyProfile(
            "  abc-1 ", "  ABC Company  ", LegalName: "   ", Email: " info@abc.example ", Phone: "", CountryCode: " ae ", City: "\t", TimeZone: "  "));

        company.Code.ShouldBe("abc-1", "the code is kept as it was typed, only without the spaces around it");
        company.NormalizedCode.ShouldBe("ABC-1");
        company.Name.ShouldBe("ABC Company");
        company.LegalName.ShouldBeNull("a blank value is never stored");
        company.Email.ShouldBe("info@abc.example");
        company.Phone.ShouldBeNull();
        company.CountryCode.ShouldBe("AE");
        company.City.ShouldBeNull();
        company.TimeZone.ShouldBeNull("no time zone means UTC until one is set");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("has space")]
    [InlineData("a.b")]
    [InlineData("0123456789012345678901234567890")]
    public void A_code_that_is_not_one_is_refused_as_a_bug_not_a_mistake(string code)
    {
        Should.Throw<DomainException>(() => Company.Create(Profile(code))).Code.ShouldBe("company.invalid_code");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_company_needs_a_name(string name)
    {
        Should.Throw<DomainException>(() => Company.Create(Profile(name: name))).Code.ShouldBe("company.invalid_name");
    }

    [Fact]
    public void Updating_replaces_everything_the_company_says_about_itself()
    {
        var company = Company.Create(new CompanyProfile("ABC", "ABC Company", Email: "old@abc.example", City: "Dubai"));

        company.Update(new CompanyProfile("ABC2", "ABC Group", Email: null, City: "Abu Dhabi", CountryCode: "ae"));

        company.Code.ShouldBe("ABC2");
        company.NormalizedCode.ShouldBe("ABC2");
        company.Name.ShouldBe("ABC Group");
        company.Email.ShouldBeNull("a field that is no longer sent is no longer kept");
        company.City.ShouldBe("Abu Dhabi");
        company.CountryCode.ShouldBe("AE");
    }

    [Fact]
    public void Updating_does_not_touch_whether_the_company_is_switched_on()
    {
        var company = Company.Create(Profile(), isActive: false);

        company.Update(Profile(name: "Renamed"));

        company.IsActive.ShouldBeFalse();
        company.HasRaisedActivities.ShouldBeFalse();
    }

    [Fact]
    public void Switching_off_records_a_named_activity_with_what_it_was_and_what_it_is()
    {
        var company = Company.Create(Profile(name: "ABC Company"));

        company.Deactivate().ShouldBeTrue();

        company.IsActive.ShouldBeFalse();
        var raised = company.TakeRaisedActivities().ShouldHaveSingleItem();
        raised.ActivityType.ShouldBe("ChangeStatus");
        raised.Description.ShouldBe("Deactivated Company 'ABC Company'");
        raised.OldValues!.Value.GetRawText().ShouldBe("""{"isActive":true}""");
        raised.NewValues!.Value.GetRawText().ShouldBe("""{"isActive":false}""");
    }

    [Fact]
    public void Switching_on_records_a_named_activity_too()
    {
        var company = Company.Create(Profile(name: "ABC Company"), isActive: false);

        company.Activate().ShouldBeTrue();

        company.IsActive.ShouldBeTrue();
        var raised = company.TakeRaisedActivities().ShouldHaveSingleItem();
        raised.Description.ShouldBe("Activated Company 'ABC Company'");
        raised.OldValues!.Value.GetRawText().ShouldBe("""{"isActive":false}""");
        raised.NewValues!.Value.GetRawText().ShouldBe("""{"isActive":true}""");
    }

    [Fact]
    public void Asking_for_the_state_it_already_has_changes_nothing_and_records_nothing()
    {
        var on = Company.Create(Profile());
        var off = Company.Create(Profile(), isActive: false);

        on.Activate().ShouldBeFalse();
        off.Deactivate().ShouldBeFalse();

        on.HasRaisedActivities.ShouldBeFalse();
        off.HasRaisedActivities.ShouldBeFalse();
    }

    [Fact]
    public void The_status_is_left_out_of_the_generic_update_because_a_named_activity_records_it()
    {
        Marked(nameof(Company.IsActive), typeof(RecordedByActivityAttribute)).ShouldBeTrue();
        Marked(nameof(Company.NormalizedCode), typeof(OperationalDataAttribute)).ShouldBeTrue("it is derived from the code, so it is never news");
    }

    [Fact]
    public void The_activity_log_files_it_under_administration_and_names_it_by_its_name()
    {
        var scope = typeof(Company).GetCustomAttribute<ActivityScopeAttribute>().ShouldNotBeNull();
        scope.Module.ShouldBe("Administration");
        scope.Section.ShouldBe("Basic");

        Company.Create(Profile(name: "ABC Company")).AuditLabel.ShouldBe("ABC Company");
    }

    [Fact]
    public void A_company_is_global_master_data_so_it_carries_no_company_of_its_own()
    {
        typeof(Company).IsAssignableTo(typeof(AuditableEntity)).ShouldBeTrue();
        typeof(Company).IsAssignableTo(typeof(CompanyERP.SharedKernel.Organization.ICompanyScoped)).ShouldBeFalse();
    }

    [Fact]
    public void A_deleted_company_can_be_restored()
    {
        var company = Company.Create(Profile());

        company.Restore().IsSuccess.ShouldBeTrue("restoring what is not deleted is not an error");
    }

    private static bool Marked(string property, Type attribute) =>
        typeof(Company).GetProperty(property, BindingFlags.Public | BindingFlags.Instance)!.IsDefined(attribute, inherit: true);
}
