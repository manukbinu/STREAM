using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Users;

/// <summary>Changes a person's name and email address. The username never changes. <paramref name="Version"/> is the one the record was read at.</summary>
public sealed record UpdateUserCommand(long Id, string DisplayName, string? Email, long? Version) : ICommand<UserDetail>;

internal sealed class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserCommandValidator()
    {
        RuleFor(command => command.DisplayName).DisplayName();
        RuleFor(command => command.Email).Email();
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version the record was read at.");
    }
}

internal sealed class UpdateUserHandler(IIdentityDb db, UserSafeguards safeguards, TimeProvider time) : IHandler<UpdateUserCommand, UserDetail>
{
    public async Task<Result<UserDetail>> HandleAsync(UpdateUserCommand command, CancellationToken cancellationToken)
    {
        var loaded = await safeguards.LoadForChangeAsync(command.Id, includeDeleted: false, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var user = loaded.Value;
        if (!RowVersion.IsCurrent(db, user, command.Version!.Value))
        {
            return RowVersion.Stale;
        }

        var email = string.IsNullOrWhiteSpace(command.Email) ? null : command.Email.Trim();
        if (email is not null
            && !string.Equals(User.Normalize(email), user.NormalizedEmail, StringComparison.Ordinal)
            && await safeguards.IsSignInNameTakenAsync(User.Normalize(email), user.Id, cancellationToken))
        {
            return UserErrors.EmailInUse;
        }

        user.ChangeDisplayName(command.DisplayName.Trim());
        user.ChangeEmail(email);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return UserErrors.EmailInUse;
        }

        return (await UserReads.DetailAsync(db, time, user.Id, cancellationToken))!;
    }
}
