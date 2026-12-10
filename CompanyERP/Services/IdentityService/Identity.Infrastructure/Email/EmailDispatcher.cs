using System.Threading.Channels;
using CompanyERP.Identity.Application.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>
/// Sends queued email in the background. The queue is in memory and bounded, on purpose: what it carries is a short-lived link that must not be stored
/// anywhere, and a person whose email is lost to a restart simply asks again.
/// </summary>
internal sealed partial class EmailDispatcher(IEmailTransport transport, ILogger<EmailDispatcher> logger) : BackgroundService, IEmailSender
{
    private readonly Channel<EmailMessage> _queue = Channel.CreateBounded<EmailMessage>(new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropWrite },
        _ => LogDropped(logger));

    public void Send(EmailMessage message) => _queue.Writer.TryWrite(message);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await transport.SendAsync(message, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(logger, exception);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // stopping
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "An email could not be sent.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An email was dropped because too many are waiting to be sent.")]
    private static partial void LogDropped(ILogger logger);
}
