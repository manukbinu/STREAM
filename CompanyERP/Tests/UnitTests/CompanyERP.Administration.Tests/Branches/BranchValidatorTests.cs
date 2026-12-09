using CompanyERP.Administration.Application.Branches;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using CompanyERP.Administration.Tests.Support;
using FluentValidation;

namespace CompanyERP.Administration.Tests.Branches;

public sealed class BranchValidatorTests
{
    private static BranchInput Valid => new() { Code = "DXB", Name = "Dubai Branch" };

    private static Dictionary<string, string[]> Failures<T>(IValidator<T> validator, T command) =>
        validator.Validate(command).Errors
            .GroupBy(failure => FieldKeys.Normalize(failure.PropertyName))
            .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).ToArray());

    private static Dictionary<string, string[]> CreateFailures(BranchInput input) =>
        Failures<CreateBranchCommand>(new CreateBranchCommandValidator(), new CreateBranchCommand(input));

    [Fact]
    public void A_branch_with_only_a_code_and_a_name_is_valid()
    {
        CreateFailures(Valid).ShouldBeEmpty();
    }

    [Fact]
    public void A_branch_with_everything_filled_in_is_valid()
    {
        var input = new BranchInput
        {
            Code = "DXB-1_x",
            Name = "Dubai Branch",
            Email = "dxb@abc.example",
            Phone = "+971 4 000 0000",
            AddressLine1 = "Street 1",
            AddressLine2 = "Floor 2",
            City = "Dubai",
            State = "Dubai",
            PostalCode = "00000",
            CountryCode = "AE",
            IsActive = false,
        };

        CreateFailures(input).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void The_code_is_required(string? code)
    {
        CreateFailures(Valid with { Code = code }).ShouldFailWith("code", "Enter the branch code.");
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("a.b")]
    public void The_code_uses_letters_digits_hyphens_and_underscores_only(string code)
    {
        CreateFailures(Valid with { Code = code }).ShouldFailWith("code", "The code can use letters, digits, hyphens and underscores only.");
    }

    [Fact]
    public void The_code_is_at_most_thirty_characters()
    {
        CreateFailures(Valid with { Code = new string('A', 30) }).ShouldBeEmpty();
        CreateFailures(Valid with { Code = new string('A', 31) }).ShouldFailWith("code", "The code can have at most 30 characters.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void The_name_is_required(string? name)
    {
        CreateFailures(Valid with { Name = name }).ShouldFailWith("name", "Enter the branch name.");
    }

    [Fact]
    public void The_name_is_at_most_two_hundred_characters()
    {
        CreateFailures(Valid with { Name = new string('N', 200) }).ShouldBeEmpty();
        CreateFailures(Valid with { Name = new string('N', 201) }).ShouldContainKey("name");
    }

    public static TheoryData<string, int> Limits => new()
    {
        { nameof(BranchInput.Phone), OrgText.MaxPhone },
        { nameof(BranchInput.AddressLine1), OrgText.MaxAddressLine },
        { nameof(BranchInput.AddressLine2), OrgText.MaxAddressLine },
        { nameof(BranchInput.City), OrgText.MaxCity },
        { nameof(BranchInput.State), OrgText.MaxState },
        { nameof(BranchInput.PostalCode), OrgText.MaxPostalCode },
    };

    private static BranchInput With(string property, string? value) => property switch
    {
        nameof(BranchInput.Phone) => Valid with { Phone = value },
        nameof(BranchInput.AddressLine1) => Valid with { AddressLine1 = value },
        nameof(BranchInput.AddressLine2) => Valid with { AddressLine2 = value },
        nameof(BranchInput.City) => Valid with { City = value },
        nameof(BranchInput.State) => Valid with { State = value },
        nameof(BranchInput.PostalCode) => Valid with { PostalCode = value },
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
        CreateFailures(With(property, "   ")).ShouldBeEmpty();
    }

    [Fact]
    public void The_email_is_an_address_of_at_most_254_characters_when_there_is_one()
    {
        CreateFailures(Valid with { Email = "dxb@abc.example" }).ShouldBeEmpty();
        CreateFailures(Valid with { Email = "" }).ShouldBeEmpty();
        CreateFailures(Valid with { Email = "nope" }).ShouldFailWith("email", "Enter an email address such as name@example.com.");
        CreateFailures(Valid with { Email = $"{new string('a', 64)}@{new string('b', 63)}.{new string('c', 63)}.{new string('d', 63)}.{new string('e', 63)}.com" })
            .ShouldFailWith("email", "The email can have at most 254 characters.");
    }

    [Fact]
    public void A_country_code_is_two_letters_when_there_is_one()
    {
        CreateFailures(Valid with { CountryCode = "ae" }).ShouldBeEmpty();
        CreateFailures(Valid with { CountryCode = "ARE" }).ShouldFailWith("countryCode", "The country code is two letters, such as AE or GB.");
    }

    [Fact]
    public void The_errors_are_reported_against_the_names_of_the_form_controls()
    {
        var failures = CreateFailures(new BranchInput
        {
            Code = "bad code",
            Name = "",
            Email = "nope",
            Phone = new string('x', 41),
            AddressLine1 = new string('x', 201),
            AddressLine2 = new string('x', 201),
            City = new string('x', 101),
            State = new string('x', 101),
            PostalCode = new string('x', 21),
            CountryCode = "XYZ",
        });

        failures.Keys.Order(StringComparer.Ordinal).ShouldBe(
            ["addressLine1", "addressLine2", "city", "code", "countryCode", "email", "name", "phone", "postalCode", "state"]);
    }

    [Fact]
    public void A_branch_has_no_company_field_to_validate_or_to_be_bound_from_a_request()
    {
        typeof(BranchInput).GetProperty("CompanyId").ShouldBeNull();
        typeof(UpdateBranchInput).GetProperty("CompanyId").ShouldBeNull();
        typeof(CreateBranchCommand).GetProperty("CompanyId").ShouldBeNull();
    }

    [Fact]
    public void Saving_an_existing_branch_has_the_same_rules_and_needs_the_version_it_was_read_at()
    {
        var validator = new UpdateBranchCommandValidator();

        Failures<UpdateBranchCommand>(validator, new UpdateBranchCommand(5, 123, Valid)).ShouldBeEmpty();
        Failures<UpdateBranchCommand>(validator, new UpdateBranchCommand(5, null, Valid)).ShouldContainKey("version");
        Failures<UpdateBranchCommand>(validator, new UpdateBranchCommand(5, 123, Valid with { Name = "" })).ShouldContainKey("name");
    }

    [Fact]
    public void A_list_may_ask_for_a_state_it_knows_in_any_case()
    {
        var validator = new ListBranchesQueryValidator();

        foreach (var status in new string?[] { null, "", "all", "Active", "INACTIVE", "deleted" })
        {
            Failures<ListBranchesQuery>(validator, new ListBranchesQuery(new PageRequest(), status)).ShouldBeEmpty(status);
        }

        Failures<ListBranchesQuery>(validator, new ListBranchesQuery(new PageRequest(), "gone")).ShouldContainKey("status");
    }
}
