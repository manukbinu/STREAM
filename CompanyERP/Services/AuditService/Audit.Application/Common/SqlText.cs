namespace CompanyERP.Audit.Application.Common;

/// <summary>
/// Text functions that run in the database, for the queries of this service. A search compares without regard to case by lower-casing the column, and it has
/// to be the database's own <c>lower()</c>: the provider does not translate the culture-free <c>ToLowerInvariant()</c>, and <c>ToLower()</c> would bring the culture of
/// the machine into a query that never runs on it. The model maps the method to the function (see the DbContext).
/// </summary>
public static class SqlText
{
    /// <summary>SQL <c>lower(value)</c>. It has no body: it is only ever translated, inside a query, and never run in memory.</summary>
    public static string Lower(string value) => throw new NotSupportedException($"{nameof(SqlText)}.{nameof(Lower)} runs in the database, inside a query.");
}
