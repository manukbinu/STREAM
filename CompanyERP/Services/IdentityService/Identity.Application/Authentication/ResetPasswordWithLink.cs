using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Authentication;

/// <summary>Sets a new password for whoever holds a reset link that still works. Every session of the person ends: they sign in again with the new one.</summary>
public sealed record ResetPasswordWithLinkCommand(string Token, string NewPassword) : IRequest<Unit>
{
    // Neither of its values belongs in a log.
    public override string ToString() => nameof(ResetPasswordWithLinkCommand);
}

internal sealed class ResetPasswordWithLinkCommandValidator : AbstractValidator<ResetPasswordWithLinkCommand>
{
    public ResetPasswordWithLinkCommandValidator(AuthSettings settings)
    {
        RuleFor(command => command.Token).NotEmpty().MaximumLength(128);

        RuleFor(command => command.NewPassword)
            .Custom((password, context) =>
            {
                foreach (var problem in PasswordRules.Problems(password ?? string.Empty, username: null, settings))
                {
                    context.AddFailure(problem);
                }
            });
    }
}

internal sealed class ResetPasswordWithLinkHandler(
    IIdentityDb db,
    IPasswordService passwords,
    AuthSettings settings,
    TimeProvider time,
    IActingUserScope acting)
    : IHandler<ResetPasswordWithLinkCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ResetPasswordWithLinkCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var hash = RefreshTokenSecret.Hash(command.Token);
        var token = await db.PasswordResetTokens.FirstOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken);
        if (token is null || !token.IsUsable(now))
        {
            return AuthErrors.ResetLinkInvalid;
        }

        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == token.UserId, cancellationToken);
        if (user is null || !user.CanSignIn || token.AccountStamp != PasswordResetStamp.Of(user))
        {
            return AuthErrors.ResetLinkInvalid;
        }

        // A password that is not acceptable leaves the link usable, so the person can try another.
        var problems = PasswordRules.Problems(command.NewPassword, user.Username, settings).ToList();
        if (passwords.Verify(user.PasswordHash!, command.NewPassword) != PasswordCheck.Failed)
        {
            problems.Add("Choose a password you have not been using.");
        }

        if (problems.Count > 0)
        {
            return AuthErrors.PasswordUnacceptable(problems);
        }

        acting.ActAs(user.Id, user.Username);
        token.MarkUsed(now);
        user.ChangePasswordByResetLink(passwords.Hash(command.NewPassword));

        var sessions = await db.UserSessions
            .Where(session => session.UserId == user.Id && session.RevokedAt == null)
            .ToListAsync(cancellationToken);
        sessions.ForEach(session => session.Revoke(now, SessionRevocationReasons.PasswordReset));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The same link used twice at once: the row version lets only one through.
            return AuthErrors.ResetLinkInvalid;
        }

        return Unit.Value;
    }
}
