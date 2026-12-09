using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Users;

/// <summary>Switches a person on. Safe to repeat: someone who is on stays on, and nothing is recorded.</summary>
public sealed record ActivateUserCommand(long Id) : ICommand<UserDetail>;

internal sealed class ActivateUserHandler(IIdentityDb db, UserSafeguards safeguards, TimeProvider time) : IHandler<ActivateUserCommand, UserDetail>
{
    public async Task<Result<UserDetail>> HandleAsync(ActivateUserCommand command, CancellationToken cancellationToken)
    {
        var loaded = await safeguards.LoadForChangeAsync(command.Id, includeDeleted: false, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var activated = loaded.Value.Activate();
        if (activated.IsFailure)
        {
            return activated.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await UserReads.DetailAsync(db, time, command.Id, cancellationToken))!;
    }
}

/// <summary>
/// Switches a person off and ends every session they have, so what they are doing stops within seconds, in every service. Nobody switches off themselves, and the
/// last active System Administrator cannot be switched off. Safe to repeat.
/// </summary>
public sealed record DeactivateUserCommand(long Id) : ICommand<UserDetail>;

internal sealed class DeactivateUserHandler(IIdentityDb db, UserSafeguards safeguards, TimeProvider time) : IHandler<DeactivateUserCommand, UserDetail>
{
    public async Task<Result<UserDetail>> HandleAsync(DeactivateUserCommand command, CancellationToken cancellationToken)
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

        var deactivated = user.Deactivate();
        if (deactivated.IsFailure)
        {
            return deactivated.Error;
        }

        await safeguards.EndSessionsAsync(user.Id, time.GetUtcNow(), SessionRevocationReasons.AccountDeactivated, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return (await UserReads.DetailAsync(db, time, command.Id, cancellationToken))!;
    }
}
