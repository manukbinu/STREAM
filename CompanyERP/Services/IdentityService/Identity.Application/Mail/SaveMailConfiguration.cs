using System.Text;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>
/// Replaces the mail configuration. A password or client secret that is left empty keeps the saved one, but only while it still goes to the same place:
/// if the server, port, encryption, user name or application changes, the secret must be typed again. Otherwise somebody allowed to edit this screen could
/// point it at a machine of their own and be sent a secret they were never told.
/// </summary>
public sealed record SaveMailConfigurationCommand(
    bool IsEnabled,
    string Method,
    string? SenderAddress,
    string? SenderName,
    string? Host,
    int Port,
    bool UseTls,
    string? Username,
    string? Password,
    string? TenantId,
    string? ClientId,
    string? ClientSecret,
    string ResetSubject,
    string ResetBody,
    long? Version) : ICommand<MailConfigurationView>
{
    // The password and the client secret never reach a log through the record being written as text.
    public override string ToString() => nameof(SaveMailConfigurationCommand);
}

internal sealed class SaveMailConfigurationCommandValidator : AbstractValidator<SaveMailConfigurationCommand>
{
    public SaveMailConfigurationCommandValidator()
    {
        RuleFor(command => command.Method).Must(method => MailMethods.All.Contains(method)).WithMessage("Choose how the email is sent.");
        RuleFor(command => command.SenderAddress).MaximumLength(254).EmailAddress().When(command => !string.IsNullOrWhiteSpace(command.SenderAddress));
        RuleFor(command => command.SenderName).MaximumLength(100).Must(OneLine).WithMessage("Use one line.");
        RuleFor(command => command.Host).MaximumLength(253).Must(host => Uri.CheckHostName(host!.Trim()) != UriHostNameType.Unknown)
            .WithMessage("Enter a server name, such as smtp.office365.com.").When(command => !string.IsNullOrWhiteSpace(command.Host));
        RuleFor(command => command.Port).InclusiveBetween(1, 65535);
        RuleFor(command => command.Username).MaximumLength(254);
        RuleFor(command => command.Password).MaximumLength(512);
        RuleFor(command => command.ClientSecret).MaximumLength(512);

        // Both end up in the address of a request to Microsoft, so they may hold nothing but what an id or a domain name holds.
        RuleFor(command => command.TenantId).MaximumLength(100).Matches("^\\s*[A-Za-z0-9.-]+\\s*$")
            .WithMessage("Enter the Directory (tenant) ID.").When(command => !string.IsNullOrWhiteSpace(command.TenantId));
        RuleFor(command => command.ClientId).MaximumLength(100).Matches("^\\s*[A-Za-z0-9-]+\\s*$")
            .WithMessage("Enter the Application (client) ID.").When(command => !string.IsNullOrWhiteSpace(command.ClientId));

        When(command => command.IsEnabled, () =>
        {
            RuleFor(command => command.SenderAddress).NotEmpty().WithMessage("Enter the address the email is sent from.");
            When(command => command.Method == MailMethods.Smtp, () => RuleFor(command => command.Host).NotEmpty().WithMessage("Enter the mail server."));
            When(command => command.Method == MailMethods.Microsoft365, () =>
            {
                RuleFor(command => command.TenantId).NotEmpty().WithMessage("Enter the Directory (tenant) ID.");
                RuleFor(command => command.ClientId).NotEmpty().WithMessage("Enter the Application (client) ID.");
            });
        });

        RuleFor(command => command.ResetSubject).NotEmpty().WithMessage("Enter a subject.").MaximumLength(200).Must(OneLine).WithMessage("Use one line.");
        RuleFor(command => command.ResetBody).NotEmpty().WithMessage("Write the message.").MaximumLength(4000)
            .Must(body => body?.Contains(PasswordResetTemplate.LinkPlaceholder, StringComparison.Ordinal) == true)
            .WithMessage("The message must contain {link}, or the person gets no way to reset the password.");
    }

    private static bool OneLine(string? value) => value is null || value.IndexOfAny(['\r', '\n']) < 0;
}

internal sealed class SaveMailConfigurationHandler(IIdentityDb db, IMailSecretProtector protector, IActivityRecorder activity)
    : IHandler<SaveMailConfigurationCommand, MailConfigurationView>
{
    public async Task<Result<MailConfigurationView>> HandleAsync(SaveMailConfigurationCommand command, CancellationToken cancellationToken)
    {
        var saved = await MailRoutes.SavedAsync(db, cancellationToken);
        if (saved is not null && (command.Version is not { } version || !RowVersion.IsCurrent(db, saved, version)))
        {
            return RowVersion.Stale;
        }

        var host = Clean(command.Host);
        var username = Clean(command.Username);
        var tenant = Clean(command.TenantId);
        var client = Clean(command.ClientId);

        var sameServer = saved is not null
            && string.Equals(saved.Host, host, StringComparison.OrdinalIgnoreCase)
            && saved.Port == command.Port
            && saved.UseTls == command.UseTls
            && string.Equals(saved.Username, username, StringComparison.Ordinal);
        var sameApplication = saved is not null
            && string.Equals(saved.TenantId, tenant, StringComparison.OrdinalIgnoreCase)
            && string.Equals(saved.ClientId, client, StringComparison.OrdinalIgnoreCase);

        var password = !string.IsNullOrEmpty(command.Password) ? protector.Protect(command.Password) : sameServer ? saved!.ProtectedPassword : null;
        var clientSecret = !string.IsNullOrEmpty(command.ClientSecret) ? protector.Protect(command.ClientSecret) : sameApplication ? saved!.ProtectedClientSecret : null;

        if (command.IsEnabled)
        {
            if (command.Method == MailMethods.Smtp && username is not null && password is null)
            {
                return Missing("password", "Enter the password. It has to be typed again when the server or user name changes.");
            }

            if (command.Method == MailMethods.Microsoft365 && clientSecret is null)
            {
                return Missing("clientSecret", "Enter the client secret. It has to be typed again when the tenant or client ID changes.");
            }
        }

        var settings = new MailSettings(
            command.IsEnabled,
            command.Method,
            Clean(command.SenderAddress),
            Clean(command.SenderName),
            host,
            command.Port,
            command.UseTls,
            username,
            password,
            tenant,
            client,
            clientSecret,
            command.ResetSubject.Trim(),
            command.ResetBody.ReplaceLineEndings("\n").Trim());

        if (saved is null)
        {
            saved = MailConfiguration.Create(settings);
            db.MailConfigurations.Add(saved);
        }
        else
        {
            saved.Apply(settings);
        }

        activity.Stage(new ActivityRecord(
            ActivityTypes.ModifySettings,
            "Changed the mail configuration",
            ModuleName: "Administration",
            EntityName: nameof(MailConfiguration),
            Label: "Mail configuration"));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return RowVersion.Stale;
        }

        return GetMailConfigurationHandler.View(db, saved);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Error Missing(string field, string message) =>
        Error.Validation("validation_failed", message, new Dictionary<string, string[]> { [field] = [message] });
}
