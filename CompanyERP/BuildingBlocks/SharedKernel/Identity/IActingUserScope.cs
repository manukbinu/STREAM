namespace CompanyERP.SharedKernel.Identity;

/// <summary>
/// Lets a flow that authenticates people itself (signing in, renewing a session from a refresh token) say who it has just established, so
/// that the rows it then writes and the activity it records are attributed to that person and not to the platform. Only code that has
/// itself verified a credential may call it; it lasts for the current request.
/// </summary>
public interface IActingUserScope
{
    void ActAs(long userId, string username);
}
