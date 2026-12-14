using System.Globalization;
using System.Security.Cryptography;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>
/// The signed-in person's own mail, as the Settings screen shows it. The password is never sent, only whether there is one.
/// </summary>
/// <param name="Mode">How the system sends as this person, which decides what they have to do: <c>own</c> (through a mail server they named themselves), <c>smtp</c> (the organization's mail server: give the password of the mailbox), <c>microsoft365</c> (prove the address is theirs), <c>pickup</c> (a developer's machine: nothing) or <c>none</c> (nothing is set up).</param>
/// <param name="OrganizationMode">How the organization sends, the same words as <paramref name="Mode"/> without <c>own</c>: what the person would have to do if they did not use a server of their own.</param>
/// <param name="OwnServer">The person chose a mail server of their own: <paramref name="Host"/>, <paramref name="Port"/> and <paramref name="UseTls"/> are where it is (kept while they use the organization's way, so that choosing theirs again does not ask for it again).</param>
/// <param name="CanSend">Whether mail can be sent as this person now; if not, <paramref name="Problem"/> says what is missing, in words to act on.</param>
/// <param name="SuggestedAddress">The address and name the person signs in with, to start the form from.</param>
/// <param name="Version">Null until the person has saved something.</param>
public sealed record MyMailAccountView(
    string Mode,
    string OrganizationMode,
    string? Address,
    string? SenderName,
    string? Username,
    bool OwnServer,
    string? Host,
    int Port,
    bool UseTls,
    bool HasPassword,
    bool NeedsPassword,
    bool NeedsConfirmation,
    bool IsConfirmed,
    bool CanSend,
    string? Problem,
    DateTimeOffset? CodeSentAt,
    DateTimeOffset? CodeExpiresAt,
    string? SuggestedAddress,
    string? SuggestedName,
    long? Version);

internal static class MyMailAccountViews
{
    public static async Task<Result<MyMailAccountView>> BuildAsync(
        IIdentityDb db,
        IMailSecretProtector protector,
        IServerMailSettings server,
        long userId,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return UserMailErrors.NotSignedIn;
        }

        var status = await UserMailRoutes.ResolveAsync(db, protector, server, userId, cancellationToken);
        var account = status.Account;
        return new MyMailAccountView(
            UserMailStatus.Wire(status.Mode),
            UserMailStatus.Wire(status.OrganizationMode),
            account?.Address,
            account?.SenderName,
            account?.Username,
            account?.OwnServer ?? false,
            account?.Host,
            account?.Port ?? 587,
            account?.UseTls ?? true,
            account?.ProtectedPassword is not null,
            status.NeedsPassword,
            status.NeedsConfirmation,
            account?.IsConfirmed ?? false,
            status.CanSend,
            status.Problem?.Message,
            account?.CodeExpiresAt is null ? null : account.CodeSentAt,
            account?.CodeExpiresAt,
            user.Email,
            user.DisplayName,
            account is null ? null : RowVersion.Of(db, account));
    }
}

public sealed record GetMyMailAccountQuery : IRequest<MyMailAccountView>;

internal sealed class GetMyMailAccountHandler(IIdentityDb db, IMailSecretProtector protector, IServerMailSettings server, ICurrentUser currentUser)
    : IHandler<GetMyMailAccountQuery, MyMailAccountView>
{
    public async Task<Result<MyMailAccountView>> HandleAsync(GetMyMailAccountQuery query, CancellationToken cancellationToken) =>
        currentUser.UserId is { } userId
            ? await MyMailAccountViews.BuildAsync(db, protector, server, userId, cancellationToken)
            : UserMailErrors.NotSignedIn;
}

/// <summary>
/// Saves the signed-in person's own mail: the address mail is sent from, the name beside it, and either the user name and password of their mailbox on the organization's mail server, or (with
/// <paramref name="OwnServer"/>) a mail server of their own: its name, port and security, and the user name and password of their mailbox there (docs/adr/0054).
/// An empty password keeps the one saved, but only while it still goes to the same place: the organization's way as before, or the same server of their own, port, security and user name; otherwise it
/// has to be typed again. A different address is not the one that was proved, so it has to be confirmed again.
/// </summary>
public sealed record SaveMyMailAccountCommand(
    string Address,
    string? SenderName,
    string? Username,
    string? Password,
    long? Version,
    bool OwnServer = false,
    string? Host = null,
    int Port = 587,
    bool UseTls = true) : ICommand<MyMailAccountView>
{
    // The password never reaches a log through the record being written as text.
    public override string ToString() => nameof(SaveMyMailAccountCommand);
}

internal sealed class SaveMyMailAccountCommandValidator : AbstractValidator<SaveMyMailAccountCommand>
{
    public SaveMyMailAccountCommandValidator(IOwnMailServerPolicy policy)
    {
        RuleFor(command => command.Address).NotEmpty().WithMessage("Enter your email address.")
            .MaximumLength(254).EmailAddress().WithMessage("Enter an email address, such as name@company.com.")
            .Must(OneLine).WithMessage("Use one line.");
        RuleFor(command => command.SenderName).MaximumLength(100).Must(OneLine).WithMessage("Use one line.");
        RuleFor(command => command.Username).MaximumLength(254).Must(OneLine).WithMessage("Use one line.");
        RuleFor(command => command.Password).MaximumLength(512);

        // What is named as the server of their own is connected to by this server, so it is judged here and again where the connection is made.
        When(command => command.OwnServer, () =>
        {
            RuleFor(command => command.Host).Custom((host, context) =>
            {
                if (OwnMailServerRules.HostProblem(host, policy) is { } problem)
                {
                    context.AddFailure(problem);
                }
            });
            RuleFor(command => command.Port).Custom((port, context) =>
            {
                if (OwnMailServerRules.PortProblem(port, policy) is { } problem)
                {
                    context.AddFailure(problem);
                }
            });
            RuleFor(command => command.UseTls).Custom((useTls, context) =>
            {
                if (OwnMailServerRules.SecurityProblem(useTls, policy) is { } problem)
                {
                    context.AddFailure(problem);
                }
            });
        });
    }

    private static bool OneLine(string? value) => value is null || value.IndexOfAny(['\r', '\n']) < 0;
}

internal sealed class SaveMyMailAccountHandler(IIdentityDb db, IMailSecretProtector protector, IServerMailSettings server, ICurrentUser currentUser)
    : IHandler<SaveMyMailAccountCommand, MyMailAccountView>
{
    public async Task<Result<MyMailAccountView>> HandleAsync(SaveMyMailAccountCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return UserMailErrors.NotSignedIn;
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return UserMailErrors.NotSignedIn;
        }

        var account = await db.UserMailAccounts.FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        if (account is not null && (command.Version is not { } version || !RowVersion.IsCurrent(db, account, version)))
        {
            return RowVersion.Stale;
        }

        // The server of their own is only taken while they use it; otherwise what was saved stays, so that choosing it again does not ask for it again.
        var next = new UserMailSettings(
            command.Address.Trim(),
            string.IsNullOrWhiteSpace(command.SenderName) ? user.DisplayName : command.SenderName.Trim(),
            string.IsNullOrWhiteSpace(command.Username) ? null : command.Username.Trim(),
            ProtectedPassword: null,
            command.OwnServer,
            command.OwnServer ? command.Host?.Trim().ToLowerInvariant() : account?.Host,
            command.OwnServer ? command.Port : account?.Port ?? 587,
            command.OwnServer ? command.UseTls : account?.UseTls ?? true);

        // A saved password belongs to the place it was given for: it is kept only while mail still goes there.
        var password = !string.IsNullOrEmpty(command.Password)
            ? protector.Protect(command.Password)
            : account is not null && account.KeepsPasswordFor(next) ? account.ProtectedPassword : null;
        if (command.OwnServer && password is null)
        {
            const string Message = "Enter the password of your mailbox. It has to be typed again when the server, the port, the security or the user name changes.";
            return Error.Validation("validation_failed", Message, new Dictionary<string, string[]> { ["password"] = [Message] });
        }

        var settings = next with { ProtectedPassword = password };

        if (account is null)
        {
            account = UserMailAccount.Create(userId, settings);
            db.UserMailAccounts.Add(account);
        }
        else
        {
            account.Apply(settings);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return RowVersion.Stale;
        }

        return await MyMailAccountViews.BuildAsync(db, protector, server, userId, cancellationToken);
    }
}

/// <summary>
/// Emails a code to the person's own address, which they type back to prove the address is theirs. It is for where the organization sends through Microsoft 365, which could otherwise be made to
/// send as anyone. One code at a time, and not more than one a minute.
/// </summary>
public sealed record SendMailCodeCommand : IRequest<Unit>;

internal sealed class SendMailCodeHandler(
    IIdentityDb db,
    IMailSecretProtector protector,
    IServerMailSettings server,
    ICurrentUser currentUser,
    IEmailSender email,
    TimeProvider time) : IHandler<SendMailCodeCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(SendMailCodeCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return UserMailErrors.NotSignedIn;
        }

        var status = await UserMailRoutes.ResolveAsync(db, protector, server, userId, cancellationToken);
        if (status.Account is not { } account)
        {
            return MailErrors.NoAccount;
        }

        if (!status.NeedsConfirmation)
        {
            return UserMailErrors.ConfirmationNotNeeded;
        }

        if (account.IsConfirmed)
        {
            return UserMailErrors.AlreadyConfirmed;
        }

        var now = time.GetUtcNow();
        if (!account.MayAskForCode(now))
        {
            return UserMailErrors.CodeTooSoon;
        }

        var user = await db.Users.AsNoTracking().FirstAsync(candidate => candidate.Id == userId, cancellationToken);
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D" + UserMailAccount.CodeDigits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        account.IssueCode(RefreshTokenSecret.Hash(UserMailAccount.CodeBinding(userId, account.Address, code)), now);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || DbFailures.IsUniqueViolation(exception))
        {
            return RowVersion.Stale;
        }

        // After the save: a code is only sent once it would work. It goes by the system's own route, from the organization's address.
        email.Send(new EmailMessage(account.Address, UserMailErrors.CodeSubject, UserMailErrors.CodeBody(user.DisplayName, code)));
        return Unit.Value;
    }
}

/// <summary>The person types the code that was emailed to them. A wrong try is counted and kept, so the code cannot be guessed.</summary>
public sealed record ConfirmMailCommand(string? Code) : IRequest<MyMailAccountView>
{
    public override string ToString() => nameof(ConfirmMailCommand);
}

internal sealed class ConfirmMailCommandValidator : AbstractValidator<ConfirmMailCommand>
{
    public ConfirmMailCommandValidator() =>
        RuleFor(command => command.Code).NotEmpty().WithMessage("Enter the code.")
            .Must(code => code is not null && code.Trim().Length == UserMailAccount.CodeDigits && code.Trim().All(char.IsAsciiDigit))
            .WithMessage($"The code is {UserMailAccount.CodeDigits} digits.");
}

internal sealed class ConfirmMailHandler(
    IIdentityDb db,
    IMailSecretProtector protector,
    IServerMailSettings server,
    ICurrentUser currentUser,
    TimeProvider time) : IHandler<ConfirmMailCommand, MyMailAccountView>
{
    public async Task<Result<MyMailAccountView>> HandleAsync(ConfirmMailCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return UserMailErrors.NotSignedIn;
        }

        var account = await db.UserMailAccounts.FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        if (account is null)
        {
            return MailErrors.NoAccount;
        }

        var check = account.CheckCode(RefreshTokenSecret.Hash(UserMailAccount.CodeBinding(userId, account.Address, command.Code!.Trim())), time.GetUtcNow());

        // Kept whatever the answer: a wrong try counts, and the right one is the proof.
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return RowVersion.Stale;
        }

        return check == MailCodeCheck.Confirmed
            ? await MyMailAccountViews.BuildAsync(db, protector, server, userId, cancellationToken)
            : UserMailErrors.Of(check);
    }
}

/// <summary>Sends a short email from the person's own mail account to their own address, and waits, so they hear what the mail service said.</summary>
public sealed record SendMyTestMailCommand : IRequest<Unit>;

internal sealed class SendMyTestMailHandler(
    IIdentityDb db,
    IMailSecretProtector protector,
    IServerMailSettings server,
    ICurrentUser currentUser,
    IMailDelivery delivery) : IHandler<SendMyTestMailCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(SendMyTestMailCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return UserMailErrors.NotSignedIn;
        }

        var status = await UserMailRoutes.ResolveAsync(db, protector, server, userId, cancellationToken);
        if (status.Problem is { } problem)
        {
            return problem;
        }

        try
        {
            await delivery.DeliverAsync(
                status.Route!,
                new EmailMessage(status.Account!.Address, "Test email", "This is a test email from your own mail settings. They work."),
                cancellationToken);
        }
        catch (MailDeliveryException exception)
        {
            return MailErrors.DeliveryFailed(MailDeliveryText.Reason(exception));
        }

        return Unit.Value;
    }
}
