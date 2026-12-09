using System.Security.Cryptography;
using CompanyERP.Identity.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CompanyERP.Identity.Tests.Security;

internal static class TestKeys
{
    /// <summary>A fresh ES256 private key in PEM form. Nothing here is a real credential; each test run makes its own.</summary>
    public static string NewPem() => ECDsa.Create(ECCurve.NamedCurves.nistP256).ExportECPrivateKeyPem();

    public static JwtKeyRing Ring(params string[] pems) =>
        new(Options.Create(new JwtSigningOptions { SigningKeys = [.. pems.Select(pem => new SigningKeyOptions { PrivateKeyPem = pem })] }));

    /// <summary>What a service builds from the published key set: verification keys with no private part.</summary>
    public static List<SecurityKey> VerificationKeys(JwtKeyRing ring) =>
        [.. ring.PublicKeys.Select(key => (SecurityKey)new JsonWebKey { Kty = key.Kty, Crv = key.Crv, X = key.X, Y = key.Y, Kid = key.Kid, Use = key.Use, Alg = key.Alg })];
}
