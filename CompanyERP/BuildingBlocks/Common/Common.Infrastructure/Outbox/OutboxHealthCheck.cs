using System.Globalization;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>
/// Reports the outbox backlog: how many events are waiting, how old the oldest is, and how many are parked. A growing lag or a
/// parked event is "degraded", not "unhealthy": the service still works, but somebody should look. The report never includes
/// event contents.
/// </summary>
public sealed class OutboxHealthCheck<TContext>(
    IServiceScopeFactory scopes,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider)
    : IHealthCheck
    where TContext : ErpDbContext
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.HealthCheck);
        var database = scope.ServiceProvider.GetRequiredService<TContext>();

        var messages = database.Set<OutboxMessage>().AsNoTracking();
        var pending = await messages.CountAsync(message => message.Status == OutboxStatus.Pending, cancellationToken);
        var parked = await messages.CountAsync(message => message.Status == OutboxStatus.Parked, cancellationToken);
        var oldest = await messages
            .Where(message => message.Status == OutboxStatus.Pending)
            .MinAsync(message => (DateTimeOffset?)message.OccurredAt, cancellationToken);

        var lag = oldest is null ? TimeSpan.Zero : timeProvider.GetUtcNow() - oldest.Value;

        var data = new Dictionary<string, object>
        {
            ["pending"] = pending,
            ["parked"] = parked,
            ["oldestPendingSeconds"] = (int)lag.TotalSeconds,
        };

        if (parked > 0)
        {
            return HealthCheckResult.Degraded($"{parked.ToString(CultureInfo.InvariantCulture)} outbox event(s) are parked and need attention.", data: data);
        }

        if (lag > options.Value.LagWarningThreshold)
        {
            return HealthCheckResult.Degraded($"The oldest undelivered event is {(int)lag.TotalMinutes} minute(s) old.", data: data);
        }

        return HealthCheckResult.Healthy($"{pending.ToString(CultureInfo.InvariantCulture)} event(s) waiting.", data);
    }
}
