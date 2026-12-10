using System.Globalization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Mail;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Authentication;

/// <summary>
/// Somebody says they forgot their password. If the name or address belongs to a person who can sign in and has an email address, a link is sent to that
/// address. The answer is the same whatever happened, so it cannot be used to find out who has an account.
/// </summary>
public sealed record ForgotPasswordCommand(string UsernameOrEmail) : IRequest<Unit>;

internal sealed class ForgotPasswordCommandValidator : AbstractValidator<ForgotPasswordCommand>
{
    public ForgotPasswordCommandValidator() => RuleFor(command => command.UsernameOrEmail).NotEmpty().MaximumLength(256);
}

internal sealed class ForgotPasswordHandler(
    IIdentityDb db,
    IEmailSender email,
    AuthSettings settings,
    TimeProvider time,
    IActingUserScope acting,
    IActivityRecorder activity)
    : IHandler<ForgotPasswordCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ForgotPasswordCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var key = User.Normalize(command.UsernameOrEmail);
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.NormalizedUsername == key || candidate.NormalizedEmail == key, cancellationToken);

        if (user is null || !user.CanSignIn || user.Email is null)
        {
            return Unit.Value;
        }

        var outstanding = await db.PasswordResetTokens
            .Where(token => token.UserId == user.Id && token.UsedAt == null)
            .ToListAsync(cancellationToken);
        if (outstanding.Any(token => token.CreatedAt > now - settings.PasswordResetCooldown))
        {
            return Unit.Value;
        }

        // Only the newest link works.
        outstanding.ForEach(token => token.MarkUsed(now));

        var secret = RefreshTokenSecret.Generate();
        acting.ActAs(user.Id, user.Username);
        db.PasswordResetTokens.Add(PasswordResetToken.Issue(user.Id, RefreshTokenSecret.Hash(secret), PasswordResetStamp.Of(user), now + settings.PasswordResetLifetime));

        activity.Stage(new ActivityRecord(
            ActivityTypes.RequestPasswordReset,
            $"A password reset link was sent to '{user.Username}'",
            ModuleName: "Authentication",
            EntityName: nameof(User),
            RecordId: user.Id.ToString(CultureInfo.InvariantCulture),
            UserId: user.Id,
            Username: user.Username,
            Label: user.Username));

        await db.SaveChangesAsync(cancellationToken);

        // After the save: a link is only sent once it would work. The token follows '#', which a browser never sends to a server, so it stays out of
        // access logs.
        var link = $"{settings.ApplicationUrl.TrimEnd('/')}/reset-password#token={secret}";
        var configured = await MailRoutes.SavedAsync(db, cancellationToken);
        string Fill(string template) => PasswordResetTemplate.Fill(template, user.DisplayName, user.Username, link, settings.PasswordResetLifetime);
        email.Send(new EmailMessage(
            user.Email,
            Fill(configured?.ResetSubject ?? PasswordResetTemplate.DefaultSubject),
            Fill(configured?.ResetBody ?? PasswordResetTemplate.DefaultBody)));

        return Unit.Value;
    }
}

/// <summary>What a reset link is tied to.</summary>
internal static class PasswordResetStamp
{
    public static string Of(User user) => RefreshTokenSecret.Hash($"{user.PasswordHash}|{user.NormalizedEmail}");
}
