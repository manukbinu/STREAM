using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CompanyERP.Identity.Application.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CompanyERP.Identity.Infrastructure.Security;

/// <summary>
/// The signing keys, loaded once. Tokens are signed with ES256 (ECDSA over P-256), an asymmetric algorithm: services check signatures with
/// the public halves, published through <see cref="IJwksProvider"/>, and cannot create a token. Each key's id is its RFC 7638 thumbprint,
/// so ids never need configuring and two keys can never share one.
/// </summary>
internal sealed class JwtKeyRing : IJwksProvider, IDisposable
{
    private const string NistP256Oid = "1.2.840.10045.3.1.7";

    private readonly List<ECDsa> _keys = [];

    public JwtKeyRing(IOptions<JwtSigningOptions> options)
    {
        var settings = options.Value;
        Issuer = settings.Issuer;
        Audience = settings.Audience;

        var pems = settings.SigningKeys.Select(key => key.PrivateKeyPem).Where(pem => !string.IsNullOrWhiteSpace(pem)).ToList();
        if (pems.Count == 0)
        {
            throw new InvalidOperationException(
                "No JWT signing key is configured (Jwt:SigningKeys:0:PrivateKeyPem). In Development run scripts/db/setup-local.sh; elsewhere set the environment variable Jwt__SigningKeys__0__PrivateKeyPem to an ECDSA P-256 private key in PEM form.");
        }

        var publicKeys = new List<PublicJsonWebKey>();
        for (var index = 0; index < pems.Count; index++)
        {
            var key = Load(pems[index]!, index);
            _keys.Add(key);

            var parameters = key.ExportParameters(includePrivateParameters: false);
            var x = Base64UrlEncoder.Encode(parameters.Q.X);
            var y = Base64UrlEncoder.Encode(parameters.Q.Y);
            var keyId = Thumbprint(x, y);

            publicKeys.Add(new PublicJsonWebKey("EC", "P-256", x, y, keyId, "sig", SecurityAlgorithms.EcdsaSha256));

            if (index == 0)
            {
                // The token library normally keeps what it signs with in a cache shared by the whole process, under the key's id. This ring
                // owns its key and disposes it, so nothing may be cached for it: a ring loaded later with the same key (a host restarted in
                // the same process, a test host) would otherwise be handed a signer that points at a key that no longer exists.
                var signingKey = new ECDsaSecurityKey(key) { KeyId = keyId, CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false } };
                SigningCredentials = new SigningCredentials(signingKey, SecurityAlgorithms.EcdsaSha256);
            }
        }

        PublicKeys = publicKeys;
    }

    public string Issuer { get; }

    public string Audience { get; }

    public SigningCredentials SigningCredentials { get; } = null!;

    public IReadOnlyList<PublicJsonWebKey> PublicKeys { get; }

    public void Dispose() => _keys.ForEach(key => key.Dispose());

    private static ECDsa Load(string pem, int index)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(pem);
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            key.Dispose();
            throw new InvalidOperationException($"Jwt:SigningKeys:{index}:PrivateKeyPem is not a valid PEM-encoded EC private key.", exception);
        }

        if (key.ExportParameters(includePrivateParameters: false).Curve.Oid.Value != NistP256Oid)
        {
            key.Dispose();
            throw new InvalidOperationException($"Jwt:SigningKeys:{index}:PrivateKeyPem must be on the P-256 curve (ES256).");
        }

        return key;
    }

    /// <summary>RFC 7638: the SHA-256 of the key's required members, in alphabetical order, with no whitespace.</summary>
    private static string Thumbprint(string x, string y)
    {
        var json = JsonSerializer.Serialize(new SortedDictionary<string, string>(StringComparer.Ordinal) { ["crv"] = "P-256", ["kty"] = "EC", ["x"] = x, ["y"] = y });
        return Base64UrlEncoder.Encode(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }
}
