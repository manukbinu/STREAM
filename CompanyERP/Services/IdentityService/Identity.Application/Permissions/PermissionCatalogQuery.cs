using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Navigation;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>An action the permission screens offer.</summary>
public sealed record ActionView(string Code, string Name);

/// <summary>
/// One node of the catalog as the permission matrix shows it.
/// </summary>
/// <param name="Type"><c>module</c>, <c>section</c>, <c>menu</c> or <c>page</c>.</param>
/// <param name="ParentCode">The node above it; null for a module.</param>
/// <param name="IsActive">The node, and every node above it, is switched on: a grant on it can have an effect.</param>
/// <param name="Actions">The actions that mean something on the node: those of the pages beneath it (a page's own), and the built-in <c>all</c>, which is always offered.</param>
public sealed record CatalogNodeView(string Code, string Name, string Type, string? ParentCode, bool IsActive, IReadOnlyList<string> Actions);

/// <summary>The permission catalog the matrix of roles and of a person's rules is built from: the actions to offer and the tree of nodes, in the order of the menu.</summary>
public sealed record PermissionCatalog(IReadOnlyList<ActionView> Actions, IReadOnlyList<CatalogNodeView> Nodes);

/// <summary>Turns the catalog into what the screens are given. A pure function of the catalog, so what is listed and in which order is tested without a database.</summary>
public static class PermissionCatalogBuilder
{
    /// <param name="includeInactive">Also list the nodes that are switched off (marked so), and the actions of permissions that are switched off.</param>
    public static PermissionCatalog Build(PermissionCatalogIndex catalog, bool includeInactive)
    {
        var nodes = catalog.NodesInMenuOrder
            .Where(node => includeInactive || catalog.IsLive(node.Id))
            .Select(node => new CatalogNodeView(
                node.Code,
                node.Name,
                TypeOf(node.Type),
                node.ParentId is { } parent ? catalog.Find(parent)?.Code : null,
                catalog.IsLive(node.Id),
                [.. (includeInactive ? catalog.EveryActionOn(node.Id) : catalog.ActionsOn(node.Id)).OrderBy(catalog.OrderOf).ThenBy(code => code, StringComparer.Ordinal)]))
            .ToList();

        // Only the actions that some node offers (a column nobody can tick is no use), in the order the catalog gives them; "all" is always among them.
        var offered = nodes.SelectMany(node => node.Actions).ToHashSet(StringComparer.Ordinal);
        offered.Add(ActionCodes.All);
        var actions = catalog.Actions.Where(action => offered.Contains(action.Code)).Select(action => new ActionView(action.Code, action.Name)).ToList();

        return new PermissionCatalog(actions, nodes);
    }

    private static string TypeOf(NodeType type) => type switch
    {
        NodeType.Module => NavigationKinds.Module,
        NodeType.Section => NavigationKinds.Section,
        NodeType.Menu => NavigationKinds.Menu,
        _ => NavigationKinds.Page,
    };
}

/// <summary>The catalog of permissions. For whoever manages roles' permissions or a person's access: anybody else is refused.</summary>
public sealed record GetPermissionCatalogQuery(bool IncludeInactive) : IQuery<PermissionCatalog>;

internal sealed class GetPermissionCatalogHandler(IIdentityDb db, ICallerSecurity caller) : IHandler<GetPermissionCatalogQuery, PermissionCatalog>
{
    public async Task<Result<PermissionCatalog>> HandleAsync(GetPermissionCatalogQuery request, CancellationToken cancellationToken)
    {
        if (!caller.Allows(PermissionCodes.Administration.Basic.Roles.Permissions.View) && !caller.Allows(PermissionCodes.Administration.Basic.Users.Access.View))
        {
            return PermissionErrors.Denied;
        }

        return PermissionCatalogBuilder.Build(await PermissionReads.CatalogAsync(db, cancellationToken), request.IncludeInactive);
    }
}

internal static class PermissionErrors
{
    /// <summary>The same answer the access rule of an endpoint gives (the code is the platform's own).</summary>
    public static Error Denied { get; } = Error.Forbidden("auth.permission_denied", "You do not have permission to do this.");

    public static Error RuleNotFound { get; } = Error.NotFound("permissions.rule_not_found", "This person has no such permission rule.");
}
