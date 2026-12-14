using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>How the system can send as a person: by default as the organization sends, or through a mail server of the person's own (docs/adr/0054).</summary>
public enum UserMailMode
{
    /// <summary>Nothing is set up to send with.</summary>
    None,

    /// <summary>Through the organization's mail server, signed in with the person's own mailbox.</summary>
    Smtp,

    /// <summary>Through Microsoft 365, as the person's address, once the address is proved to be theirs.</summary>
    Microsoft365,

    /// <summary>On a developer's machine: written into a folder.</summary>
    Pickup,

    /// <summary>Through a mail server the person named themselves, signed in with their own mailbox there. It does not depend on how the organization sends.</summary>
    OwnServer,
}

/// <summary>What it takes for a person to send mail, and whether they can now.</summary>
/// <param name="Route">What to send with; null while <paramref name="Problem"/> is set.</param>
public sealed record UserMailStatus(UserMailMode Mode, UserMailAccount? Account, bool NeedsPassword, bool NeedsConfirmation, Error? Problem, MailRoute? Route)
{
    /// <summary>How the organization sends, whatever the person chose: what the person would have to do if they used the organization's way.</summary>
    public UserMailMode OrganizationMode { get; init; } = Mode;

    public bool CanSend => Problem is null;

    public static string Wire(UserMailMode mode) => mode switch
    {
        UserMailMode.Smtp => MailMethods.Smtp,
        UserMailMode.Microsoft365 => MailMethods.Microsoft365,
        UserMailMode.Pickup => MailRoute.PickupMethod,
        UserMailMode.OwnServer => "own",
        _ => "none",
    };
}

public static class UserMailRoutes
{
    /// <summary>
    /// The way a person sends mail: through a mail server of their own if they named one (docs/adr/0054); otherwise through the organization's mail service if one is turned on (the Mail
    /// Configuration screen), else the server the configuration file names, else, on a developer's machine, a folder. What the person must have done follows from that: for a mail server, given the
    /// password of their mailbox; for Microsoft 365, proved the address is theirs.
    /// </summary>
    public static async Task<UserMailStatus> ResolveAsync(
        IIdentityDb db,
        IMailSecretProtector protector,
        IServerMailSettings server,
        long userId,
        CancellationToken cancellationToken)
    {
        var saved = await MailRoutes.SavedAsync(db, cancellationToken);
        var account = await db.UserMailAccounts.FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);

        var (mode, smtpServer) = ModeOf(saved, server);

        // A person who named a mail server of their own does not depend on how the organization sends: it takes the server's name and the password of their mailbox there.
        if (account is { OwnServer: true })
        {
            return OwnServerStatus(account, mode, protector);
        }

        var needsPassword = mode == UserMailMode.Smtp;
        var needsConfirmation = mode == UserMailMode.Microsoft365;

        if (mode == UserMailMode.None)
        {
            return new UserMailStatus(mode, account, needsPassword, needsConfirmation, MailErrors.ServerNotSet, null);
        }

        if (account is null)
        {
            return new UserMailStatus(mode, account, needsPassword, needsConfirmation, MailErrors.NoAccount, null);
        }

        switch (mode)
        {
            case UserMailMode.Smtp:
            {
                if (account.ProtectedPassword is null)
                {
                    return new UserMailStatus(mode, account, needsPassword, needsConfirmation, MailErrors.PasswordNeeded, null);
                }

                var password = protector.Unprotect(account.ProtectedPassword);
                if (password is null)
                {
                    return new UserMailStatus(mode, account, needsPassword, needsConfirmation, MailErrors.SecretUnreadable, null);
                }

                var route = new MailRoute(
                    MailMethods.Smtp,
                    account.Address,
                    account.SenderName,
                    smtpServer!.Host,
                    smtpServer.Port,
                    smtpServer.UseTls,
                    account.Username ?? account.Address,
                    password,
                    TenantId: null,
                    ClientId: null,
                    ClientSecret: null,
                    KeepCopy: true);
                return new UserMailStatus(mode, account, needsPassword, needsConfirmation, null, route);
            }

            case UserMailMode.Microsoft365:
            {
                if (!account.IsConfirmed)
                {
                    return new UserMailStatus(mode, account, needsPassword, needsConfirmation, MailErrors.NotConfirmed, null);
                }

                var secret = saved!.ProtectedClientSecret is null ? null : protector.Unprotect(saved.ProtectedClientSecret);
                if (saved.ProtectedClientSecret is not null && secret is null)
                {
                    return new UserMailStatus(mode, account, needsPassword, needsConfirmation, MailErrors.SecretUnreadable, null);
                }

                var route = new MailRoute(
                    MailMethods.Microsoft365,
                    account.Address,
                    account.SenderName,
                    Host: null,
                    Port: 0,
                    UseTls: false,
                    Username: null,
                    Password: null,
                    saved.TenantId,
                    saved.ClientId,
                    secret,
                    KeepCopy: true);
                return new UserMailStatus(mode, account, needsPassword, needsConfirmation, null, route);
            }

            default:
                return new UserMailStatus(
                    mode,
                    account,
                    needsPassword,
                    needsConfirmation,
                    null,
                    new MailRoute(MailRoute.PickupMethod, account.Address, account.SenderName, server.PickupFolder, Port: 0, UseTls: false, Username: null, Password: null, TenantId: null, ClientId: null, ClientSecret: null));
        }
    }

    /// <summary>The way of a person who named their own mail server: what is missing, or the route that goes there. The server is the person's choice, so the route says so and is judged again where it is connected to.</summary>
    private static UserMailStatus OwnServerStatus(UserMailAccount account, UserMailMode organizationMode, IMailSecretProtector protector)
    {
        UserMailStatus Refused(Error problem) => new(UserMailMode.OwnServer, account, NeedsPassword: true, NeedsConfirmation: false, problem, Route: null) { OrganizationMode = organizationMode };

        if (string.IsNullOrWhiteSpace(account.Host))
        {
            return Refused(MailErrors.OwnServerNotSet);
        }

        if (account.ProtectedPassword is null)
        {
            return Refused(MailErrors.PasswordNeeded);
        }

        var password = protector.Unprotect(account.ProtectedPassword);
        if (password is null)
        {
            return Refused(MailErrors.SecretUnreadable);
        }

        var route = new MailRoute(
            MailMethods.Smtp,
            account.Address,
            account.SenderName,
            account.Host,
            account.Port,
            account.UseTls,
            account.Username ?? account.Address,
            password,
            TenantId: null,
            ClientId: null,
            ClientSecret: null,
            KeepCopy: true,
            ChosenByPerson: true);
        return new UserMailStatus(UserMailMode.OwnServer, account, NeedsPassword: true, NeedsConfirmation: false, Problem: null, route) { OrganizationMode = organizationMode };
    }

    /// <summary>
    /// How this installation sends: what the Mail Configuration screen says if sending is turned on there; otherwise the mail server the configuration file names; otherwise, where it is not a
    /// production server, a folder; otherwise nothing.
    /// </summary>
    private static (UserMailMode Mode, ServerMailServer? Smtp) ModeOf(MailConfiguration? saved, IServerMailSettings server)
    {
        if (saved is { IsEnabled: true })
        {
            if (saved.Method == MailMethods.Microsoft365)
            {
                return (UserMailMode.Microsoft365, null);
            }

            return string.IsNullOrWhiteSpace(saved.Host)
                ? (UserMailMode.None, null)
                : (UserMailMode.Smtp, new ServerMailServer(saved.Host, saved.Port, saved.UseTls));
        }

        if (server.Server is { } named)
        {
            return (UserMailMode.Smtp, named);
        }

        return server.PickupFolder is not null ? (UserMailMode.Pickup, null) : (UserMailMode.None, null);
    }
}

/// <summary>What is made of an error from the mail service before it is shown anywhere: no address in it.</summary>
public static class MailText
{
    /// <summary>The words with every email address in them replaced, because a mail server's answer often repeats the address it refused.</summary>
    public static string WithoutAddresses(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"<?[^\s<>""']+@[^\s<>""']+>?", "(address)", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
}

public static class UserMailErrors
{
    public static readonly Error NotSignedIn = Error.Unauthorized("auth.not_signed_in", "You are not signed in.");

    public static readonly Error ConfirmationNotNeeded = Error.BusinessRule("mail.confirmation_not_needed", "Your mail does not need to be confirmed.");

    public static readonly Error AlreadyConfirmed = Error.BusinessRule("mail.already_confirmed", "Your mail address is already confirmed.");

    public static readonly Error CodeTooSoon = Error.BusinessRule("mail.code_too_soon", "A code was sent a moment ago. Wait a minute before asking for another.");

    public static readonly Error NoCode = Error.BusinessRule("mail.code_missing", "No code has been sent to you. Ask for one first.");

    public static readonly Error CodeWrong = Error.BusinessRule("mail.code_wrong", "That code is not right. Check it and try again.");

    public static readonly Error CodeExpired = Error.BusinessRule("mail.code_expired", "That code has run out. Ask for a new one.");

    public static readonly Error CodeTooManyTries = Error.BusinessRule("mail.code_tries", "Too many wrong codes. Ask for a new one.");

    public static Error Of(MailCodeCheck check) => check switch
    {
        MailCodeCheck.Expired => CodeExpired,
        MailCodeCheck.NoCode => NoCode,
        MailCodeCheck.TooManyAttempts => CodeTooManyTries,
        _ => CodeWrong,
    };

    public static string CodeSubject => "Your mail confirmation code";

    public static string CodeBody(string name, string code) =>
        $"Hello {name},{Environment.NewLine}{Environment.NewLine}"
        + $"Your confirmation code is {code}. Enter it in Settings, Mail to confirm that this address is yours. It works for {(int)UserMailAccount.CodeLifetime.TotalMinutes} minutes."
        + $"{Environment.NewLine}{Environment.NewLine}If you did not ask for it, ignore this message: nothing changes until the code is entered.";
}

/// <summary>The words a mail error carries when it is seen by the person who sent.</summary>
public static class MailDeliveryText
{
    public static string Reason(MailDeliveryException exception) => MailText.WithoutAddresses(exception.Message);
}

/// <summary>The send's reply, named in one place.</summary>
public static class MailReplies
{
    public static SendMailResponse Sent { get; } = new(MailOutcomes.Sent);

    public static SendMailResponse AlreadySent { get; } = new(MailOutcomes.AlreadySent);
}
