using System.Data.Common;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Common;

internal static class CommonErrors
{
    public static readonly Error NotSignedIn = Error.Unauthorized("auth.not_signed_in", "You are not signed in.");

    /// <summary>Somebody changed the record since it was read: the same answer the platform gives when the database notices it at save time.</summary>
    public static readonly Error StaleRecord = Error.Conflict("conflict.stale_record", "The record was changed by someone else. Reload it and try again.");

    /// <summary>A conflict that belongs to one field of the form, so the form can mark it: a 409 that carries the field errors of a validation failure.</summary>
    public static Error ConflictOnField(string code, string field, string message) =>
        new(code, message, ErrorType.Conflict, new Dictionary<string, string[]> { [field] = [message] });
}

internal static class Attempts
{
    /// <summary>
    /// Runs a change that states the end it wants (switch off, delete, bring back) and starts over from what is now in the database if somebody changed the row
    /// between the read and the save. Such a change has no version to be stale: it is not a person's edit of what they were looking at, so it is done again, not refused.
    /// Each attempt is one save, which is atomic by itself (the row and the events that go with it).
    /// </summary>
    public static async Task<Result<T>> OfAsync<T>(IAdministrationDb db, Func<Task<Result<T>>> attempt)
    {
        Result<T>? outcome = null;
        await Preferences.ConflictRetry.RunAsync(async () => outcome = await attempt(), db.ChangeTracker.Clear);
        return outcome!;
    }
}

internal static class DbFailures
{
    /// <summary>
    /// Whether a save was refused by a unique index (PostgreSQL's SQLSTATE 23505). The handlers look before they write, but two requests can both look
    /// first; the index is what really decides, and the loser is told the same thing the first look would have told them.
    /// </summary>
    public static bool IsUniqueViolation(DbUpdateException exception) => exception.InnerException is DbException { SqlState: "23505" };

    /// <summary>Whether it was this index that refused the save (the database names it in its message).</summary>
    public static bool IsIndex(DbUpdateException exception, string indexName) =>
        exception.InnerException?.Message.Contains(indexName, StringComparison.Ordinal) == true;
}
