using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Http;

namespace CompanyERP.Common.Web.Errors;

/// <summary>The single place where an <see cref="ErrorType"/> becomes an HTTP status code.</summary>
public static class ErrorHttpMapping
{
    public static int ToStatusCode(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError,
    };

    public static string ToTitle(ErrorType type) => type switch
    {
        ErrorType.Validation => "One or more validation errors occurred.",
        ErrorType.Unauthorized => "Authentication is required.",
        ErrorType.Forbidden => "You do not have permission to do this.",
        ErrorType.NotFound => "The requested resource was not found.",
        ErrorType.Conflict => "The request conflicts with the current state.",
        ErrorType.BusinessRule => "The operation is not allowed.",
        _ => "An unexpected error occurred.",
    };
}
