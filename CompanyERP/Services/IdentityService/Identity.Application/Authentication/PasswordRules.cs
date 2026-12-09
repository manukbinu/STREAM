using System.Security.Cryptography;
using System.Text;

namespace CompanyERP.Identity.Application.Authentication;

/// <summary>The password policy, and the opaque secrets used for refresh tokens.</summary>
public static class PasswordRules
{
    /// <summary>What is wrong with a proposed password, as messages a person can act on. Empty when it is acceptable.</summary>
    public static IReadOnlyList<string> Problems(string password, string? username, AuthSettings settings)
    {
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(password))
        {
            problems.Add("Enter a password.");
            return problems;
        }

        if (password.Length < settings.MinimumPasswordLength)
        {
            problems.Add($"Use at least {settings.MinimumPasswordLength} characters.");
        }

        if (password.Length > settings.MaximumPasswordLength)
        {
            problems.Add($"Use at most {settings.MaximumPasswordLength} characters.");
        }

        if (username is { Length: > 0 } && string.Equals(password.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("The password must not be the same as the username.");
        }

        return problems;
    }
}

/// <summary>Generating and fingerprinting refresh tokens. A token is 256 random bits; only its SHA-256 is ever stored.</summary>
public static class RefreshTokenSecret
{
    public static string Generate() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>The 64-character lower-case hexadecimal SHA-256 of the token.</summary>
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
