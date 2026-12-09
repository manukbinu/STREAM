using CompanyERP.Common.Web.Health;
using CompanyERP.Contracts;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CompanyERP.Gateway;

public sealed record ServiceStatus(string Name, string Status, double DurationMs);

public sealed record SystemStatus(string Status, IReadOnlyList<ServiceStatus> Services);

public static class GatewayEndpoints
{
    /// <summary>
    /// The gateway's own endpoints: health probes and <c>GET /api/v1/system/status</c>, which reports each service's
    /// readiness (the Angular foundation page reads it). Detailed output and the status endpoint are not available in Production.
    /// </summary>
    public static WebApplication MapGatewayEndpoints(this WebApplication app)
    {
        var showDetails = app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing");
        app.MapErpHealthChecks(_ => showDetails);

        app.MapGet("/api/v1/system/status", async (HealthCheckService health, IHostEnvironment environment, CancellationToken cancellationToken) =>
        {
            if (environment.IsProduction())
            {
                return Results.NotFound();
            }

            var report = await health.CheckHealthAsync(registration => registration.Tags.Contains(HealthTags.Ready), cancellationToken);

            var services = report.Entries
                .Select(entry => new ServiceStatus(
                    entry.Key == "self" ? ServiceNames.Gateway : entry.Key,
                    entry.Value.Status.ToString(),
                    entry.Value.Duration.TotalMilliseconds))
                .ToArray();

            return Results.Ok(new SystemStatus(report.Status.ToString(), services));
        }).WithName("GetSystemStatus");

        return app;
    }
}
