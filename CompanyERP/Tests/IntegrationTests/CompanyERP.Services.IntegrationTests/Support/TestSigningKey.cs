using System.Security.Cryptography;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>The one signing key of a test run. Made fresh each run, kept in memory, never written anywhere; only Identity signs with it.</summary>
internal static class TestSigningKey
{
    public static string Pem { get; } = Create();

    private static string Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportECPrivateKeyPem();
    }
}
