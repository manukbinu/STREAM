using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Mail;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.SharedKernel.Organization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>
/// Sends one email: with the Mail Configuration screen's settings when sending is turned on there; otherwise with the server's configuration file
/// (SMTP, or the pickup folder in development). See <see cref="EmailOptions"/>.
/// </summary>
internal sealed partial class EmailTransport(
    IServiceScopeFactory scopes,
    IMailDelivery delivery,
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    TimeProvider time,
    ILogger<EmailTransport> logger)
    : IEmailTransport
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var route = await SavedRouteAsync(cancellationToken);

        if (route is null && !string.IsNullOrWhiteSpace(settings.Host))
        {
            route = new MailRoute(
                MailMethods.Smtp,
                settings.FromAddress ?? settings.Username ?? string.Empty,
                settings.FromName,
                settings.Host,
                settings.Port,
                settings.EnableSsl,
                settings.Username,
                settings.Password,
                TenantId: null,
                ClientId: null,
                ClientSecret: null);
        }

        if (route is not null)
        {
            await delivery.DeliverAsync(route, message, cancellationToken);
            return;
        }

        if (!string.IsNullOrWhiteSpace(settings.PickupDirectory) && !environment.IsProduction())
        {
            var folder = Path.GetFullPath(settings.PickupDirectory, environment.ContentRootPath);
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, $"{time.GetUtcNow():yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt");
            await File.WriteAllTextAsync(file, $"To: {message.To}\nSubject: {message.Subject}\n\n{message.Body}\n", cancellationToken);
            LogWritten(logger, file);
            return;
        }

        LogNotConfigured(logger);
    }

    private async Task<MailRoute?> SavedRouteAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Maintenance);
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var route = MailRoutes.Of(await MailRoutes.SavedAsync(db, cancellationToken), scope.ServiceProvider.GetRequiredService<IMailSecretProtector>());

        return route.IsSuccess ? route.Value : throw new MailDeliveryException(route.Error.Message);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "No mail server is configured: the email was written to {File}.")]
    private static partial void LogWritten(ILogger logger, string file);

    [LoggerMessage(Level = LogLevel.Error, Message = "An email could not be sent because no mail server is configured (Administration, Mail Configuration).")]
    private static partial void LogNotConfigured(ILogger logger);
}
