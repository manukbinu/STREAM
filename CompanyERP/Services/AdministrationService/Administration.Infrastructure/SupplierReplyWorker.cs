using CompanyERP.Administration.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Administration.Infrastructure;

/// <summary>Whether and how often this installation reads what suppliers answer, under <c>SupplierReplies</c> in configuration (docs/configuration.md). Which mailbox it is stands in the organization's Mail Configuration, not here.</summary>
public sealed class SupplierReplyOptions
{
    public const string SectionName = "SupplierReplies";

    /// <summary>
    /// Two installations that are set up with the same mailbox would each read what is the other's: switch it off in all but one, such as on a developer's computer that works with a copy of the real settings.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How long the worker waits between two rounds, and before the first.</summary>
    public int PollSeconds { get; set; } = 120;
}

internal sealed class SupplierReplySettings(IOptions<SupplierReplyOptions> options) : ISupplierReplySettings
{
    public bool IsEnabled => options.Value.Enabled;
}

/// <summary>
/// Has the organization's mailbox read every few minutes (docs/adr/0066). What a round does, and that there is only one at a time, is the reader's business (<see cref="ISupplierReplyReader"/>). The reader is
/// asked for when the worker runs, not when it is made: the migrator loads this layer without the one the reader is in, and never runs a worker.
/// </summary>
internal sealed partial class SupplierReplyWorker(IServiceProvider services, IOptions<SupplierReplyOptions> options, TimeProvider time, ILogger<SupplierReplyWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        var reader = services.GetRequiredService<ISupplierReplyReader>();

        // The first round waits too: the services start together, and the one that signs in to the mailbox may still be on its way.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(options.Value.PollSeconds, 10, 86_400)), time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await reader.ReadAsync(stoppingToken);
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    LogFailed(logger, exception.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The service is stopping.
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The reading of suppliers' replies met a failure ({ExceptionType}).")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
