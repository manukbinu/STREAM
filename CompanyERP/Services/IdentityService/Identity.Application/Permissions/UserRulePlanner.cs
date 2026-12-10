using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Application.Users;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>A direct rule as the activity log and the screens describe it: its effect, or none at all when there is no rule, and the reason given.</summary>
internal sealed record RuleState(PermissionEffect? Effect, string? Reason)
{
    public static RuleState None { get; } = new(null, null);
}

internal enum RuleChangeKind
{
    /// <summary>The person already has exactly this rule: nothing is written.</summary>
    Unchanged = 0,
    Added = 1,
    Changed = 2,
    Removed = 3,
}

/// <summary>What setting or lifting a direct rule does: what is written, and the activity that records it.</summary>
/// <param name="Place">The node and action the rule is about.</param>
/// <param name="Existing">The rule the person had there before, if any.</param>
/// <param name="ActivityType">Granting or revoking, by whether the change gives the person more or less: a denial is a revoke, and lifting one a grant.</param>
internal sealed record RuleChangePlan(RuleChangeKind Kind, ResolvedGrant Place, StoredRule? Existing, RuleState Before, RuleState After, string ActivityType)
{
    public bool IsEmpty => Kind == RuleChangeKind.Unchanged;
}

/// <summary>Everything the rules about a person's direct permissions depend on, read beforehand, so deciding needs no database.</summary>
/// <param name="Caller">The caller's snapshot: what they hold, and who they are.</param>
/// <param name="TargetRoleGrants">What the roles the person holds (the ones that are switched on) grant.</param>
/// <param name="TargetRules">The direct rules the person has now.</param>
/// <param name="Administrators">Everyone who administers the platform, for the rule that somebody always can. Only read when the change takes something away.</param>
internal sealed record RulePlanInput(
    PermissionCatalogIndex Catalog,
    SecuritySnapshot? Caller,
    long TargetUserId,
    IReadOnlyList<RoleGrantInfo> TargetRoleGrants,
    IReadOnlyList<StoredRule> TargetRules,
    IReadOnlyList<AdministratorAccess> Administrators);

/// <summary>
/// Decides what giving a person a permission directly, taking one away, or lifting a rule does, as a pure function of what was read. A rule is an action on a node, for
/// one person, that either allows or forbids; there is one per node and action, so setting another replaces it.
///
/// <list type="number">
/// <item>The node must be in the catalog and switched on, and the action must mean something there (<c>permissions.unknown_node</c> on <c>node</c>,
/// <c>permissions.invalid_action</c> on <c>action</c>, 422).</item>
/// <item>A grant is held to the rule of every grant: the caller must hold everything it covers (<c>permissions.exceeds_yours</c>, 403).</item>
/// <item>Lifting a denial gives the person back what it took, so the caller must hold that too (<c>permissions.exceeds_yours</c>): otherwise somebody forbidden something
/// could lift their own denial and be above the person who forbade them.</item>
/// <item>Nobody forbids themselves the means to manage access: a denial that covers editing a person's access or a role's permissions, on the caller's own account, is
/// refused (<c>permissions.cannot_lock_yourself_out</c>, 409).</item>
/// <item>A denial that would leave nobody able to administer is refused (<c>user.last_administrator</c>, 409), see <see cref="AdministrationGuard"/>.</item>
/// </list>
/// A reason that is the only change (the same effect, another explanation) gives and takes nothing, so none of the rules about giving or taking applies to it.
/// </summary>
internal static class UserRulePlanner
{
    public const string CannotLockYourselfOut = "permissions.cannot_lock_yourself_out";

    /// <summary>What it takes to manage who may do what: editing a person's access, and editing what a role grants.</summary>
    private static readonly string[] AccessManagement =
    [
        PermissionCodes.Administration.Basic.Users.Access.Edit,
        PermissionCodes.Administration.Basic.Roles.Permissions.Edit,
    ];

    /// <summary>A reason as it is kept: trimmed, and none at all if it is blank.</summary>
    public static string? CleanReason(string? reason) => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

    public static Result<RuleChangePlan> PlanSet(RulePlanInput input, string? nodeCode, string? actionCode, PermissionEffect effect, string? reason)
    {
        var catalog = input.Catalog;
        var node = catalog.Find(nodeCode?.Trim() ?? string.Empty);
        if (node is null || !catalog.IsLive(node.Id))
        {
            return new Error(
                GrantRules.UnknownNode,
                "That is not a node of the permission catalog, or it is switched off.",
                ErrorType.BusinessRule,
                FieldErrors.On("node", $"'{nodeCode}' is not a node of the permission catalog, or it is switched off."));
        }

        var action = actionCode?.Trim() ?? string.Empty;
        if (!catalog.IsValid(node.Id, action))
        {
            return new Error(
                GrantRules.InvalidAction,
                "That action does not apply to that node.",
                ErrorType.BusinessRule,
                FieldErrors.On("action", $"'{action}' is not an action of '{node.Code}'."));
        }

        var place = new ResolvedGrant(node.Id, node.Code, action);
        var existing = input.TargetRules.FirstOrDefault(rule => rule.NodeId == node.Id && rule.ActionCode == action);
        var before = existing is null ? RuleState.None : new RuleState(existing.Effect, existing.Reason);
        var after = new RuleState(effect, CleanReason(reason));

        if (before == after)
        {
            return new RuleChangePlan(RuleChangeKind.Unchanged, place, existing, before, after, ActivityTypeOf(before.Effect, effect));
        }

        // Another effect gives or takes something; the same effect with another reason only explains it.
        if (existing?.Effect != effect)
        {
            var refused = effect == PermissionEffect.Deny ? CheckDeny(input, place, existing, after) : CheckGrant(input, place);
            if (refused is not null)
            {
                return refused;
            }
        }

        return new RuleChangePlan(existing is null ? RuleChangeKind.Added : RuleChangeKind.Changed, place, existing, before, after, ActivityTypeOf(before.Effect, effect));
    }

    public static Result<RuleChangePlan> PlanRemove(RulePlanInput input, StoredRule rule)
    {
        var catalog = input.Catalog;
        var place = new ResolvedGrant(rule.NodeId, catalog.Find(rule.NodeId)?.Code ?? string.Empty, rule.ActionCode);

        if (rule.Effect == PermissionEffect.Deny)
        {
            var remaining = input.TargetRules.Where(other => other.Id != rule.Id).Select(other => other.ToInfo()).ToList();
            var now = PermissionEvaluator.Evaluate(catalog.View, input.TargetRoleGrants, [.. input.TargetRules.Select(other => other.ToInfo())]).AllowedCodes;
            var then = PermissionEvaluator.Evaluate(catalog.View, input.TargetRoleGrants, remaining).AllowedCodes;

            var missing = GrantRules.NotHeld(then.Except(now, StringComparer.Ordinal), input.Caller);
            if (missing.Count > 0)
            {
                return GrantRules.Exceeds(missing);
            }
        }

        return new RuleChangePlan(RuleChangeKind.Removed, place, rule, new RuleState(rule.Effect, rule.Reason), RuleState.None, ActivityTypeOf(rule.Effect, null));
    }

    private static Error? CheckGrant(RulePlanInput input, ResolvedGrant place)
    {
        var missing = GrantRules.NotHeld(GrantRules.Covered(input.Catalog, [(place.NodeId, place.ActionCode)]), input.Caller);
        return missing.Count > 0 ? GrantRules.Exceeds(missing) : null;
    }

    private static Error? CheckDeny(RulePlanInput input, ResolvedGrant place, StoredRule? existing, RuleState after)
    {
        var covered = GrantRules.Covered(input.Catalog, [(place.NodeId, place.ActionCode)]);

        if (input.Caller?.UserId == input.TargetUserId && covered.Any(code => AccessManagement.Contains(code, StringComparer.Ordinal)))
        {
            return Error.Conflict(CannotLockYourselfOut, "You cannot take away your own permission to manage access: someone else has to do it.");
        }

        var rulesAfter = input.TargetRules
            .Where(rule => rule.Id != existing?.Id)
            .Select(rule => rule.ToInfo())
            .Append(new UserRuleInfo(place.NodeId, place.ActionCode, PermissionEffect.Deny, after.Reason))
            .ToList();

        return AdministrationGuard.WouldLeaveNobody(input.Catalog, input.Administrators, input.TargetUserId, rulesAfter) ? UserErrors.LastAdministrator : null;
    }

    /// <summary>
    /// Whether the change gives the person more or less than they had: a denial is the least, no rule is in between, and a grant is the most. A change of the reason alone
    /// is of the effect it explains.
    /// </summary>
    internal static string ActivityTypeOf(PermissionEffect? before, PermissionEffect? after)
    {
        var gives = before == after ? after == PermissionEffect.Grant : Rank(after) > Rank(before);
        return gives ? UserActivities.GrantPermission : UserActivities.RevokePermission;
    }

    private static int Rank(PermissionEffect? effect) => effect switch
    {
        PermissionEffect.Deny => 0,
        PermissionEffect.Grant => 2,
        _ => 1,
    };
}
