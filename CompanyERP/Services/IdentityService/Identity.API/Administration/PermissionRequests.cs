using CompanyERP.Identity.Application.Permissions;

namespace CompanyERP.Identity.API.Administration;

/// <summary>The body of saving what a role grants: every grant the role is to have (an action on a node, both by code), and the version the role was read at.</summary>
public sealed record SaveRolePermissionsRequest(long? Version, IReadOnlyList<GrantItem>? Grants);

/// <summary>The body of giving a person a role from the role's side.</summary>
public sealed record AddRoleMemberRequest(long? UserId);

/// <summary>The body of giving a person a permission directly, or taking one from them: the node, the action, <c>grant</c> or <c>deny</c>, and why (needed for a denial).</summary>
public sealed record SaveUserRuleRequest(string? Node, string? Action, string? Effect, string? Reason);
