using CompanyERP.Contracts;

namespace CompanyERP.Identity.Infrastructure.Security;

/// <summary>The <c>Jwt</c> section as Identity reads it: what to write into tokens, and the keys to sign them with. The private keys are secrets.</summary>
public sealed class JwtSigningOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = JwtDefaults.Issuer;

    public string Audience { get; set; } = JwtDefaults.Audience;

    /// <summary>
    /// ECDSA P-256 private keys in PEM form. The first signs new tokens; any others are retired keys, still published so that tokens they
    /// signed stay valid until they expire. Rotating is adding a new key in front and, after a token lifetime, dropping the oldest.
    /// </summary>
    public List<SigningKeyOptions> SigningKeys { get; set; } = [];
}

public sealed class SigningKeyOptions
{
    public string? PrivateKeyPem { get; set; }
}
