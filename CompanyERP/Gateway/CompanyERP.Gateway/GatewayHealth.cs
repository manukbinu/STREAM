using CompanyERP.Common.Web.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CompanyERP.Gateway;

public static class GatewayHttpClients
{
    /// <summary>Named client used to probe each service's internal readiness endpoint.</summary>
    public const string DownstreamHealth = "downstream-health";
}

/// <summary>Readiness of one downstream service, read from its internal-port <c>/health/ready</c>.</summary>
internal sealed class DownstreamHealthCheck(IHttpClientFactory httpClientFactory, string serviceName, Uri healthUrl) : IHealthCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        try
        {
            using var client = httpClientFactory.CreateClient(GatewayHttpClients.DownstreamHealth);
            using var response = await client.GetAsync(healthUrl, timeout.Token);

            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy($"{serviceName} answered {(int)response.StatusCode}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy($"{serviceName} is unreachable.", exception);
        }
    }
}

public static class GatewayHealth
{
    /// <summary>Adds one readiness check per entry under <c>Downstream:Services</c>, so the gateway reports whether the platform works.</summary>
    public static IServiceCollection AddGatewayHealth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(GatewayHttpClients.DownstreamHealth);
        var checks = services.AddHealthChecks();

        foreach (var service in configuration.GetSection("Downstream:Services").GetChildren())
        {
            if (!Uri.TryCreate(service["HealthUrl"], UriKind.Absolute, out var healthUrl))
            {
                throw new InvalidOperationException($"Downstream:Services:{service.Key}:HealthUrl must be an absolute URL.");
            }

            checks.AddTypeActivatedCheck<DownstreamHealthCheck>(
                service.Key,
                failureStatus: HealthStatus.Unhealthy,
                tags: [HealthTags.Ready],
                args: [service.Key, healthUrl]);
        }

        return services;
    }
}
