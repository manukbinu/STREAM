using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Users;

/// <summary>
/// Deletes a person, softly: the record stays and can be restored, their username and email address become free, and every session they have ends. Nobody deletes
/// themselves, and the last active System Administrator cannot be deleted.
/// </summary>
public sealed record DeleteUserCommand(long Id) : ICommand<Unit>;

internal sealed class DeleteUserHandler(IIdentityDb db, UserSafeguards safeguards, TimeProvider time) : IHandler<DeleteUserCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteUserCommand command, CancellationToken cancellationToken)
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

        if (await safeguards.IsLastActiveAdministratorAsync(user.Id, cancellationToken))
        {
            return UserErrors.LastAdministrator;
        }

        // The sessions end first, and are let go of: a person cannot be deleted while rows of theirs are being tracked.
        await safeguards.EndSessionsAsync(user.Id, time.GetUtcNow(), SessionRevocationReasons.AdministratorAction, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        safeguards.ForgetSessions();

        db.Users.Remove(user);
        await db.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}

/// <summary>
/// Brings a deleted person back as they were (their roles and companies were never taken away). Refused if somebody has taken their username or email address in the
/// meantime. A person who is not deleted is left as they are.
/// </summary>
public sealed record RestoreUserCommand(long Id) : ICommand<UserDetail>;

internal sealed class RestoreUserHandler(IIdentityDb db, UserSafeguards safeguards, TimeProvider time) : IHandler<RestoreUserCommand, UserDetail>
{
    public async Task<Result<UserDetail>> HandleAsync(RestoreUserCommand command, CancellationToken cancellationToken)
    {
        var loaded = await safeguards.LoadForChangeAsync(command.Id, includeDeleted: true, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var user = loaded.Value;
        if (user.IsDeleted)
        {
            if (await safeguards.IsSignInNameTakenAsync(user.NormalizedUsername, user.Id, cancellationToken))
            {
                return UserErrors.UsernameTaken;
            }

            if (user.NormalizedEmail is { } email && await safeguards.IsSignInNameTakenAsync(email, user.Id, cancellationToken))
            {
                return UserErrors.EmailInUse;
            }

            var restored = user.Restore();
            if (restored.IsFailure)
            {
                return restored.Error;
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
            {
                return DbFailures.IsIndex(exception, "ux_users_normalized_email") ? UserErrors.EmailInUse : UserErrors.UsernameTaken;
            }
        }

        return (await UserReads.DetailAsync(db, time, user.Id, cancellationToken))!;
    }
}
