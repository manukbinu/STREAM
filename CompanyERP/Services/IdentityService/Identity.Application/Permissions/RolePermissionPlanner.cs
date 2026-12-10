using System.Globalization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>One grant as a request names it: an action on a node, both by code.</summary>
public sealed record GrantItem(string? Node, string? Action);

/// <summary>A grant of the role as it is stored.</summary>
public sealed record StoredGrant(long NodeId, string ActionCode);

/// <summary>A grant that exists in the catalog: its node (by id and code) and its action.</summary>
public sealed record ResolvedGrant(long NodeId, string NodeCode, string ActionCode);

/// <summary>What saving a role's permissions changes: the grants to add and to take away, and the grants the role has afterwards (the ones the screen can manage).</summary>
public sealed record RolePermissionPlan(IReadOnlyList<ResolvedGrant> ToAdd, IReadOnlyList<ResolvedGrant> ToRemove, IReadOnlyList<ResolvedGrant> After)
{
    /// <summary>Nothing would be written: the role was saved as it was.</summary>
    public bool IsEmpty => ToAdd.Count == 0 && ToRemove.Count == 0;
}

/// <summary>
/// Decides what saving a role's permissions does. The save replaces the role's grants in one go, so the request is the whole list; what it may and may not do is
/// decided here, as a pure function of what was read, so every rule is tested without a database:
///
/// <list type="number">
/// <item>Each grant must name a node that is in the catalog and switched on, and an action that means something there (<c>permissions.unknown_node</c>,
/// <c>permissions.invalid_action</c>, 422, with the item's place in the list on the field <c>grants[i]</c>); a grant sent twice is one grant.</item>
/// <item>The caller may not edit a role that already grants more than they hold themselves (<c>role.exceeds_your_permissions</c>, 403): they could not see, let alone
/// manage, all of it.</item>
/// <item>The caller may not give what they do not hold (<c>permissions.exceeds_yours</c>, 403): every permission the grants cover must be one the caller holds, and the
/// answer names up to five of those that are not.</item>
/// </list>
///
/// Only the grants that can still have an effect are the screen's business: a grant on a node that has been switched off, or for an action the node no longer offers,
/// is neither shown nor taken away by a save, so it is still there if the node comes back.
/// </summary>
public static class RolePermissionPlanner
{
    public const string RoleExceedsYourPermissions = "role.exceeds_your_permissions";

    public static Result<RolePermissionPlan> Plan(
        PermissionCatalogIndex catalog,
        IReadOnlyList<StoredGrant> current,
        IReadOnlyList<GrantItem> requested,
        SecuritySnapshot? caller)
    {
        var resolved = Resolve(catalog, requested);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var wanted = resolved.Value;

        if (GrantsMoreThanHeld(catalog, current, caller))
        {
            return Error.Forbidden(
                RoleExceedsYourPermissions,
                "This role grants permissions you do not hold yourself, so you cannot change what it grants.");
        }

        var missing = GrantRules.NotHeld(GrantRules.Covered(catalog, wanted.Select(grant => (grant.NodeId, grant.ActionCode))), caller);
        if (missing.Count > 0)
        {
            return GrantRules.Exceeds(missing);
        }

        var manageable = current
            .Where(grant => catalog.IsValid(grant.NodeId, grant.ActionCode))
            .Select(grant => (grant.NodeId, grant.ActionCode))
            .ToHashSet();
        var requestedKeys = wanted.Select(grant => (grant.NodeId, grant.ActionCode)).ToHashSet();

        var toAdd = wanted.Where(grant => !manageable.Contains((grant.NodeId, grant.ActionCode))).ToList();
        var toRemove = manageable
            .Where(key => !requestedKeys.Contains(key))
            .Select(key => Describe(catalog, key.NodeId, key.ActionCode))
            .OrderBy(grant => catalog.PositionOf(grant.NodeId))
            .ThenBy(grant => catalog.OrderOf(grant.ActionCode))
            .ToList();

        return new RolePermissionPlan(toAdd, toRemove, wanted);
    }

    /// <summary>Whether the role grants something the caller does not hold: they may look at it, and may not change it.</summary>
    public static bool GrantsMoreThanHeld(PermissionCatalogIndex catalog, IEnumerable<StoredGrant> current, SecuritySnapshot? caller) =>
        GrantRules.NotHeld(GrantRules.Covered(catalog, current.Select(grant => (grant.NodeId, grant.ActionCode))), caller).Count > 0;

    /// <summary>The grants a role has that the screen can manage, in the order of the menu: those whose node is switched on and whose action means something there.</summary>
    public static IReadOnlyList<ResolvedGrant> Manageable(PermissionCatalogIndex catalog, IEnumerable<StoredGrant> stored) =>
    [
        .. stored
            .Where(grant => catalog.IsValid(grant.NodeId, grant.ActionCode))
            .Select(grant => Describe(catalog, grant.NodeId, grant.ActionCode))
            .Distinct()
            .OrderBy(grant => catalog.PositionOf(grant.NodeId))
            .ThenBy(grant => catalog.OrderOf(grant.ActionCode)),
    ];

    private static ResolvedGrant Describe(PermissionCatalogIndex catalog, long nodeId, string actionCode) =>
        new(nodeId, catalog.Find(nodeId)?.Code ?? string.Empty, actionCode);

    /// <summary>The requested grants as catalog grants, in the order of the menu with duplicates dropped, or every one that cannot be given and why.</summary>
    private static Result<IReadOnlyList<ResolvedGrant>> Resolve(PermissionCatalogIndex catalog, IReadOnlyList<GrantItem> requested)
    {
        var wanted = new Dictionary<(long, string), ResolvedGrant>();
        var problems = new Dictionary<string, string[]>();
        string? code = null;

        for (var index = 0; index < requested.Count; index++)
        {
            var field = $"grants[{index.ToString(CultureInfo.InvariantCulture)}]";
            var nodeCode = requested[index].Node?.Trim() ?? string.Empty;
            var actionCode = requested[index].Action?.Trim() ?? string.Empty;

            var node = catalog.Find(nodeCode);
            if (node is null || !catalog.IsLive(node.Id))
            {
                code ??= GrantRules.UnknownNode;
                problems[field] = [$"'{nodeCode}' is not a node of the permission catalog, or it is switched off."];
                continue;
            }

            if (!catalog.IsValid(node.Id, actionCode))
            {
                code ??= GrantRules.InvalidAction;
                problems[field] = [$"'{actionCode}' is not an action of '{node.Code}'."];
                continue;
            }

            wanted.TryAdd((node.Id, actionCode), new ResolvedGrant(node.Id, node.Code, actionCode));
        }

        if (code is not null)
        {
            return new Error(code, "One or more of the permissions sent cannot be granted.", ErrorType.BusinessRule, problems);
        }

        return Result.Success<IReadOnlyList<ResolvedGrant>>([
            .. wanted.Values.OrderBy(grant => catalog.PositionOf(grant.NodeId)).ThenBy(grant => catalog.OrderOf(grant.ActionCode)),
        ]);
    }
}
