using CompanyERP.Administration.Application.Companies;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using CompanyERP.Administration.Tests.Support;
using FluentValidation;

namespace CompanyERP.Administration.Tests.Companies;

public sealed class CompanyValidatorTests
{
    private static CompanyInput Valid => new() { Code = "ABC", Name = "ABC Company" };

    private static Dictionary<string, string[]> Failures<T>(IValidator<T> validator, T command) =>
        validator.Validate(command).Errors
            .GroupBy(failure => FieldKeys.Normalize(failure.PropertyName))
            .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).ToArray());

    private static Dictionary<string, string[]> CreateFailures(CompanyInput input) =>
        Failures<CreateCompanyCommand>(new CreateCompanyCommandValidator(), new CreateCompanyCommand(input));

    [Fact]
    public void A_company_with_only_a_code_and_a_name_is_valid()
    {
        CreateFailures(Valid).ShouldBeEmpty();
    }

    [Fact]
    public void A_company_with_everything_filled_in_is_valid()
    {
        var input = new CompanyInput
        {
            Code = "ABC-1_x",
            Name = "ABC Company",
            LegalName = "ABC Trading LLC",
            RegistrationNumber = "REG-1",
            TaxNumber = "TAX-1",
            Email = "info@abc.example",
            Phone = "+971 4 000 0000",
            Website = "https://abc.example",
            AddressLine1 = "Street 1",
            AddressLine2 = "Floor 2",
            City = "Dubai",
            State = "Dubai",
            PostalCode = "00000",
            CountryCode = "AE",
            TimeZone = "Asia/Dubai",
            IsActive = false,
        };

        CreateFailures(input).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void The_code_is_required(string? code)
    {
        CreateFailures(Valid with { Code = code }).ShouldFailWith("code", "Enter the company code.");
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("a.b")]
    [InlineData("a/b")]
    [InlineData("café")]
    public void The_code_uses_letters_digits_hyphens_and_underscores_only(string code)
    {
        CreateFailures(Valid with { Code = code }).ShouldFailWith("code", "The code can use letters, digits, hyphens and underscores only.");
    }

    [Fact]
    public void The_code_is_at_most_thirty_characters_judged_without_the_spaces_around_it()
    {
        CreateFailures(Valid with { Code = new string('A', 30) }).ShouldBeEmpty();
        CreateFailures(Valid with { Code = $"  {new string('A', 30)}  " }).ShouldBeEmpty();
        CreateFailures(Valid with { Code = new string('A', 31) }).ShouldFailWith("code", "The code can have at most 30 characters.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void The_name_is_required(string? name)
    {
        CreateFailures(Valid with { Name = name }).ShouldFailWith("name", "Enter the company name.");
    }

    [Fact]
    public void The_name_is_at_most_two_hundred_characters()
    {
        CreateFailures(Valid with { Name = new string('N', 200) }).ShouldBeEmpty();
        CreateFailures(Valid with { Name = new string('N', 201) }).ShouldFailWith("name", "The name can have at most 200 characters.");
    }

    public static TheoryData<string, int> Limits => new()
    {
        { nameof(CompanyInput.LegalName), OrgText.MaxLegalName },
        { nameof(CompanyInput.RegistrationNumber), OrgText.MaxRegistrationNumber },
        { nameof(CompanyInput.TaxNumber), OrgText.MaxTaxNumber },
        { nameof(CompanyInput.Phone), OrgText.MaxPhone },
        { nameof(CompanyInput.AddressLine1), OrgText.MaxAddressLine },
        { nameof(CompanyInput.AddressLine2), OrgText.MaxAddressLine },
        { nameof(CompanyInput.City), OrgText.MaxCity },
        { nameof(CompanyInput.State), OrgText.MaxState },
        { nameof(CompanyInput.PostalCode), OrgText.MaxPostalCode },
    };

    private static CompanyInput With(string property, string? value) => property switch
    {
        nameof(CompanyInput.LegalName) => Valid with { LegalName = value },
        nameof(CompanyInput.RegistrationNumber) => Valid with { RegistrationNumber = value },
        nameof(CompanyInput.TaxNumber) => Valid with { TaxNumber = value },
        nameof(CompanyInput.Phone) => Valid with { Phone = value },
        nameof(CompanyInput.AddressLine1) => Valid with { AddressLine1 = value },
        nameof(CompanyInput.AddressLine2) => Valid with { AddressLine2 = value },
        nameof(CompanyInput.City) => Valid with { City = value },
        nameof(CompanyInput.State) => Valid with { State = value },
        nameof(CompanyInput.PostalCode) => Valid with { PostalCode = value },
        _ => throw new ArgumentOutOfRangeException(nameof(property)),
    };

    private static string FieldOf(string property) => char.ToLowerInvariant(property[0]) + property[1..];

    [Theory]
    [MemberData(nameof(Limits))]
    public void Optional_text_may_be_as_long_as_its_column_and_no_longer(string property, int maximum)
    {
        CreateFailures(With(property, new string('x', maximum))).ShouldBeEmpty();
        CreateFailures(With(property, new string('x', maximum + 1))).ShouldContainKey(FieldOf(property));
    }

    [Theory]
    [MemberData(nameof(Limits))]
    public void Optional_text_may_be_left_out_or_blank(string property, int maximum)
    {
        _ = maximum;

        CreateFailures(With(property, null)).ShouldBeEmpty();
        CreateFailures(With(property, string.Empty)).ShouldBeEmpty();
        CreateFailures(With(property, new string(' ', 500))).ShouldBeEmpty("blank is no value, however many spaces it is");
    }

    [Fact]
    public void The_errors_are_reported_against_the_names_of_the_form_controls()
    {
        var failures = CreateFailures(new CompanyInput
        {
            Code = "bad code",
            Name = "",
            LegalName = new string('x', 201),
            RegistrationNumber = new string('x', 51),
            TaxNumber = new string('x', 51),
            Email = "nope",
            Phone = new string('x', 41),
            Website = "nope",
            AddressLine1 = new string('x', 201),
            AddressLine2 = new string('x', 201),
            City = new string('x', 101),
            State = new string('x', 101),
            PostalCode = new string('x', 21),
            CountryCode = "XYZ",
            TimeZone = "Mars/Base",
        });

        failures.Keys.Order(StringComparer.Ordinal).ShouldBe(
        [
            "addressLine1", "addressLine2", "city", "code", "countryCode", "email", "legalName", "name",
            "phone", "postalCode", "registrationNumber", "state", "taxNumber", "timeZone", "website",
        ]);
    }

    [Theory]
    [InlineData("info@abc.example")]
    [InlineData(" info@abc.example ")]
    [InlineData("a.b+c@sub.example.co.uk")]
    public void A_plain_email_address_is_valid(string email)
    {
        CreateFailures(Valid with { Email = email }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("a@")]
    [InlineData("Ada <ada@example.com>")]
    [InlineData("two@example.com, three@example.com")]
    public void Anything_else_is_not_an_email_address(string email)
    {
        CreateFailures(Valid with { Email = email }).ShouldFailWith("email", "Enter an email address such as name@example.com.");
    }

    [Fact]
    public void The_email_is_at_most_254_characters()
    {
        var tooLong = $"{new string('a', 64)}@{new string('b', 63)}.{new string('c', 63)}.{new string('d', 63)}.{new string('e', 63)}.com";

        CreateFailures(Valid with { Email = tooLong }).ShouldFailWith("email", "The email can have at most 254 characters.");
    }

    [Theory]
    [InlineData("https://abc.example")]
    [InlineData("http://abc.example/about?x=1")]
    public void A_website_is_an_http_or_https_address(string website)
    {
        CreateFailures(Valid with { Website = website }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("abc.example")]
    [InlineData("ftp://abc.example")]
    [InlineData("javascript:alert(1)")]
    public void Anything_else_is_not_a_website(string website)
    {
        CreateFailures(Valid with { Website = website }).ShouldFailWith("website", "Enter a website address that starts with http:// or https://.");
    }

    [Fact]
    public void The_website_is_at_most_200_characters()
    {
        var url = "https://abc.example/" + new string('p', 181);
        url.Length.ShouldBe(201);

        CreateFailures(Valid with { Website = url }).ShouldFailWith("website", "The website can have at most 200 characters.");
        CreateFailures(Valid with { Website = url[..200] }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("AE")]
    [InlineData("gb")]
    public void A_country_code_is_two_letters(string code)
    {
        CreateFailures(Valid with { CountryCode = code }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("A")]
    [InlineData("ARE")]
    [InlineData("A1")]
    public void Anything_else_is_not_a_country_code(string code)
    {
        CreateFailures(Valid with { CountryCode = code }).ShouldFailWith("countryCode", "The country code is two letters, such as AE or GB.");
    }

    [Theory]
    [InlineData("UTC")]
    [InlineData("Asia/Dubai")]
    [InlineData("Europe/London")]
    public void A_time_zone_the_system_knows_is_valid(string zone)
    {
        CreateFailures(Valid with { TimeZone = zone }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Mars/Base")]
    [InlineData("../etc/passwd")]
    [InlineData("GST")]
    public void A_time_zone_the_system_does_not_know_is_refused(string zone)
    {
        CreateFailures(Valid with { TimeZone = zone }).ShouldContainKey("timeZone");
    }

    [Fact]
    public void Saving_an_existing_company_has_the_same_rules_and_needs_the_version_it_was_read_at()
    {
        var validator = new UpdateCompanyCommandValidator();

        Failures<UpdateCompanyCommand>(validator, new UpdateCompanyCommand(5, 123, Valid)).ShouldBeEmpty();
        Failures<UpdateCompanyCommand>(validator, new UpdateCompanyCommand(5, null, Valid)).ShouldContainKey("version");
        Failures<UpdateCompanyCommand>(validator, new UpdateCompanyCommand(5, 123, Valid with { Code = "" })).ShouldContainKey("code");
    }

    [Fact]
    public void A_list_may_ask_for_a_state_it_knows_in_any_case()
    {
        var validator = new ListCompaniesQueryValidator();

        foreach (var status in new string?[] { null, "", "all", "ALL", "active", "Inactive", "deleted" })
        {
            Failures<ListCompaniesQuery>(validator, new ListCompaniesQuery(new PageRequest(), status)).ShouldBeEmpty(status);
        }

        Failures<ListCompaniesQuery>(validator, new ListCompaniesQuery(new PageRequest(), "everything")).ShouldContainKey("status");
    }
}
