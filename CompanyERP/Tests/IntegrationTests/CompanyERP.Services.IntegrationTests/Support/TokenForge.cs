using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using CompanyERP.Contracts;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Makes access tokens the way an attacker, or a bug, might: some signed with the real key but wrong in one respect, some signed by
/// someone else, some not signed at all. Every service must refuse all of them.
/// </summary>
internal static class TokenForge
{
    private static readonly JsonWebTokenHandler Handler = new();

    /// <summary>
    /// The library keeps the objects it signs with in a cache shared by the whole process, under the key id. These keys are disposed straight
    /// after use and several share the real key's id, so nothing is cached: the next token must not be signed with a key that is gone.
    /// </summary>
    private static CryptoProviderFactory NoCache => new() { CacheSignatureProviders = false };

    /// <summary>The key id Identity wrote in a token it issued: a forgery can claim to have been signed by that same key.</summary>
    public static string KeyIdOf(string token) => Handler.ReadJsonWebToken(token).Kid;

    public static long SessionIdOf(string token) =>
        long.Parse(Handler.ReadJsonWebToken(token).GetPayloadValue<string>(JwtDefaults.SessionClaim), CultureInfo.InvariantCulture);

    /// <summary>Signed with Identity's real key, so the signature is good and only the named detail is wrong.</summary>
    public static string WithTheRealKey(
        string keyId,
        long userId,
        long sessionId,
        string issuer = JwtDefaults.Issuer,
        string audience = JwtDefaults.Audience,
        string type = "at+jwt",
        TimeSpan? issuedAgo = null,
        TimeSpan? lifetime = null)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(TestSigningKey.Pem);
        return Create(new ECDsaSecurityKey(key) { KeyId = keyId, CryptoProviderFactory = NoCache }, SecurityAlgorithms.EcdsaSha256, userId, sessionId, issuer, audience, type, issuedAgo, lifetime);
    }

    /// <summary>Everything right, but signed by a key the services have never heard of, claiming to be the real one.</summary>
    public static string SignedByAStranger(string claimedKeyId, long userId, long sessionId)
    {
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Create(new ECDsaSecurityKey(stranger) { KeyId = claimedKeyId, CryptoProviderFactory = NoCache }, SecurityAlgorithms.EcdsaSha256, userId, sessionId);
    }

    /// <summary>
    /// The classic algorithm-confusion attack: an HMAC token whose secret is the (public!) verification key, so anyone can make it.
    /// A verifier that trusts the token's own "alg" would accept it.
    /// </summary>
    public static string HmacKeyedWithThePublicKey(string keyId, long userId, long sessionId)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(TestSigningKey.Pem);
        var publicKey = key.ExportSubjectPublicKeyInfo();
        return Create(new SymmetricSecurityKey(publicKey) { KeyId = keyId, CryptoProviderFactory = NoCache }, SecurityAlgorithms.HmacSha256, userId, sessionId);
    }

    /// <summary>A token that says it needs no signature.</summary>
    public static string Unsigned(long userId, long sessionId)
    {
        var now = TimeProvider.System.GetUtcNow().ToUnixTimeSeconds();
        var header = JsonSerializer.Serialize(new Dictionary<string, object> { ["alg"] = "none", ["typ"] = "at+jwt" });
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["iss"] = JwtDefaults.Issuer,
            ["aud"] = JwtDefaults.Audience,
            ["sub"] = userId.ToString(CultureInfo.InvariantCulture),
            ["sid"] = sessionId.ToString(CultureInfo.InvariantCulture),
            ["jti"] = Guid.NewGuid().ToString("N"),
            ["iat"] = now,
            ["nbf"] = now,
            ["exp"] = now + 600,
        });

        return $"{Base64UrlEncoder.Encode(header)}.{Base64UrlEncoder.Encode(payload)}.";
    }

    private static string Create(
        SecurityKey key,
        string algorithm,
        long userId,
        long sessionId,
        string issuer = JwtDefaults.Issuer,
        string audience = JwtDefaults.Audience,
        string type = "at+jwt",
        TimeSpan? issuedAgo = null,
        TimeSpan? lifetime = null)
    {
        var issued = TimeProvider.System.GetUtcNow().UtcDateTime - (issuedAgo ?? TimeSpan.Zero);

        return Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            TokenType = type,
            IssuedAt = issued,
            NotBefore = issued,
            Expires = issued + (lifetime ?? TimeSpan.FromMinutes(10)),
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtDefaults.SubjectClaim, userId.ToString(CultureInfo.InvariantCulture)),
                new Claim(JwtDefaults.SessionClaim, sessionId.ToString(CultureInfo.InvariantCulture)),
                new Claim("jti", Guid.NewGuid().ToString("N")),
            ]),
            SigningCredentials = new SigningCredentials(key, algorithm),
        });
    }
}
