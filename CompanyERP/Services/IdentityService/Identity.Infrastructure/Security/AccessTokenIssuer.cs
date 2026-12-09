using System.Globalization;
using CompanyERP.Contracts;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CompanyERP.Identity.Infrastructure.Security;

/// <summary>Creates the JWT access tokens: ES256, type <c>at+jwt</c>, carrying the user id (<c>sub</c>) and session id (<c>sid</c>) and nothing else that matters.</summary>
internal sealed class AccessTokenIssuer(JwtKeyRing keys, AuthSettings settings) : IAccessTokenIssuer
{
    /// <summary>The JWT type header of an access token (RFC 9068). Services accept no other type, so no other kind of token can be passed off as one.</summary>
    public const string TokenType = "at+jwt";

    private readonly JsonWebTokenHandler _handler = new();

    public IssuedAccessToken Issue(long userId, long sessionId, DateTimeOffset now)
    {
        var expires = now + settings.AccessTokenLifetime;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = keys.Issuer,
            Audience = keys.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            TokenType = TokenType,
            SigningCredentials = keys.SigningCredentials,
            Claims = new Dictionary<string, object>
            {
                [JwtDefaults.SubjectClaim] = userId.ToString(CultureInfo.InvariantCulture),
                [JwtDefaults.SessionClaim] = sessionId.ToString(CultureInfo.InvariantCulture),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
            },
        };

        return new IssuedAccessToken(_handler.CreateToken(descriptor), expires);
    }
}
