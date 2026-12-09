namespace CompanyERP.Identity.Application.Abstractions;

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// Creates signed access tokens. A token carries only who (the user id) and which sign-in (the session id): no permissions, no company, so a
/// change in either never has to wait for a token to expire.
/// </summary>
public interface IAccessTokenIssuer
{
    IssuedAccessToken Issue(long userId, long sessionId, DateTimeOffset now);
}
