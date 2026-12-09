namespace CompanyERP.Contracts;

/// <summary>Tags that decide which probe a health check belongs to.</summary>
public static class HealthTags
{
    /// <summary>The process is up. Cheap; never touches a dependency.</summary>
    public const string Live = "live";

    /// <summary>The service can do useful work: its dependencies (database, outbox, downstream services) respond.</summary>
    public const string Ready = "ready";
}
