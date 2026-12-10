using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>The mail configuration as the screen sees it. The secrets are never sent: only whether there is one.</summary>
public sealed record MailConfigurationView(
    bool IsEnabled,
    string Method,
    string? SenderAddress,
    string? SenderName,
    string? Host,
    int Port,
    bool UseTls,
    string? Username,
    bool HasPassword,
    string? TenantId,
    string? ClientId,
    bool HasClientSecret,
    string ResetSubject,
    string ResetBody,
    string DefaultResetSubject,
    string DefaultResetBody,
    long? Version);

public static class MailErrors
{
    public static readonly Error NotConfigured = Error.BusinessRule("mail.not_configured", "Fill in the settings, turn sending on and save before sending a test email.");

    public static readonly Error SecretUnreadable = Error.BusinessRule("mail.secret_unreadable", "The saved password can no longer be read. Enter it again and save.");

    public static Error DeliveryFailed(string reason) => Error.BusinessRule("mail.delivery_failed", $"The email could not be sent. {reason}");
}

public static class MailRoutes
{
    /// <summary>The route the saved configuration describes, or null when sending is off. A secret that cannot be decrypted is an error.</summary>
    public static Result<MailRoute?> Of(MailConfiguration? saved, IMailSecretProtector protector)
    {
        if (saved is not { IsEnabled: true })
        {
            return (MailRoute?)null;
        }

        var protectedSecret = saved.Method == MailMethods.Smtp ? saved.ProtectedPassword : saved.ProtectedClientSecret;
        var secret = protectedSecret is null ? null : protector.Unprotect(protectedSecret);
        if (protectedSecret is not null && secret is null)
        {
            return MailErrors.SecretUnreadable;
        }

        var smtp = saved.Method == MailMethods.Smtp;
        return new MailRoute(
            saved.Method,
            saved.SenderAddress ?? string.Empty,
            saved.SenderName ?? string.Empty,
            saved.Host,
            saved.Port,
            saved.UseTls,
            saved.Username,
            smtp ? secret : null,
            saved.TenantId,
            saved.ClientId,
            smtp ? null : secret);
    }

    public static Task<MailConfiguration?> SavedAsync(IIdentityDb db, CancellationToken cancellationToken) =>
        db.MailConfigurations.FirstOrDefaultAsync(configuration => configuration.Key == MailConfiguration.SingletonKey, cancellationToken);
}
