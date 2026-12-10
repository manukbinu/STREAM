using System.Collections.Concurrent;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>What one dispatch round did.</summary>
public sealed class DispatchSummary
{
    public int Delivered { get; internal set; }

    /// <summary>Rejected but still being retried.</summary>
    public int Rejected { get; internal set; }

    /// <summary>Rejected for the last time and now parked.</summary>
    public int Parked { get; internal set; }

    /// <summary>Destinations that could not be reached this round.</summary>
    public int Unavailable { get; internal set; }

    /// <summary>Destinations skipped because they are still backing off after an outage.</summary>
    public int Paused { get; internal set; }
}

/// <summary>
/// Delivers pending outbox messages, at least once. The rules that keep events from being lost or wrongly given up on:
/// <list type="bullet">
/// <item>A destination that is <b>down</b> pauses (with growing backoff) and its messages are released without counting an attempt,
/// so a three-hour outage never dead-letters valid events.</item>
/// <item>Only a destination that <b>rejects</b> a message counts against it; after N rejections it is parked, never dropped.</item>
/// <item>A batch is claimed with a lease (optimistically, through the concurrency token), so several instances can run
/// side by side and a crash mid-delivery only delays the messages.</item>
/// </list>
/// </summary>
public sealed partial class OutboxDispatcher<TContext>(
    IServiceScopeFactory scopes,
    IOutboxTransport transport,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcher<TContext>> logger)
    : IOutboxMaintenance
    where TContext : ErpDbContext
{
    private readonly ConcurrentDictionary<string, OutageState> _outages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One round over every configured destination. The hosted service calls this on a timer; tests call it directly.</summary>
    public async Task<DispatchSummary> DispatchOnceAsync(CancellationToken cancellationToken = default)
    {
        var summary = new DispatchSummary();

        foreach (var destination in options.Value.Destinations.Keys)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_outages.TryGetValue(destination, out var outage) && outage.PausedUntil > timeProvider.GetUtcNow())
            {
                summary.Paused++;
                continue;
            }

            await DispatchDestinationAsync(destination, summary, cancellationToken);
        }

        return summary;
    }

    /// <summary>Physically deletes delivered messages older than the retention period. Parked and pending ones are never touched.</summary>
    public async Task<int> PurgeDeliveredAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = OpenSystemContext(scope);

        var cutoff = timeProvider.GetUtcNow().AddDays(-options.Value.RetentionDays);
        return await context.Set<OutboxMessage>()
            .Where(message => message.Status == OutboxStatus.Delivered && message.ProcessedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Puts every parked message back in the queue (for example after the receiver's bug was fixed), with its attempts forgotten, and says how many. Reached from outside
    /// through <c>POST /internal/v1/outbox/requeue</c> (<see cref="IOutboxMaintenance"/>).
    /// </summary>
    public async Task<int> RequeueParkedAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = OpenSystemContext(scope);

        var parked = await context.Set<OutboxMessage>().Where(message => message.Status == OutboxStatus.Parked).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        foreach (var message in parked)
        {
            message.Requeue(now);
        }

        await context.SaveChangesAsync(cancellationToken);
        if (parked.Count > 0)
        {
            LogRequeued(logger, parked.Count);
        }

        return parked.Count;
    }

    private async Task DispatchDestinationAsync(string destination, DispatchSummary summary, CancellationToken cancellationToken)
    {
        var settings = options.Value;

        await using var scope = scopes.CreateAsyncScope();
        var context = OpenSystemContext(scope);

        var now = timeProvider.GetUtcNow();
        var batch = await context.Set<OutboxMessage>()
            .Where(message => message.Destination == destination && message.Status == OutboxStatus.Pending && message.NextAttemptAt <= now)
            .OrderBy(message => message.Id)
            .Take(settings.BatchSize)
            .ToListAsync(cancellationToken);

        if (batch.Count == 0)
        {
            return;
        }

        foreach (var message in batch)
        {
            message.Claim(now + settings.Lease);
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return; // another dispatcher claimed (some of) them first; it will deliver them
        }

        var outcome = await transport.SendAsync(destination, batch, cancellationToken);

        if (outcome.IsUnavailable)
        {
            await PauseAsync(context, destination, batch, outcome.Reason, now, cancellationToken);
            summary.Unavailable++;
            return;
        }

        _outages.TryRemove(destination, out _);

        foreach (var message in batch)
        {
            if (!outcome.Messages.TryGetValue(message.EventId, out var verdict))
            {
                message.Release(now + settings.RejectionBackoff); // no verdict: try again later, uncounted
            }
            else if (verdict.Disposition == MessageDisposition.Delivered)
            {
                message.MarkDelivered(now);
                summary.Delivered++;
            }
            else if (message.RegisterRejection(
                         verdict.Reason ?? "Rejected.",
                         settings.MaxRejections,
                         now + (settings.RejectionBackoff * (message.Attempts + 1))))
            {
                summary.Parked++;
                LogParked(logger, message.EventId, destination, message.Attempts, verdict.Reason);
            }
            else
            {
                summary.Rejected++;
                LogRejected(logger, message.EventId, destination, message.Attempts, settings.MaxRejections, verdict.Reason);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task PauseAsync(
        TContext context,
        string destination,
        IReadOnlyList<OutboxMessage> batch,
        string? reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var failures = (_outages.TryGetValue(destination, out var previous) ? previous.Failures : 0) + 1;
        var delay = TimeSpan.FromSeconds(Math.Min(options.Value.MaxOutageBackoff.TotalSeconds, Math.Pow(2, failures)));
        var until = now + delay;

        foreach (var message in batch)
        {
            message.Release(until);
        }

        await context.SaveChangesAsync(cancellationToken);
        _outages[destination] = new OutageState(failures, until);

        LogUnavailable(logger, destination, reason, delay.TotalSeconds, failures);
    }

    private static TContext OpenSystemContext(AsyncServiceScope scope)
    {
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.OutboxDispatcher);
        return scope.ServiceProvider.GetRequiredService<TContext>();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} parked outbox message(s) were put back in the queue.")]
    private static partial void LogRequeued(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {EventId} for {Destination} was rejected {Attempts} times and is parked: {Reason}")]
    private static partial void LogParked(ILogger logger, Guid eventId, string destination, int attempts, string? reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {EventId} for {Destination} was rejected ({Attempts} of {Max}): {Reason}")]
    private static partial void LogRejected(ILogger logger, Guid eventId, string destination, int attempts, int max, string? reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox destination {Destination} is unavailable ({Reason}). Events are kept; retrying in {DelaySeconds:N0} s (failure {Failures}).")]
    private static partial void LogUnavailable(ILogger logger, string destination, string? reason, double delaySeconds, int failures);

    private readonly record struct OutageState(int Failures, DateTimeOffset PausedUntil);
}
