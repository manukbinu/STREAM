namespace CompanyERP.SharedKernel.Identity;

/// <summary>
/// The caller of the current request, as established by the validated access token. Implemented in the web layer;
/// used by the audit-column interceptor and by activity logging. Never trust values from the request body instead.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>Id of the signed-in user, or null for anonymous and background work.</summary>
    long? UserId { get; }

    string? Username { get; }

    /// <summary>Id of the login session the access token belongs to.</summary>
    long? SessionId { get; }
}
