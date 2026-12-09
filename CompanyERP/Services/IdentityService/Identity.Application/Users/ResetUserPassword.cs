using System.Text;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;
using FluentValidation;

namespace CompanyERP.Identity.Application.Users;

/// <summary>
/// An administrator sets another person's password. The person must choose their own at the next sign-in, a lockout ends, and every session they have ends. Nobody
/// resets their own password this way: that would let anyone holding a stolen sign-in change the password without knowing the current one, which is what changing
/// it from one's own account asks for. The password is only hashed; it is not logged, recorded or returned.
/// </summary>
public sealed record ResetUserPasswordCommand(long Id, string NewPassword) : ICommand<UserDetail>
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id).Append(", NewPassword = ***");
        return true;
    }
}

internal sealed class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
{
    public ResetUserPasswordCommandValidator(AuthSettings settings)
    {
        // The policy's own messages. (Whether it is the person's own username needs the person, so the handler adds that.)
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

internal sealed class ResetUserPasswordHandler(
    IIdentityDb db,
    IPasswordService passwords,
    AuthSettings settings,
    UserSafeguards safeguards,
    TimeProvider time)
    : IHandler<ResetUserPasswordCommand, UserDetail>
{
    public async Task<Result<UserDetail>> HandleAsync(ResetUserPasswordCommand command, CancellationToken cancellationToken)
    {
        var loaded = await safeguards.LoadForChangeAsync(command.Id, includeDeleted: false, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var user = loaded.Value;
        if (safeguards.CheckNotSelf(user.Id) is { } self)
        {
            return self;
        }

        var problems = PasswordRules.Problems(command.NewPassword, user.Username, settings);
        if (problems.Count > 0)
        {
            return AuthErrors.PasswordUnacceptable(problems);
        }

        var reset = user.ResetPassword(passwords.Hash(command.NewPassword));
        if (reset.IsFailure)
        {
            return reset.Error;
        }

        await safeguards.EndSessionsAsync(user.Id, time.GetUtcNow(), SessionRevocationReasons.AdministratorAction, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return (await UserReads.DetailAsync(db, time, user.Id, cancellationToken))!;
    }
}
