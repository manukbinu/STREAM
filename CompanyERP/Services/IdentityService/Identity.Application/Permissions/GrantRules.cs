using System.Globalization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Domain.Authorization.Evaluation;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>
/// What a grant covers, and the rule that nobody gives what they do not hold. Pure, and built on the one evaluator: the codes a grant covers are exactly the codes it
/// would allow if somebody held it, so the check that stops an escalation and the permissions that are enforced cannot disagree.
/// </summary>
public static class GrantRules
{
    public const string ExceedsYours = "permissions.exceeds_yours";
    public const string UnknownNode = "permissions.unknown_node";
    public const string InvalidAction = "permissions.invalid_action";

    /// <summary>How many of the missing permissions an answer names; the rest are counted.</summary>
    public const int NamedCodes = 5;

    /// <summary>
    /// The flat permission codes the grants cover, sorted: for each grant, every switched-on permission of every page beneath its node with the action (a node at any
    /// level; a page's own permissions for a page), or with every action for the built-in "all". A grant on a node that is switched off covers nothing, because nothing
    /// beneath it is allowed. This includes pages that are added later, because the answer is worked out from the catalog as it is when asked.
    /// </summary>
    public static IReadOnlyList<string> Covered(PermissionCatalogIndex catalog, IEnumerable<(long NodeId, string ActionCode)> grants) =>
        PermissionEvaluator.Evaluate(catalog.View, [.. grants.Select(grant => new RoleGrantInfo("grant", grant.NodeId, grant.ActionCode))], []).AllowedCodes;

    /// <summary>The codes among <paramref name="codes"/> that <paramref name="holder"/> does not hold. Nobody (no snapshot) holds nothing.</summary>
    public static IReadOnlyList<string> NotHeld(IEnumerable<string> codes, SecuritySnapshot? holder) =>
        [.. codes.Where(code => holder is null || !holder.Allows(code))];

    /// <summary>The refusal that names the permissions the caller would be giving and does not hold, up to <see cref="NamedCodes"/> of them.</summary>
    public static Error Exceeds(IReadOnlyList<string> missing)
    {
        var named = string.Join(", ", missing.Take(NamedCodes));
        var more = missing.Count > NamedCodes ? $" and {(missing.Count - NamedCodes).ToString(CultureInfo.InvariantCulture)} more" : string.Empty;

        return Error.Forbidden(ExceedsYours, $"You cannot give permissions you do not hold yourself: {named}{more}.");
    }
}
