using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Application.Users;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>One permission given to a person directly, or taken from them: an action on a node, and why.</summary>
/// <param name="Effect"><c>grant</c> or <c>deny</c>.</param>
/// <param name="Reason">Why an administrator did it; always there for a denial, optional for a grant.</param>
public sealed record RuleView(long Id, string Node, string Action, string Effect, string? Reason);

/// <summary>
/// The permissions a person has been given or refused directly, apart from their roles, and the version of the person it was read at (the same number as their access
/// page and their record). Setting or lifting a rule is immediate and does not move it: the rules are not part of the form that version guards.
/// </summary>
public sealed record UserRules(long Version, IReadOnlyList<RuleView> Rules);

internal static class UserRuleReads
{
    public static string EffectOf(PermissionEffect effect) => effect == PermissionEffect.Deny ? GrantEffects.Deny : GrantEffects.Grant;

    public static bool TryParseEffect(string? text, out PermissionEffect effect)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case GrantEffects.Grant:
                effect = PermissionEffect.Grant;
                return true;
            case GrantEffects.Deny:
                effect = PermissionEffect.Deny;
                return true;
            default:
                effect = PermissionEffect.Grant;
                return false;
        }
    }

    /// <summary>The person's rules as the screens list them, in the order of the menu: a rule on a node that has gone from the catalog altogether cannot be named, and is left out.</summary>
    public static async Task<UserRules> ReadAsync(IIdentityDb db, PermissionCatalogIndex catalog, User user, CancellationToken cancellationToken)
    {
        var rules = await PermissionReads.RulesAsync(db, user.Id, cancellationToken);

        return new UserRules(
            RowVersion.Of(db, user),
            [
                .. rules
                    .Where(rule => catalog.Find(rule.NodeId) is not null)
                    .OrderBy(rule => catalog.PositionOf(rule.NodeId))
                    .ThenBy(rule => catalog.OrderOf(rule.ActionCode))
                    .ThenBy(rule => rule.Id)
                    .Select(rule => new RuleView(rule.Id, catalog.Find(rule.NodeId)!.Code, rule.ActionCode, EffectOf(rule.Effect), rule.Reason)),
            ]);
    }

    /// <summary>What the planner is given: the catalog, the caller, and everything about the person that its rules depend on. The administrators are read only when asked.</summary>
    public static async Task<RulePlanInput> PlanInputAsync(
        IIdentityDb db,
        ICallerSecurity caller,
        PermissionCatalogIndex catalog,
        User user,
        bool withAdministrators,
        CancellationToken cancellationToken)
    {
        var held = await PermissionReads.HeldRolesAsync(db, user.Id, cancellationToken);
        var grants = await PermissionReads.GrantsOfActiveRolesAsync(db, held, cancellationToken);
        var rules = await PermissionReads.RulesAsync(db, user.Id, cancellationToken);
        var administrators = withAdministrators ? await PermissionReads.AdministratorsAsync(db, cancellationToken) : [];

        return new RulePlanInput(catalog, caller.Snapshot, user.Id, grants, rules, administrators);
    }

    /// <summary>One entry in the activity log for one rule given, changed or lifted, with the rule before and after.</summary>
    public static void Record(User user, PermissionCatalogIndex catalog, RuleChangePlan plan)
    {
        var node = catalog.Find(plan.Place.NodeId);
        var nodeName = node?.Name ?? plan.Place.NodeCode;
        var actionName = catalog.Actions.FirstOrDefault(action => action.Code == plan.Place.ActionCode)?.Name ?? plan.Place.ActionCode;

        object Describe(RuleState state) => new
        {
            node = plan.Place.NodeCode,
            action = plan.Place.ActionCode,
            effect = state.Effect is { } effect ? EffectOf(effect) : GrantEffects.None,
            reason = state.Reason,
        };

        var what = $"'{actionName}' on '{nodeName}' ({plan.Place.NodeCode}) for '{user.Username}'";
        var description = plan.Kind switch
        {
            RuleChangeKind.Removed => $"Lifted the {(plan.Before.Effect == PermissionEffect.Deny ? "denial" : "grant")} of {what}",
            RuleChangeKind.Changed when plan.Before.Effect == plan.After.Effect => $"Changed the reason of the {(plan.After.Effect == PermissionEffect.Deny ? "denial" : "grant")} of {what}",
            _ => plan.After.Effect == PermissionEffect.Deny ? $"Took away {what}" : $"Granted {what}",
        };

        user.RecordRuleChange(plan.ActivityType, description, Describe(plan.Before), Describe(plan.After), new { nodeName, actionName });
    }
}

/// <summary>The permissions a person has been given or refused directly.</summary>
public sealed record GetUserRulesQuery(long UserId) : IQuery<UserRules>;

internal sealed class GetUserRulesHandler(IIdentityDb db) : IHandler<GetUserRulesQuery, UserRules>
{
    public async Task<Result<UserRules>> HandleAsync(GetUserRulesQuery request, CancellationToken cancellationToken)
    {
        // Tracked, so that the version is read the way a save reads it. The platform's own identity has no permissions of its own: there is nothing to show.
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == request.UserId, cancellationToken);
        if (user is null || user.IsSystem)
        {
            return UserErrors.NotFound;
        }

        return await UserRuleReads.ReadAsync(db, await PermissionReads.CatalogAsync(db, cancellationToken), user, cancellationToken);
    }
}

/// <summary>
/// Gives a person a permission directly, or takes one from them, and answers with their rules as they now are. There is one rule per node and action: setting another
/// replaces it. Immediate (no version): it is a rule, not a form.
///
/// <list type="bullet">
/// <item>A denial needs a reason (1 to 500 characters); a grant's reason is optional.</item>
/// <item>The rules are <see cref="UserRulePlanner"/>'s: the node and action must exist, nobody gives what they do not hold, nobody forbids themselves the means to manage
/// access, and a denial never leaves nobody able to administer. A person outside the caller's scope cannot be changed.</item>
/// <item>Each change is one <c>GrantPermission</c> or <c>RevokePermission</c> entry against the person, with the rule before and after; the same rule again leaves none.</item>
/// </list>
/// </summary>
/// <param name="Effect"><c>grant</c> or <c>deny</c>.</param>
public sealed record SaveUserRuleCommand(long UserId, string? Node, string? Action, string? Effect, string? Reason) : ICommand<UserRules>;

internal sealed class SaveUserRuleCommandValidator : AbstractValidator<SaveUserRuleCommand>
{
    public const int MaxReasonLength = 500;

    public SaveUserRuleCommandValidator()
    {
        RuleFor(command => command.Node).NotEmpty().WithMessage("Choose where the permission applies.");
        RuleFor(command => command.Action).NotEmpty().WithMessage("Choose the action.");
        RuleFor(command => command.Effect).Must(effect => UserRuleReads.TryParseEffect(effect, out _)).WithMessage("The effect is grant or deny.");

        RuleFor(command => command.Reason)
            .Must(reason => !string.IsNullOrWhiteSpace(reason))
            .When(command => UserRuleReads.TryParseEffect(command.Effect, out var effect) && effect == PermissionEffect.Deny)
            .WithMessage("Give the reason for taking this permission away.");

        RuleFor(command => command.Reason)
            .Must(reason => reason is null || reason.Trim().Length <= MaxReasonLength)
            .WithMessage($"Use at most {MaxReasonLength} characters.");
    }
}

internal sealed class SaveUserRuleHandler(IIdentityDb db, UserSafeguards safeguards, ICallerSecurity caller) : IHandler<SaveUserRuleCommand, UserRules>
{
    public async Task<Result<UserRules>> HandleAsync(SaveUserRuleCommand command, CancellationToken cancellationToken)
    {
        var loaded = await safeguards.LoadForChangeAsync(command.UserId, includeDeleted: false, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var user = loaded.Value;
        _ = UserRuleReads.TryParseEffect(command.Effect, out var effect);

        var catalog = await PermissionReads.CatalogAsync(db, cancellationToken);
        var input = await UserRuleReads.PlanInputAsync(db, caller, catalog, user, withAdministrators: effect == PermissionEffect.Deny, cancellationToken);

        var planned = UserRulePlanner.PlanSet(input, command.Node, command.Action, effect, command.Reason);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        if (plan.IsEmpty)
        {
            return await UserRuleReads.ReadAsync(db, catalog, user, cancellationToken);
        }

        if (plan.Kind == RuleChangeKind.Added)
        {
            var actionId = await db.PermissionActions.AsNoTracking().Where(action => action.Code == plan.Place.ActionCode).Select(action => action.Id).SingleAsync(cancellationToken);
            db.UserPermissionRules.Add(UserPermissionRule.Create(user.Id, plan.Place.NodeId, actionId, effect, plan.After.Reason));
        }
        else
        {
            var rule = await db.UserPermissionRules.SingleAsync(candidate => candidate.Id == plan.Existing!.Id, cancellationToken);
            rule.Change(effect, plan.After.Reason);
        }

        UserRuleReads.Record(user, catalog, plan);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            // Somebody else set a rule for the same node and action at the same moment: what was read is no longer how things are.
            return RowVersion.Stale;
        }

        return await UserRuleReads.ReadAsync(db, catalog, user, cancellationToken);
    }
}

/// <summary>Lifts a rule a person was given, and answers with their rules as they now are. Lifting a denial gives back what it took, so the caller must hold that too.</summary>
public sealed record RemoveUserRuleCommand(long UserId, long RuleId) : ICommand<UserRules>;

internal sealed class RemoveUserRuleHandler(IIdentityDb db, UserSafeguards safeguards, ICallerSecurity caller) : IHandler<RemoveUserRuleCommand, UserRules>
{
    public async Task<Result<UserRules>> HandleAsync(RemoveUserRuleCommand command, CancellationToken cancellationToken)
    {
        var loaded = await safeguards.LoadForChangeAsync(command.UserId, includeDeleted: false, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var user = loaded.Value;
        var row = await db.UserPermissionRules.FirstOrDefaultAsync(candidate => candidate.Id == command.RuleId && candidate.UserId == user.Id, cancellationToken);
        if (row is null)
        {
            return PermissionErrors.RuleNotFound;
        }

        var catalog = await PermissionReads.CatalogAsync(db, cancellationToken);
        var input = await UserRuleReads.PlanInputAsync(db, caller, catalog, user, withAdministrators: false, cancellationToken);

        var planned = UserRulePlanner.PlanRemove(input, input.TargetRules.Single(rule => rule.Id == row.Id));
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        db.UserPermissionRules.Remove(row);
        UserRuleReads.Record(user, catalog, planned.Value);

        await db.SaveChangesAsync(cancellationToken);
        return await UserRuleReads.ReadAsync(db, catalog, user, cancellationToken);
    }
}
