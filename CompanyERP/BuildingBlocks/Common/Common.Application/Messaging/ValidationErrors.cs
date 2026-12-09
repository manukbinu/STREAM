using CompanyERP.SharedKernel.Results;
using FluentValidation.Results;

namespace CompanyERP.Common.Application.Messaging;

public static class ValidationErrors
{
    public const string Code = "validation_failed";

    /// <summary>Groups FluentValidation failures by normalised field path (see <see cref="FieldKeys"/>).</summary>
    public static Error From(IEnumerable<ValidationFailure> failures)
    {
        var fieldErrors = failures
            .GroupBy(failure => FieldKeys.Normalize(failure.PropertyName))
            .ToDictionary(
                group => group.Key,
                group => group.Select(failure => failure.ErrorMessage).Distinct().ToArray());

        return Error.Validation(Code, "One or more validation errors occurred.", fieldErrors);
    }
}
