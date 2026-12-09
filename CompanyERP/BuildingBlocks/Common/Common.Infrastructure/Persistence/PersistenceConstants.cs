namespace CompanyERP.Common.Infrastructure.Persistence;

/// <summary>Names of the named global query filters. Lifting one by name is explicit; lifting all of them is banned by an analyzer.</summary>
public static class ErpFilters
{
    /// <summary>Hides soft-deleted rows.</summary>
    public const string SoftDelete = "SoftDelete";

    /// <summary>Limits company-scoped rows to the active company.</summary>
    public const string Company = "Company";

    /// <summary>Limits branch-scoped rows to the selected branch, or with none selected to the branches the user may use.</summary>
    public const string Branch = "Branch";
}

public static class DatabaseSchemas
{
    public const string Identity = "identity";
    public const string Administration = "administration";
    public const string Activity = "activity";
}

/// <summary>The PostgreSQL roles created by <c>scripts/db/bootstrap.sql</c>.</summary>
public static class DatabaseRoles
{
    public const string MainOwner = "erp_main_owner";
    public const string IdentityApp = "erp_identity_app";
    public const string AdministrationApp = "erp_administration_app";
    public const string ActivityOwner = "erp_activity_owner";
    public const string ActivityApp = "erp_activity_app";
}

public static class PersistenceConstants
{
    /// <summary>EF Core's own bookkeeping table, one per schema. It is the only table without the eight audit columns.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    /// <summary>The per-schema sequence every id comes from.</summary>
    public const string IdSequence = "id_hilo";

    /// <summary>Ids are fetched from the database this many at a time.</summary>
    public const int IdBlockSize = 10;
}

/// <summary>Which service the persistence layer is running in; stamped on every activity event.</summary>
public sealed record PersistenceSettings(string ServiceName);
