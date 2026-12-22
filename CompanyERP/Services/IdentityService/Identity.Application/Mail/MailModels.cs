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

    /// <summary>The same for whoever sends from the organization's mailbox: it is an administrator who can enter it again.</summary>
    public static readonly Error OrganizationSecretUnreadable = Error.BusinessRule(
        "mail.secret_unreadable",
        "The saved password of the organization's mail can no longer be read. Ask an administrator to enter it again in Administration, Mail configuration.");

    public static Error DeliveryFailed(string reason) => Error.BusinessRule(CompanyERP.Contracts.Mail.MailErrorCodes.DeliveryFailed, $"The email could not be sent. {reason}");

    public static readonly Error ServerNotSet = Error.BusinessRule(
        CompanyERP.Contracts.Mail.MailErrorCodes.NotConfigured,
        "The system has no mail service set up. Ask an administrator to set it up in Administration, Mail configuration.");

    public static readonly Error NoAccount = Error.BusinessRule(
        CompanyERP.Contracts.Mail.MailErrorCodes.SenderNotConfigured,
        "You have not set up your own mail yet. Open Settings, Mail and enter your address.");

    public static readonly Error NotConfirmed = Error.BusinessRule(
        CompanyERP.Contracts.Mail.MailErrorCodes.SenderNotConfigured,
        "Your mail address has not been confirmed yet. Open Settings, Mail, ask for a code and enter it.");

    public static readonly Error OwnServerNotSet = Error.BusinessRule(
        CompanyERP.Contracts.Mail.MailErrorCodes.SenderNotConfigured,
        "You chose to send through a mail server of your own, but have not named it. Open Settings, Mail and enter the server.");

    public static readonly Error PasswordNeeded = Error.BusinessRule(
        CompanyERP.Contracts.Mail.MailErrorCodes.SenderNotConfigured,
        "Enter the password of your mailbox in Settings, Mail.");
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

    /// <summary>
    /// The way the organization's own mail goes: what the Mail Configuration screen says when sending is turned on there, otherwise what the server's configuration file says. What goes this way is
    /// correspondence, so the mailbox keeps a copy. A failure says what has to be put right.
    /// </summary>
    public static async Task<Result<MailRoute>> OrganizationAsync(IIdentityDb db, IMailSecretProtector protector, IServerMailSettings server, CancellationToken cancellationToken)
    {
        var saved = Of(await SavedAsync(db, cancellationToken), protector);
        if (saved.IsFailure)
        {
            return MailErrors.OrganizationSecretUnreadable;
        }

        return (saved.Value ?? server.Organization) is { SenderAddress.Length: > 0 } route ? route with { KeepCopy = true } : MailErrors.ServerNotSet;
    }

    public static Task<MailConfiguration?> SavedAsync(IIdentityDb db, CancellationToken cancellationToken) =>
        db.MailConfigurations.FirstOrDefaultAsync(configuration => configuration.Key == MailConfiguration.SingletonKey, cancellationToken);
}
