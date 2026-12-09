namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>One public signing key in the JSON Web Key format (RFC 7517). Never contains private material.</summary>
public sealed record PublicJsonWebKey(string Kty, string Crv, string X, string Y, string Kid, string Use, string Alg);

/// <summary>What Identity publishes so that other services can check the signature of an access token without being able to forge one.</summary>
public interface IJwksProvider
{
    string Issuer { get; }

    /// <summary>The active key first, then retired keys that may still have unexpired tokens.</summary>
    IReadOnlyList<PublicJsonWebKey> PublicKeys { get; }
}
