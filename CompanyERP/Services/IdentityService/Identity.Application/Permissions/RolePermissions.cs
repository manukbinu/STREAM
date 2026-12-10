using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>One grant of a role: an action on a node, both by code. The action may be <c>all</c>.</summary>
public sealed record GrantView(string Node, string Action);

/// <summary>
/// What a role grants, and the version of the role it was read at.
/// </summary>
/// <param name="Version">The role's row version: the save sends it back and is refused if the role has changed since.</param>
/// <param name="System">The platform's own role: what it grants cannot be changed.</param>
/// <param name="Grants">The grants the screen can manage, in the order of the menu: a grant on a node that is switched off, or for an action the node no longer offers, is not listed.</param>
/// <param name="ExceedsYours">The role grants something the caller does not hold, so they may look at it and a save of it would be refused (403 <c>role.exceeds_your_permissions</c>).</param>
public sealed record RolePermissions(long Version, bool System, IReadOnlyList<GrantView> Grants, bool ExceedsYours = false);

internal static class RolePermissionReads
{
    public static IReadOnlyList<GrantView> Views(IEnumerable<ResolvedGrant> grants) => [.. grants.Select(grant => new GrantView(grant.NodeCode, grant.ActionCode))];

    /// <summary>The grants a role has as they are stored, with their rows (tracked, so a save can take them away).</summary>
    public static async Task<List<(RoleGrant Row, StoredGrant Grant)>> StoredAsync(IIdentityDb db, long roleId, CancellationToken cancellationToken)
    {
        var rows = await (
            from grant in db.RoleGrants
            join action in db.PermissionActions on grant.ActionId equals action.Id
            where grant.RoleId == roleId
            select new { Row = grant, ActionCode = action.Code }).ToListAsync(cancellationToken);

        return [.. rows.Select(row => (row.Row, new StoredGrant(row.Row.NodeId, row.ActionCode)))];
    }
}

/// <summary>
/// What a role grants. A role that was deleted can still be looked at (as its record can), so it can be seen before it is restored. Nobody gets a role's grants in the
/// answer that they could not see in the catalog: the grants are codes of nodes and actions, nothing more.
/// </summary>
public sealed record GetRolePermissionsQuery(long RoleId) : IQuery<RolePermissions>;

internal sealed class GetRolePermissionsHandler(IIdentityDb db, ICallerSecurity caller) : IHandler<GetRolePermissionsQuery, RolePermissions>
{
    public async Task<Result<RolePermissions>> HandleAsync(GetRolePermissionsQuery request, CancellationToken cancellationToken)
    {
        var role = await db.Roles.IncludeDeleted().AsNoTracking()
            .Where(candidate => candidate.Id == request.RoleId)
            .Select(candidate => new { candidate.IsSystem, Version = EF.Property<uint>(candidate, RowVersion.Property) })
            .FirstOrDefaultAsync(cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        var catalog = await PermissionReads.CatalogAsync(db, cancellationToken);
        var stored = await RolePermissionReads.StoredAsync(db, request.RoleId, cancellationToken);

        var grants = stored.Select(entry => entry.Grant).ToList();
        return new RolePermissions(
            role.Version,
            role.IsSystem,
            RolePermissionReads.Views(RolePermissionPlanner.Manageable(catalog, grants)),
            RolePermissionPlanner.GrantsMoreThanHeld(catalog, grants, caller.Snapshot));
    }
}

/// <summary>
/// Replaces what a role grants, in one transaction, and answers with it as it now is. The request is the whole list: what it leaves out is taken away.
///
/// <list type="bullet">
/// <item><b>The version.</b> <paramref name="Version"/> is the one the role was read at. If the role has changed since, the save is refused (409 <c>conflict.stale_record</c>)
/// and nothing is written. A save that changes something writes the role's own record too, so every change moves the version; a save that changes nothing writes nothing.</item>
/// <item><b>What may be saved</b> is <see cref="RolePermissionPlanner"/>'s: a grant must be in the catalog, and nobody gives what they do not hold or edits a role that
/// grants more than they hold. The System Administrator role cannot be changed at all (409 <c>role.system_immutable</c>).</item>
/// <item><b>The record.</b> Each grant added is one <c>GrantPermission</c> entry and each grant taken away one <c>RevokePermission</c> entry against the role, with the
/// grant before and after; a save that changes nothing leaves none.</item>
/// </list>
/// </summary>
/// <param name="Grants">Every grant the role is to have. Null (not sent) is refused: it would take them all away.</param>
public sealed record SaveRolePermissionsCommand(long RoleId, long? Version, IReadOnlyList<GrantItem>? Grants) : ICommand<RolePermissions>;

internal sealed class SaveRolePermissionsCommandValidator : AbstractValidator<SaveRolePermissionsCommand>
{
    /// <summary>More grants than a catalog can hold: a request of this size is a mistake or an attack, not a matrix.</summary>
    public const int MaxGrants = 2000;

    public SaveRolePermissionsCommandValidator()
    {
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version the role was read at.");

        RuleFor(command => command.Grants)
            .NotNull().WithMessage("Send the grants the role has, empty if it has none.")
            .Must(grants => grants is null || grants.Count <= MaxGrants).WithMessage($"Send at most {MaxGrants} grants.");

        RuleForEach(command => command.Grants).NotNull().WithMessage("Each grant needs its node and its action.");
    }
}

internal sealed class SaveRolePermissionsHandler(IIdentityDb db, ICallerSecurity caller) : IHandler<SaveRolePermissionsCommand, RolePermissions>
{
    public async Task<Result<RolePermissions>> HandleAsync(SaveRolePermissionsCommand command, CancellationToken cancellationToken)
    {
        // Tracked, so that the version is read from the same place a save checks it.
        var role = await db.Roles.FirstOrDefaultAsync(candidate => candidate.Id == command.RoleId, cancellationToken);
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

        // The database is told the version too: a save that lands between this look and the commit is refused by the row itself.
        db.Entry(role).Property<uint>(RowVersion.Property).OriginalValue = (uint)command.Version.Value;

        var catalog = await PermissionReads.CatalogAsync(db, cancellationToken);
        var stored = await RolePermissionReads.StoredAsync(db, role.Id, cancellationToken);

        var planned = RolePermissionPlanner.Plan(catalog, [.. stored.Select(entry => entry.Grant)], command.Grants ?? [], caller.Snapshot);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        if (plan.IsEmpty)
        {
            return new RolePermissions(RowVersion.Of(db, role), role.IsSystem, RolePermissionReads.Views(RolePermissionPlanner.Manageable(catalog, stored.Select(entry => entry.Grant))));
        }

        var actionIds = await db.PermissionActions.AsNoTracking().ToDictionaryAsync(action => action.Code, action => action.Id, StringComparer.Ordinal, cancellationToken);
        var actionNames = catalog.Actions.ToDictionary(action => action.Code, action => action.Name, StringComparer.Ordinal);

        foreach (var grant in plan.ToRemove)
        {
            db.RoleGrants.Remove(stored.First(entry => entry.Row.NodeId == grant.NodeId && entry.Grant.ActionCode == grant.ActionCode).Row);
            Record(role, catalog, actionNames, grant, granted: false);
        }

        foreach (var grant in plan.ToAdd)
        {
            db.RoleGrants.Add(RoleGrant.Create(role.Id, grant.NodeId, actionIds[grant.ActionCode]));
            Record(role, catalog, actionNames, grant, granted: true);
        }

        // Whatever changed, the role's own record is written: that is what moves its version, so a page read before this save cannot be saved over it.
        db.Entry(role).Property(candidate => candidate.Description).IsModified = true;

        await db.SaveChangesAsync(cancellationToken);
        return new RolePermissions(RowVersion.Of(db, role), role.IsSystem, RolePermissionReads.Views(plan.After));
    }

    /// <summary>One entry in the activity log for one grant: given or taken away, with the grant before and after.</summary>
    private static void Record(Role role, PermissionCatalogIndex catalog, IReadOnlyDictionary<string, string> actionNames, ResolvedGrant grant, bool granted)
    {
        var node = catalog.Find(grant.NodeId);
        var nodeName = node?.Name ?? grant.NodeCode;
        var actionName = actionNames.GetValueOrDefault(grant.ActionCode, grant.ActionCode);

        object State(string effect) => new { node = grant.NodeCode, action = grant.ActionCode, effect };

        role.RecordGrantChange(
            granted ? RoleActivities.GrantPermission : RoleActivities.RevokePermission,
            granted
                ? $"Granted '{actionName}' on '{nodeName}' ({grant.NodeCode}) to role '{role.Name}'"
                : $"Took '{actionName}' on '{nodeName}' ({grant.NodeCode}) away from role '{role.Name}'",
            State(granted ? GrantEffects.None : GrantEffects.Grant),
            State(granted ? GrantEffects.Grant : GrantEffects.None),
            new { nodeName, actionName });
    }
}

/// <summary>How a permission is written in the activity log: given, forbidden, or not mentioned at all.</summary>
internal static class GrantEffects
{
    public const string None = "none";
    public const string Grant = "grant";
    public const string Deny = "deny";
}
