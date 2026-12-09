namespace CompanyERP.SharedKernel.Results;

/// <summary>
/// A described failure. <see cref="Code"/> is a stable machine-readable identifier (snake_case, for example
/// <c>company.not_found</c>) that the Angular app can switch on; <see cref="Message"/> is safe to show to a user.
/// </summary>
/// <param name="Code">Stable machine-readable code.</param>
/// <param name="Message">Human-readable message, safe to expose.</param>
/// <param name="Type">Failure category; decides the HTTP status.</param>
/// <param name="FieldErrors">Per-field messages keyed by camelCase field path (validation failures only).</param>
public sealed record Error(
    string Code,
    string Message,
    ErrorType Type = ErrorType.Failure,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null)
{
    /// <summary>The absence of an error. Carried by every successful <see cref="Result"/>.</summary>
    public static readonly Error None = new(string.Empty, string.Empty);

    public static Error Failure(string code, string message) => new(code, message);

    public static Error Validation(string code, string message, IReadOnlyDictionary<string, string[]>? fieldErrors = null) =>
        new(code, message, ErrorType.Validation, fieldErrors);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);

    public static Error BusinessRule(string code, string message) => new(code, message, ErrorType.BusinessRule);
}
