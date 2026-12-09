using System.Text.Json;
using System.Text.Json.Serialization;
using CompanyERP.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CompanyERP.Common.Web.Health;

public static class HealthTags
{
    /// <summary>The process is up. Cheap; never touches a dependency.</summary>
    public const string Live = "live";

    /// <summary>The service can do useful work: its dependencies (database, downstream services) respond.</summary>
    public const string Ready = "ready";
}

public sealed record HealthCheckPayload(string Name, string Status, double DurationMs, string? Description);

public sealed record HealthPayload(string Status, double TotalDurationMs, IReadOnlyList<HealthCheckPayload>? Checks);

public static class HealthSetup
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Registers the <c>self</c> check. Services add their own (database, outbox backlog, ...) tagged <see cref="HealthTags.Ready"/>.</summary>
    public static IHealthChecksBuilder AddErpHealthChecks(this IServiceCollection services) =>
        services.AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy(), tags: [HealthTags.Live, HealthTags.Ready]);

    /// <summary>
    /// Maps <c>/health/live</c> and <c>/health/ready</c>. Responses never include exception details. On a service these
    /// are reachable only on the internal port; the gateway passes <paramref name="includeDetails"/> to decide who sees the
    /// per-check breakdown.
    /// </summary>
    public static IEndpointRouteBuilder MapErpHealthChecks(this IEndpointRouteBuilder endpoints, Func<HttpContext, bool>? includeDetails = null)
    {
        includeDetails ??= static _ => true;

        endpoints.MapHealthChecks($"{InternalPaths.HealthPrefix}/live", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(HealthTags.Live),
            ResponseWriter = (context, report) => Write(context, report, includeDetails(context)),
        });

        endpoints.MapHealthChecks($"{InternalPaths.HealthPrefix}/ready", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(HealthTags.Ready),
            ResponseWriter = (context, report) => Write(context, report, includeDetails(context)),
        });

        return endpoints;
    }

    private static Task Write(HttpContext context, HealthReport report, bool includeDetails)
    {
        var checks = includeDetails
            ? report.Entries
                .Select(entry => new HealthCheckPayload(entry.Key, entry.Value.Status.ToString(), entry.Value.Duration.TotalMilliseconds, entry.Value.Description))
                .ToArray()
            : null;

        return context.Response.WriteAsJsonAsync(
            new HealthPayload(report.Status.ToString(), report.TotalDuration.TotalMilliseconds, checks),
            JsonOptions);
    }
}
