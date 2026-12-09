using System.Text.RegularExpressions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Roles;

/// <summary>The rules for the fields of a role that creating and editing have in common.</summary>
internal static partial class RoleFieldRules
{
    public const int MaxCodeLength = 50;
    public const int MaxNameLength = 100;
    public const int MaxDescriptionLength = 500;

    public static bool IsCode(string? code) => code is { Length: > 0 and <= MaxCodeLength } && CodePattern().IsMatch(code);

    public static IRuleBuilderOptions<T, string> Name<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Enter a name.")
        .Must(name => name.Trim().Length <= MaxNameLength).WithMessage($"Use at most {MaxNameLength} characters.");

    public static IRuleBuilderOptions<T, string?> Description<T>(this IRuleBuilderInitial<T, string?> rule) => rule
        .Must(description => description is null || description.Trim().Length <= MaxDescriptionLength).WithMessage($"Use at most {MaxDescriptionLength} characters.");

    /// <summary>A blank description is no description.</summary>
    public static string? Clean(string? description) => string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex CodePattern();
}

/// <summary>Creates a role. It starts switched on, holds nobody and grants nothing (what it grants is set in Stage 6).</summary>
public sealed record CreateRoleCommand(string Code, string Name, string? Description) : ICommand<RoleDetail>;

internal sealed class CreateRoleCommandValidator : AbstractValidator<CreateRoleCommand>
{
    public CreateRoleCommandValidator()
    {
        RuleFor(command => command.Code)
            .Must(RoleFieldRules.IsCode)
            .WithMessage($"Use 1 to {RoleFieldRules.MaxCodeLength} lower-case letters, digits or hyphens.");
        RuleFor(command => command.Name).Name();
        RuleFor(command => command.Description).Description();
    }
}

internal sealed class CreateRoleHandler(IIdentityDb db) : IHandler<CreateRoleCommand, RoleDetail>
{
    public async Task<Result<RoleDetail>> HandleAsync(CreateRoleCommand command, CancellationToken cancellationToken)
    {
        if (await db.Roles.AnyAsync(role => role.Code == command.Code, cancellationToken))
        {
            return RoleErrors.CodeTaken;
        }

        var role = Role.Create(command.Code, command.Name.Trim(), RoleFieldRules.Clean(command.Description));
        db.Roles.Add(role);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return RoleErrors.CodeTaken;
        }

        return (await RoleReads.DetailAsync(db, role.Id, cancellationToken))!;
    }
}

/// <summary>Changes a role's name and description. The code never changes. A system role cannot be edited.</summary>
public sealed record UpdateRoleCommand(long Id, string Name, string? Description, long? Version) : ICommand<RoleDetail>;

internal sealed class UpdateRoleCommandValidator : AbstractValidator<UpdateRoleCommand>
{
    public UpdateRoleCommandValidator()
    {
        RuleFor(command => command.Name).Name();
        RuleFor(command => command.Description).Description();
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version the record was read at.");
    }
}

internal sealed class UpdateRoleHandler(IIdentityDb db) : IHandler<UpdateRoleCommand, RoleDetail>
{
    public async Task<Result<RoleDetail>> HandleAsync(UpdateRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        if (role.IsSystem)
        {
            return RoleErrors.SystemImmutable;
        }

        if (!RowVersion.IsCurrent(db, role, command.Version!.Value))
        {
            return RowVersion.Stale;
        }

        var edited = role.Edit(command.Name.Trim(), RoleFieldRules.Clean(command.Description));
        if (edited.IsFailure)
        {
            return edited.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await RoleReads.DetailAsync(db, role.Id, cancellationToken))!;
    }
}

/// <summary>Switches a role on: everyone who holds it gets what it grants again, at once. Safe to repeat. A system role cannot be changed.</summary>
public sealed record ActivateRoleCommand(long Id) : ICommand<RoleDetail>;

internal sealed class ActivateRoleHandler(IIdentityDb db) : IHandler<ActivateRoleCommand, RoleDetail>
{
    public async Task<Result<RoleDetail>> HandleAsync(ActivateRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        var activated = role.Activate();
        if (activated.IsFailure)
        {
            return activated.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await RoleReads.DetailAsync(db, role.Id, cancellationToken))!;
    }
}

/// <summary>Switches a role off: everyone who holds it stops getting what it grants, at once, in every service. Safe to repeat. A system role cannot be changed.</summary>
public sealed record DeactivateRoleCommand(long Id) : ICommand<RoleDetail>;

internal sealed class DeactivateRoleHandler(IIdentityDb db) : IHandler<DeactivateRoleCommand, RoleDetail>
{
    public async Task<Result<RoleDetail>> HandleAsync(DeactivateRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        var deactivated = role.Deactivate();
        if (deactivated.IsFailure)
        {
            return deactivated.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await RoleReads.DetailAsync(db, role.Id, cancellationToken))!;
    }
}

/// <summary>Deletes a role, softly. A role somebody still holds cannot be deleted, and a system role cannot be deleted at all.</summary>
public sealed record DeleteRoleCommand(long Id) : ICommand<Unit>;

internal sealed class DeleteRoleHandler(IIdentityDb db) : IHandler<DeleteRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        if (role.IsSystem)
        {
            return RoleErrors.SystemImmutable;
        }

        var holders = await (
            from assignment in db.UserRoles
            join user in db.Users on assignment.UserId equals user.Id
            where assignment.RoleId == role.Id && !assignment.IsDeleted && !user.IsDeleted
            select assignment.Id).CountAsync(cancellationToken);
        if (holders > 0)
        {
            return RoleErrors.InUse(holders);
        }

        db.Roles.Remove(role);
        await db.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}

/// <summary>Brings a deleted role back. Refused if another role has taken its code in the meantime. A role that is not deleted is left as it is.</summary>
public sealed record RestoreRoleCommand(long Id) : ICommand<RoleDetail>;

internal sealed class RestoreRoleHandler(IIdentityDb db) : IHandler<RestoreRoleCommand, RoleDetail>
{
    public async Task<Result<RoleDetail>> HandleAsync(RestoreRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await db.Roles.IncludeDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        if (role.IsDeleted)
        {
            if (await db.Roles.AnyAsync(other => other.Id != role.Id && other.Code == role.Code, cancellationToken))
            {
                return RoleErrors.CodeTaken;
            }

            var restored = role.Restore();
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
                return RoleErrors.CodeTaken;
            }
        }

        return (await RoleReads.DetailAsync(db, role.Id, cancellationToken))!;
    }
}
