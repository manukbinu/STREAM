using System.Diagnostics.CodeAnalysis;
using CompanyERP.Common.Infrastructure.Persistence;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>
/// Runs the dispatcher on a timer for the life of the process, purges delivered messages about once an hour, and, in a loop of its own so that nothing it does can hold
/// up a delivery, tells the Audit service how the outbox stands (<see cref="OutboxStatusReporter{TContext}"/>).
/// </summary>
public sealed partial class OutboxDispatcherService<TContext>(
    OutboxDispatcher<TContext> dispatcher,
    OutboxStatusReporter<TContext> reporter,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcherService<TContext>> logger)
    : BackgroundService
    where TContext : ErpDbContext
{
    private static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        try
        {
            await Task.WhenAll(DeliverAsync(stoppingToken), ReportAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A background loop must survive any single failed round.")]
    private async Task DeliverAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollInterval, timeProvider);
        var lastPurge = DateTimeOffset.MinValue;

        do
        {
            try
            {
                var summary = await dispatcher.DispatchOnceAsync(stoppingToken);
                reporter.Observe(summary);

                if (timeProvider.GetUtcNow() - lastPurge >= PurgeInterval)
                {
                    await dispatcher.PurgeDeliveredAsync(stoppingToken);
                    lastPurge = timeProvider.GetUtcNow();
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogRoundFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A background loop must survive any single failed look.")]
    private async Task ReportAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.StatusCheckInterval, timeProvider);

        do
        {
            try
            {
                await reporter.ReportIfDueAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogReportFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The outbox dispatcher is disabled (Outbox:Enabled is false); events will stay queued.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "An outbox dispatch round failed; it will be retried on the next tick.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Looking at the outbox status failed; it will be looked at again. Delivery is not affected.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);
}
