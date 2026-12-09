namespace CompanyERP.Contracts.Activity;

/// <summary>The well-known activity types. The activity log filters on these exact strings.</summary>
public static class ActivityTypes
{
    public const string Login = "Login";
    public const string Logout = "Logout";
    public const string FailedLogin = "FailedLogin";

    public const string Create = "Create";
    public const string Update = "Update";
    public const string Delete = "Delete";
    public const string Restore = "Restore";

    public const string ChangeUserRole = "ChangeUserRole";
    public const string GrantPermission = "GrantPermission";
    public const string RevokePermission = "RevokePermission";
    public const string ChangeUserStatus = "ChangeUserStatus";
    public const string ChangePassword = "ChangePassword";

    public const string ModifyCompany = "ModifyCompany";
    public const string ModifyBranch = "ModifyBranch";
    public const string ModifyUser = "ModifyUser";
    public const string ModifySettings = "ModifySettings";

    public const string SecurityAlert = "SecurityAlert";
    public const string SystemEvent = "SystemEvent";
}

/// <summary>Where a service's outbox sends events. The name is the key under <c>Outbox:Destinations</c> in configuration.</summary>
public static class OutboxDestinations
{
    public const string Audit = "audit";
}

/// <summary>Internal (service-to-service) routes. They exist only on a service's loopback port and need an API key.</summary>
public static class InternalRoutes
{
    public const string ActivityEvents = "/internal/v1/activity-events";

    /// <summary>Identity's discovery document: where to find the keys that sign access tokens. Every service reads it.</summary>
    public const string OpenIdConfiguration = "/internal/v1/auth/openid-configuration";

    /// <summary>The public halves of Identity's signing keys, as a JSON Web Key Set.</summary>
    public const string Jwks = "/internal/v1/auth/jwks";

    /// <summary>A user's security snapshot: <c>GET {SecuritySnapshots}/{userId}</c>.</summary>
    public const string SecuritySnapshots = "/internal/v1/security/snapshots";

    /// <summary>The change feed: <c>GET {SecurityChanges}?after={cursor}</c>. Without a cursor it only returns the current one.</summary>
    public const string SecurityChanges = "/internal/v1/security/changes";
}
