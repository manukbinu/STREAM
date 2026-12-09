using System.Diagnostics.CodeAnalysis;
using CompanyERP.Common.Infrastructure.Persistence;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>Runs the dispatcher on a timer for the life of the process, and purges delivered messages about once an hour.</summary>
public sealed partial class OutboxDispatcherService<TContext>(
    OutboxDispatcher<TContext> dispatcher,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcherService<TContext>> logger)
    : BackgroundService
    where TContext : ErpDbContext
{
    private static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A background loop must survive any single failed round.")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        using var timer = new PeriodicTimer(options.Value.PollInterval, timeProvider);
        var lastPurge = DateTimeOffset.MinValue;

        try
        {
            do
            {
                try
                {
                    await dispatcher.DispatchOnceAsync(stoppingToken);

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
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The outbox dispatcher is disabled (Outbox:Enabled is false); events will stay queued.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "An outbox dispatch round failed; it will be retried on the next tick.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
