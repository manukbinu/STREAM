using System.Security.Cryptography;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.Infrastructure.Security;

/// <summary>
/// Password hashing with the framework's hasher (PBKDF2, HMAC-SHA512, a random salt per password, a self-describing format), and nothing else
/// from ASP.NET Core Identity: its stores would not fit the platform's tables. A hash made with fewer iterations than today's is reported as
/// needing an upgrade, which the login does silently once the right password is known.
/// </summary>
internal sealed class PasswordService : IPasswordService
{
    private readonly PasswordHasher<Subject> _hasher;
    private readonly Lazy<string> _decoyHash;

    public PasswordService(AuthSettings settings)
    {
        _hasher = new PasswordHasher<Subject>(Options.Create(new PasswordHasherOptions
        {
            CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
            IterationCount = settings.PasswordHashIterations,
        }));

        _decoyHash = new Lazy<string>(() => Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))));
    }

    public string Hash(string password) => _hasher.HashPassword(Subject.Instance, password);

    public PasswordCheck Verify(string passwordHash, string password)
    {
        try
        {
            return _hasher.VerifyHashedPassword(Subject.Instance, passwordHash, password) switch
            {
                PasswordVerificationResult.Success => PasswordCheck.Verified,
                PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.VerifiedRehashNeeded,
                _ => PasswordCheck.Failed,
            };
        }
        catch (FormatException)
        {
            // A stored value that is not a hash at all (damaged, or written by something else) can never match; it must not turn the
            // account's every sign-in into a server error.
            return PasswordCheck.Failed;
        }
    }

    public void SimulateVerification(string password) => _ = _hasher.VerifyHashedPassword(Subject.Instance, _decoyHash.Value, password);

    // The hasher is generic over the user type but ignores the user; this stands in for one.
    private sealed class Subject
    {
        public static readonly Subject Instance = new();
    }
}
