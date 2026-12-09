namespace CompanyERP.Common.Web.Security;

/// <summary>Keys of the per-request items that connect authentication to authorization to the response.</summary>
internal static class SecurityKeys
{
    /// <summary>The caller's <c>SecuritySnapshot</c>, loaded when the access token was validated.</summary>
    public const string SnapshotItem = "erp.security.snapshot";

    /// <summary>Why authentication failed, as a problem code, for the 401 that follows.</summary>
    public const string FailureCodeItem = "erp.security.failure";
}

/// <summary>The problem codes of authentication and authorization failures. The Angular app switches on them.</summary>
public static class AuthProblemCodes
{
    /// <summary>No access token was presented.</summary>
    public const string Unauthenticated = "auth.unauthenticated";

    /// <summary>The access token has expired: the client should renew it with the refresh cookie and retry.</summary>
    public const string TokenExpired = "auth.token_expired";

    /// <summary>The token is malformed, forged, for another audience, or otherwise not one of ours.</summary>
    public const string InvalidToken = "auth.invalid_token";

    /// <summary>The session the token belongs to has been ended (sign-out, password change, theft detected, an administrator).</summary>
    public const string SessionRevoked = "auth.session_revoked";

    public const string AccountInactive = "auth.account_inactive";

    public const string PermissionDenied = "auth.permission_denied";

    /// <summary>A new or reset account may do nothing but change its password.</summary>
    public const string PasswordChangeRequired = "auth.password_change_required";

    /// <summary>The service cannot currently confirm who may do what (Identity is unreachable), so it refuses rather than guess.</summary>
    public const string AuthorizationUnavailable = "auth.authorization_unavailable";
}
