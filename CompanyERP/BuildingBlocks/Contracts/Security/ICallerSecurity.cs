namespace CompanyERP.Contracts.Security;

/// <summary>
/// What the signed-in caller of the current request may do and where: their security snapshot, as it was loaded when their access token was validated.
/// A handler that has to compare the caller with someone else (may they give this role? is this company inside their scope?) asks here, never from the request.
/// Implemented in the web layer. It lives in Contracts, the one project every layer may reference, so that application code can ask without knowing about HTTP.
/// </summary>
public interface ICallerSecurity
{
    /// <summary>The caller's snapshot, or null when nobody is signed in (a background job, an anonymous request).</summary>
    SecuritySnapshot? Snapshot { get; }
}

public static class CallerSecurityExtensions
{
    /// <summary>Whether a signed-in caller holds the permission. False for no caller: unknown is not allowed.</summary>
    public static bool Allows(this ICallerSecurity caller, string permission) => caller.Snapshot?.Allows(permission) ?? false;
}
