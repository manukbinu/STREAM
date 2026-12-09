using System.Data.Common;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Shared;

internal static class DbFailures
{
    /// <summary>
    /// Whether a save was refused by a unique index (PostgreSQL's SQLSTATE 23505). The handlers look before they write, but two requests can both look first; the index is
    /// what really decides, and the loser is told the same thing the first look would have told them.
    /// </summary>
    public static bool IsUniqueViolation(DbUpdateException exception) => exception.InnerException is DbException { SqlState: "23505" };

    /// <summary>Whether it was this index that refused the save (the database names it in its message).</summary>
    public static bool IsIndex(DbUpdateException exception, string indexName) =>
        exception.InnerException?.Message.Contains(indexName, StringComparison.Ordinal) == true;
}

internal static class FieldErrors
{
    /// <summary>One message on one field, as the screens put it beside the input.</summary>
    public static IReadOnlyDictionary<string, string[]> On(string field, string message) => new Dictionary<string, string[]> { [field] = [message] };

    /// <summary>A refusal that belongs to one field of the form (a name already taken): the status says what kind of refusal it is, the field says where to show it.</summary>
    public static Error Conflict(string code, string message, string field) => new(code, message, ErrorType.Conflict, On(field, message));

    public static Error Invalid(string field, string message) => Error.Validation("validation_failed", "One or more validation errors occurred.", On(field, message));
}
