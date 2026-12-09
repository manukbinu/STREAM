using CompanyERP.SharedKernel.Results;

namespace CompanyERP.BuildingBlocks.Tests.SharedKernel;

public sealed class ResultTests
{
    [Fact]
    public void Success_has_no_error()
    {
        var result = Result.Success();

        result.IsSuccess.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
        result.Error.ShouldBe(Error.None);
    }

    [Fact]
    public void Failure_carries_its_error()
    {
        var error = Error.NotFound("company.not_found", "No such company.");

        var result = Result.Failure(error);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(error);
        result.Error.Type.ShouldBe(ErrorType.NotFound);
    }

    [Fact]
    public void Value_of_a_successful_result_is_readable()
    {
        Result<int> result = Result.Success(42);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(42);
    }

    [Fact]
    public void Value_of_a_failed_result_throws_instead_of_returning_a_default()
    {
        var result = Result.Failure<int>(Error.Failure("x", "boom"));

        Should.Throw<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void A_value_converts_implicitly_to_a_successful_result()
    {
        Result<string> result = "hello";

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe("hello");
    }

    [Fact]
    public void An_error_converts_implicitly_to_a_failed_result()
    {
        Result<string> result = Error.Conflict("company.duplicate", "Already exists.");

        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.Conflict);
    }

    [Fact]
    public void A_failed_result_without_an_error_is_rejected()
    {
        Should.Throw<ArgumentException>(() => Result.Failure(Error.None));
    }

    [Theory]
    [InlineData("Name", "name")]
    [InlineData("Address.PostalCode", "address.postalCode")]
    [InlineData("Items[0].Name", "items[0].name")]
    [InlineData("$.count", "count")]
    [InlineData("alreadyCamel", "alreadyCamel")]
    [InlineData("$", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Field_keys_match_angular_form_control_names(string? input, string expected)
    {
        FieldKeys.Normalize(input).ShouldBe(expected);
    }
}
