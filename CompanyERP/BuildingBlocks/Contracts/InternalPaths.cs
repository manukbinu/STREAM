namespace CompanyERP.Contracts;

/// <summary>
/// Paths that exist only on a service's internal (loopback) port. The gateway has no route to them and a service
/// refuses them on its public port, so they are unreachable from the internet by construction.
/// </summary>
public static class InternalPaths
{
    /// <summary>Service-to-service endpoints. Also require an internal API key.</summary>
    public const string InternalPrefix = "/internal";

    /// <summary>Liveness and readiness probes.</summary>
    public const string HealthPrefix = "/health";
}
