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
/// <param name="Mode">How the system sends, which decides what the person has to do: <c>smtp</c> (give the password of the mailbox), <c>microsoft365</c> (prove the address is theirs), <c>pickup</c> (a developer's machine: nothing) or <c>none</c> (nothing is set up).</param>
/// <param name="CanSend">Whether mail can be sent as this person now; if not, <paramref name="Problem"/> says what is missing, in words to act on.</param>
/// <param name="SuggestedAddress">The address and name the person signs in with, to start the form from.</param>
/// <param name="Version">Null until the person has saved something.</param>
public sealed record MyMailAccountView(
    string Mode,
    string? Address,
    string? SenderName,
    string? Username,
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
            account?.Address,
            account?.SenderName,
            account?.Username,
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
/// Saves the signed-in person's own mail: the address mail is sent from, the name beside it, and, where the organization sends through a mail server, the user name and password of the mailbox.
/// An empty password keeps the one saved. A different address is not the one that was proved, so it has to be confirmed again.
/// </summary>
public sealed record SaveMyMailAccountCommand(string Address, string? SenderName, string? Username, string? Password, long? Version) : ICommand<MyMailAccountView>
{
    // The password never reaches a log through the record being written as text.
    public override string ToString() => nameof(SaveMyMailAccountCommand);
}

internal sealed class SaveMyMailAccountCommandValidator : AbstractValidator<SaveMyMailAccountCommand>
{
    public SaveMyMailAccountCommandValidator()
    {
        RuleFor(command => command.Address).NotEmpty().WithMessage("Enter your email address.")
            .MaximumLength(254).EmailAddress().WithMessage("Enter an email address, such as name@company.com.")
            .Must(OneLine).WithMessage("Use one line.");
        RuleFor(command => command.SenderName).MaximumLength(100).Must(OneLine).WithMessage("Use one line.");
        RuleFor(command => command.Username).MaximumLength(254).Must(OneLine).WithMessage("Use one line.");
        RuleFor(command => command.Password).MaximumLength(512);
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

        var password = !string.IsNullOrEmpty(command.Password) ? protector.Protect(command.Password) : account?.ProtectedPassword;
        var settings = new UserMailSettings(
            command.Address.Trim(),
            string.IsNullOrWhiteSpace(command.SenderName) ? user.DisplayName : command.SenderName.Trim(),
            string.IsNullOrWhiteSpace(command.Username) ? null : command.Username.Trim(),
            password);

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
