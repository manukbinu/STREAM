using CompanyERP.Identity.Application.Roles;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.SharedKernel.Paging;
using FluentValidation;

namespace CompanyERP.Identity.Tests.Roles;

/// <summary>Every field rule of the roles endpoints.</summary>
public sealed class RoleValidatorTests
{
    private static readonly CreateRoleCommandValidator Create = new();
    private static readonly UpdateRoleCommandValidator Update = new();

    private static Dictionary<string, string[]> Problems<T>(IValidator<T> validator, T instance) =>
        validator.Validate(instance).Errors
            .GroupBy(error => char.ToLowerInvariant(error.PropertyName[0]) + error.PropertyName[1..])
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());

    [Theory]
    [InlineData("viewer")]
    [InlineData("accounts-payable")]
    [InlineData("tier-2")]
    [InlineData("a")]
    [InlineData("-")]
    public void A_code_of_lower_case_letters_digits_and_hyphens_is_good(string code)
    {
        Problems(Create, new CreateRoleCommand(code, "Name", null)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Viewer")]
    [InlineData("view er")]
    [InlineData("view_er")]
    [InlineData("viewer!")]
    [InlineData("viéwer")]
    public void Anything_else_is_not_a_code(string code)
    {
        Problems(Create, new CreateRoleCommand(code, "Name", null))["code"].ShouldBe(["Use 1 to 50 lower-case letters, digits or hyphens."]);
    }

    [Fact]
    public void A_code_is_missing_or_at_most_fifty_characters()
    {
        Problems(Create, new CreateRoleCommand(null!, "Name", null)).Keys.ShouldBe(["code"]);
        Problems(Create, new CreateRoleCommand(new string('a', 51), "Name", null)).Keys.ShouldBe(["code"]);
        Problems(Create, new CreateRoleCommand(new string('a', 50), "Name", null)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void A_name_must_be_there(string? name)
    {
        Problems(Create, new CreateRoleCommand("viewer", name!, null))["name"].ShouldBe(["Enter a name."]);
        Problems(Update, new UpdateRoleCommand(1, name!, null, 1))["name"].ShouldBe(["Enter a name."]);
    }

    [Fact]
    public void A_name_has_at_most_a_hundred_characters_and_a_description_five_hundred()
    {
        Problems(Create, new CreateRoleCommand("viewer", new string('n', 101), null))["name"].ShouldBe(["Use at most 100 characters."]);
        Problems(Create, new CreateRoleCommand("viewer", new string('n', 100), null)).ShouldBeEmpty();

        Problems(Create, new CreateRoleCommand("viewer", "Name", new string('d', 501)))["description"].ShouldBe(["Use at most 500 characters."]);
        Problems(Create, new CreateRoleCommand("viewer", "Name", new string('d', 500))).ShouldBeEmpty();
        Problems(Update, new UpdateRoleCommand(1, "Name", new string('d', 501), 1))["description"].ShouldBe(["Use at most 500 characters."]);
    }

    [Fact]
    public void An_edit_needs_the_version_it_was_read_at()
    {
        Problems(Update, new UpdateRoleCommand(1, "Name", null, null))["version"].ShouldBe(["Send the version the record was read at."]);
        Problems(Update, new UpdateRoleCommand(1, "Name", null, 9)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("bogus", false)]
    [InlineData("deleted", true)]
    [InlineData(null, true)]
    public void The_status_of_the_list_is_checked(string? status, bool valid)
    {
        new ListRolesQueryValidator().Validate(new ListRolesQuery(new PageRequest(), status)).IsValid.ShouldBe(valid);
    }

    [Theory]
    [InlineData("viewer", true)]
    [InlineData("Viewer", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_code_rule_is_one_function(string? code, bool expected)
    {
        RoleFieldRules.IsCode(code).ShouldBe(expected);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  Reads things  ", "Reads things")]
    public void A_blank_description_is_no_description(string? given, string? stored)
    {
        RoleFieldRules.Clean(given).ShouldBe(stored);
    }
}
