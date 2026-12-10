using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Users;
using CompanyERP.Identity.Domain.Authorization.Evaluation;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>The words an effective permission's source is written in. They travel to the application as they are written here.</summary>
public static class EffectiveSources
{
    /// <summary>Granted by one or more of the person's roles (possibly on a node above the page).</summary>
    public const string Role = "role";

    /// <summary>Given to the person directly.</summary>
    public const string DirectGrant = "direct-grant";

    /// <summary>Taken from the person directly. Beats everything else.</summary>
    public const string DirectDeny = "direct-deny";

    /// <summary>Nothing grants it.</summary>
    public const string None = "none";
}

/// <summary>
/// What a person may do on one page, and what decides it.
/// </summary>
/// <param name="Page">The page's code.</param>
/// <param name="Action">The action's code (never <c>all</c>: every pair that is really there is listed on its own).</param>
/// <param name="Allowed">Exactly what is enforced: the same decision the person's security snapshot is made from.</param>
/// <param name="Source"><c>role</c>, <c>direct-grant</c>, <c>direct-deny</c> or <c>none</c>.</param>
/// <param name="Via">
/// What decides it, in words: for a role, each role's name, with the node it grants through when that is above the page (<c>Accountant (on administration.basic)</c>);
/// for a direct rule, the node it was written on and the reason (<c>administration.basic.users: left the company</c>); nothing for no source.
/// </param>
public sealed record EffectivePermissionRow(string Page, string Action, bool Allowed, string Source, IReadOnlyList<string> Via);

/// <summary>
/// Turns what the evaluator decided into the rows the effective view shows, one for every permission of the catalog that is switched on. A pure function of the decisions, so
/// what is shown is what is enforced, and the words are tested without a database.
/// </summary>
public static class EffectiveView
{
    public static IReadOnlyList<EffectivePermissionRow> Rows(PermissionCatalogIndex catalog, EffectivePermissions effective, IReadOnlyDictionary<string, string> roleNames)
    {
        var rows = new List<(int Position, int Order, EffectivePermissionRow Row)>(effective.Decisions.Count);

        foreach (var decision in effective.Decisions)
        {
            // A permission that is switched off (itself, or anything above it) is not a pair a person can be given.
            if (decision.Source == DecisionSource.Disabled || catalog.Resolve(decision.Code) is not { } target)
            {
                continue;
            }

            var (page, action) = target;
            rows.Add((catalog.PositionOf(page.Id), catalog.OrderOf(action), new EffectivePermissionRow(page.Code, action, decision.Allowed, SourceOf(decision.Source), Via(decision, page.Code, roleNames))));
        }

        return [.. rows.OrderBy(row => row.Position).ThenBy(row => row.Order).Select(row => row.Row)];
    }

    private static string SourceOf(DecisionSource source) => source switch
    {
        DecisionSource.RoleGrant => EffectiveSources.Role,
        DecisionSource.UserGrant => EffectiveSources.DirectGrant,
        DecisionSource.UserDeny => EffectiveSources.DirectDeny,
        _ => EffectiveSources.None,
    };

    private static IReadOnlyList<string> Via(PermissionDecision decision, string pageCode, IReadOnlyDictionary<string, string> roleNames) => decision.Source switch
    {
        DecisionSource.RoleGrant =>
        [
            .. decision.RoleSources
                .Select(source => (Name: roleNames.GetValueOrDefault(source.RoleCode, source.RoleCode), source.NodeCode))
                .OrderBy(source => source.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(source => source.Name, StringComparer.Ordinal)
                .Select(source => source.NodeCode == pageCode ? source.Name : $"{source.Name} (on {source.NodeCode})"),
        ],
        DecisionSource.UserGrant or DecisionSource.UserDeny =>
        [
            decision.Reason is { Length: > 0 } reason ? $"{decision.SourceNodeCode}: {reason}" : decision.SourceNodeCode ?? string.Empty,
        ],
        _ => [],
    };
}

internal static class EffectiveViewReads
{
    /// <summary>
    /// The person's effective permissions, from the same data and the same evaluator as their security snapshot: their roles that are switched on, those roles' grants and
    /// their own rules. Whether the account may act at all is a separate gate that is not part of this: a person who is switched off still shows what their roles and rules give.
    /// </summary>
    public static async Task<IReadOnlyList<EffectivePermissionRow>> ForAsync(IIdentityDb db, long userId, CancellationToken cancellationToken)
    {
        var catalog = await PermissionReads.CatalogAsync(db, cancellationToken);
        var held = await PermissionReads.HeldRolesAsync(db, userId, cancellationToken);
        var grants = await PermissionReads.GrantsOfActiveRolesAsync(db, held, cancellationToken);
        var rules = await PermissionReads.RulesAsync(db, userId, cancellationToken);

        var effective = PermissionEvaluator.Evaluate(catalog.View, grants, [.. rules.Select(rule => rule.ToInfo())]);
        return EffectiveView.Rows(catalog, effective, held.ToDictionary(role => role.Code, role => role.Name, StringComparer.Ordinal));
    }
}

/// <summary>What a person may do on every page, and what decides it. Anyone's, for those who may view access (the person must exist).</summary>
public sealed record GetUserEffectivePermissionsQuery(long UserId) : IQuery<IReadOnlyList<EffectivePermissionRow>>;

internal sealed class GetUserEffectivePermissionsHandler(IIdentityDb db) : IHandler<GetUserEffectivePermissionsQuery, IReadOnlyList<EffectivePermissionRow>>
{
    public async Task<Result<IReadOnlyList<EffectivePermissionRow>>> HandleAsync(GetUserEffectivePermissionsQuery request, CancellationToken cancellationToken)
    {
        // The platform's own identity has no permissions of its own: there is nothing to show.
        var exists = await db.Users.AsNoTracking().AnyAsync(user => user.Id == request.UserId && !user.IsSystem, cancellationToken);
        return exists
            ? Result.Success(await EffectiveViewReads.ForAsync(db, request.UserId, cancellationToken))
            : UserErrors.NotFound;
    }
}

/// <summary>What the signed-in person may do on every page, and what decides it.</summary>
public sealed record GetMyEffectivePermissionsQuery : IQuery<IReadOnlyList<EffectivePermissionRow>>;

internal sealed class GetMyEffectivePermissionsHandler(IIdentityDb db, ICurrentUser currentUser) : IHandler<GetMyEffectivePermissionsQuery, IReadOnlyList<EffectivePermissionRow>>
{
    public async Task<Result<IReadOnlyList<EffectivePermissionRow>>> HandleAsync(GetMyEffectivePermissionsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        return Result.Success(await EffectiveViewReads.ForAsync(db, userId, cancellationToken));
    }
}
