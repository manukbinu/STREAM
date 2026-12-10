using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>One person who administers the platform (they hold the System Administrator role and may act), with what their active roles grant and the rules they have.</summary>
public sealed record AdministratorAccess(long UserId, IReadOnlyList<RoleGrantInfo> RoleGrants, IReadOnlyList<UserRuleInfo> Rules);

/// <summary>
/// The rule that there is always somebody who can administer: a denial given to a person must never leave nobody able to. "Able to administer" is holding every
/// permission of the <c>administration</c> module, which is what the System Administrator role grants and what its holders keep unless a rule of their own takes some of it
/// away. A denial is the only thing that can do that to somebody who holds the role, so it is the only thing checked.
///
/// The question is asked of the whole group, not of the one person: with two administrators, taking something from either is fine while the other still has everything,
/// and the one that would leave nobody is refused, however the two denials come about. If nobody is able to administer already, a change makes nothing worse and is not refused.
/// Pure, built on the one evaluator: it works out what each of them would hold, exactly as the snapshot of each does.
/// </summary>
public static class AdministrationGuard
{
    /// <summary>The permissions a person must hold to count as able to administer: every switched-on permission of the administration module.</summary>
    public static IReadOnlyList<string> RequiredCodes(PermissionCatalogIndex catalog) =>
        catalog.Find(PermissionCodes.Administration.Module) is { } module ? GrantRules.Covered(catalog, [(module.Id, ActionCodes.All)]) : [];

    /// <summary>
    /// Whether the person's rules becoming <paramref name="targetRulesAfter"/> would leave nobody able to administer, when somebody is able to now.
    /// </summary>
    /// <param name="administrators">Everyone who holds the System Administrator role and may act, the person themselves included if they are one of them.</param>
    public static bool WouldLeaveNobody(
        PermissionCatalogIndex catalog,
        IReadOnlyList<AdministratorAccess> administrators,
        long targetUserId,
        IReadOnlyList<UserRuleInfo> targetRulesAfter)
    {
        var required = RequiredCodes(catalog);
        if (required.Count == 0)
        {
            return false;
        }

        bool IsAble(AdministratorAccess administrator, IReadOnlyList<UserRuleInfo> rules)
        {
            var held = PermissionEvaluator.Evaluate(catalog.View, administrator.RoleGrants, rules).AllowedCodes.ToHashSet(StringComparer.Ordinal);
            return required.All(held.Contains);
        }

        if (!administrators.Any(administrator => IsAble(administrator, administrator.Rules)))
        {
            return false;
        }

        return !administrators.Any(administrator => IsAble(administrator, administrator.UserId == targetUserId ? targetRulesAfter : administrator.Rules));
    }
}
