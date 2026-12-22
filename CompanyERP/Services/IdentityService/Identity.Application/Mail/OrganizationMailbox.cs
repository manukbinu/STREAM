using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>Which mailbox is the organization's, and whether it can be sent from and read, for the service that asks on the internal port.</summary>
public sealed record GetOrganizationMailboxQuery : IQuery<OrganizationMailbox>;

internal sealed class GetOrganizationMailboxHandler(IIdentityDb db, IMailSecretProtector protector, IServerMailSettings server) : IHandler<GetOrganizationMailboxQuery, OrganizationMailbox>
{
    public async Task<Result<OrganizationMailbox>> HandleAsync(GetOrganizationMailboxQuery query, CancellationToken cancellationToken)
    {
        var route = await MailRoutes.OrganizationAsync(db, protector, server, cancellationToken);
        if (route.IsFailure)
        {
            // The address is said even when its password cannot be read: the person who puts it right has to know which mailbox it is about.
            var saved = await MailRoutes.SavedAsync(db, cancellationToken);
            var problem = new MailProblem(route.Error.Code, route.Error.Message);
            return new OrganizationMailbox(saved is { IsEnabled: true } ? saved.SenderAddress : null, saved is { IsEnabled: true } ? saved.SenderName : null, false, problem, false, problem);
        }

        var readable = MailboxRules.CanBeRead(route.Value);
        return new OrganizationMailbox(
            route.Value.SenderAddress,
            route.Value.SenderName,
            true,
            null,
            readable,
            readable ? null : new MailProblem(MailboxErrors.NotMicrosoft365.Code, MailboxErrors.NotMicrosoft365.Message));
    }
}

internal static class MailboxRules
{
    /// <summary>Only a Microsoft 365 mailbox can be read: the application signs in as itself there. A mail server takes mail to send and offers no way to read it back.</summary>
    public static bool CanBeRead(MailRoute route) => route.Method == MailMethods.Microsoft365;

    /// <summary>The way to the organization's mailbox for reading it; a failure says what has to be put right.</summary>
    public static async Task<Result<MailRoute>> ReadableAsync(IIdentityDb db, IMailSecretProtector protector, IServerMailSettings server, CancellationToken cancellationToken)
    {
        var route = await MailRoutes.OrganizationAsync(db, protector, server, cancellationToken);
        return route.IsFailure || CanBeRead(route.Value) ? route : MailboxErrors.NotMicrosoft365;
    }
}

public static class MailboxErrors
{
    public static readonly Error NotMicrosoft365 = Error.BusinessRule(
        MailErrorCodes.CannotBeRead,
        "Replies can only be read from a Microsoft 365 mailbox, and mail is not set up that way. An administrator can change it in Administration, Mail configuration.");

    public static readonly Error Gone = Error.NotFound(MailErrorCodes.MessageGone, "The mail or its file is no longer in the mailbox.");

    /// <summary>The mail service's own words, with every address taken out.</summary>
    public static Error ReadFailed(MailboxReadException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Error.BusinessRule(MailErrorCodes.ReadFailed, $"The mailbox could not be read. {MailText.WithoutAddresses(exception.Message)}");
    }
}
