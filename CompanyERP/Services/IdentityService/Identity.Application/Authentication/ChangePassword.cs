using System.Globalization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Authentication;

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : IRequest<Unit>;

internal sealed class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator(AuthSettings settings)
    {
        RuleFor(command => command.CurrentPassword).NotEmpty().MaximumLength(256);

        // The policy's own messages, so the person is told exactly what to fix. (The username check needs the account, so the handler adds it.)
        RuleFor(command => command.NewPassword)
            .Custom((password, context) =>
            {
                foreach (var problem in PasswordRules.Problems(password, username: null, settings))
                {
                    context.AddFailure(problem);
                }
            });
    }
}

/// <summary>
/// Changes the signed-in user's own password. The current password must be given and is checked like a sign-in: a wrong one counts toward the
/// lockout, so a stolen access token cannot be used to guess it. Every other session of the user is ended; this one carries on.
/// Not a command, because the failed check must still be saved.
/// </summary>
internal sealed class ChangePasswordHandler(
    IIdentityDb db,
    IPasswordService passwords,
    AuthSettings settings,
    TimeProvider time,
    ICurrentUser currentUser,
    IActivityRecorder activity)
    : IHandler<ChangePasswordCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        var now = time.GetUtcNow();
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null || !user.CanSignIn)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        if (user.IsLockedOut(now))
        {
            passwords.SimulateVerification(command.CurrentPassword);
            return AuthErrors.CurrentPasswordIncorrect;
        }

        if (passwords.Verify(user.PasswordHash!, command.CurrentPassword) == PasswordCheck.Failed)
        {
            var locked = user.RegisterFailedLogin(now, settings.MaxFailedLogins, settings.LockoutDuration);
            activity.Stage(new ActivityRecord(
                ActivityTypes.SecurityAlert,
                locked
                    ? $"'{user.Username}' was locked after repeated wrong current passwords while changing the password"
                    : $"Wrong current password while '{user.Username}' tried to change the password",
                ModuleName: "Authentication",
                EntityName: nameof(User),
                RecordId: user.Id.ToString(CultureInfo.InvariantCulture)));

            await db.SaveChangesAsync(cancellationToken);
            return AuthErrors.CurrentPasswordIncorrect;
        }

        var problems = PasswordRules.Problems(command.NewPassword, user.Username, settings).ToList();
        if (passwords.Verify(user.PasswordHash!, command.NewPassword) != PasswordCheck.Failed)
        {
            problems.Add("Choose a password you have not been using.");
        }

        if (problems.Count > 0)
        {
            return AuthErrors.PasswordUnacceptable(problems);
        }

        user.SetPassword(passwords.Hash(command.NewPassword), mustChange: false);

        // A changed password signs out everywhere else: whoever may have had the old one must start again.
        var others = await db.UserSessions
            .Where(session => session.UserId == user.Id && session.RevokedAt == null && session.Id != currentUser.SessionId)
            .ToListAsync(cancellationToken);
        others.ForEach(session => session.Revoke(now, SessionRevocationReasons.PasswordChanged));

        activity.Stage(new ActivityRecord(
            ActivityTypes.ChangePassword,
            $"'{user.Username}' changed their password",
            ModuleName: "Authentication",
            EntityName: nameof(User),
            RecordId: user.Id.ToString(CultureInfo.InvariantCulture)));

        await db.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
