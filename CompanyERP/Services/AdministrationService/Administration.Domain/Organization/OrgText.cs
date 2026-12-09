using System.Globalization;
using System.Net.Mail;

namespace CompanyERP.Administration.Domain.Organization;

/// <summary>
/// The rules for the text a company or a branch is described with, written once: the limits, the shapes a value may take, and how a value is tidied
/// before it is stored. The entities tidy with these and the validators of the Application layer judge with them, so the two cannot disagree.
/// </summary>
public static class OrgText
{
    public const int MaxCode = 30;
    public const int MaxName = 200;
    public const int MaxLegalName = 200;
    public const int MaxRegistrationNumber = 50;
    public const int MaxTaxNumber = 50;
    public const int MaxEmail = 254;
    public const int MaxPhone = 40;
    public const int MaxWebsite = 200;
    public const int MaxAddressLine = 200;
    public const int MaxCity = 100;
    public const int MaxState = 100;
    public const int MaxPostalCode = 20;
    public const int CountryCodeLength = 2;
    public const int MaxTimeZone = 64;

    /// <summary>What was typed, without the spaces around it; nothing at all (null) when it is blank. A blank value is never stored.</summary>
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>What was typed, without the spaces around it; an empty string when it is missing, so a required value is judged, not crashed on.</summary>
    public static string CleanRequired(string? value) => value?.Trim() ?? string.Empty;

    /// <summary>A country code is kept in capitals, whatever case it was typed in. Blank is no code.</summary>
    public static string? CleanCountryCode(string? value) => Clean(value)?.ToUpperInvariant();

    /// <summary>
    /// The form of a code used for lookups and uniqueness: trimmed and upper-cased, so "abc" and "ABC" are one code. The code itself is stored
    /// as typed. (Codes are ASCII, so the culture cannot change the answer.)
    /// </summary>
    public static string NormalizeCode(string code) => code.Trim().ToUpper(CultureInfo.InvariantCulture);

    /// <summary>A code is 1 to <see cref="MaxCode"/> letters, digits, hyphens or underscores. The value is judged as stored, without the spaces around it.</summary>
    public static bool IsCode(string? value)
    {
        var code = CleanRequired(value);
        return code.Length is >= 1 and <= MaxCode && code.All(character => character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_');
    }

    /// <summary>
    /// An email is one plain address ("ada@example.com"): no display name, no spaces, no more than <see cref="MaxEmail"/> characters. Whether the mailbox
    /// exists is not something a form can know.
    /// </summary>
    public static bool IsEmail(string? value)
    {
        var email = CleanRequired(value);
        return email.Length is >= 3 and <= MaxEmail
            && !email.Any(char.IsWhiteSpace)
            && MailAddress.TryCreate(email, out var parsed)
            && string.Equals(parsed.Address, email, StringComparison.Ordinal);
    }

    /// <summary>A country code is two ASCII letters (ISO 3166-1 alpha-2). Whether the pair is assigned to a country is not judged.</summary>
    public static bool IsCountryCode(string? value) =>
        CleanRequired(value) is { Length: CountryCodeLength } code && code.All(character => character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z'));

    /// <summary>A website is an absolute http or https address with a host.</summary>
    public static bool IsWebsite(string? value) =>
        Uri.TryCreate(CleanRequired(value), UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && uri.Host.Length > 0;

    /// <summary>
    /// A time zone is an IANA identifier the host knows ("Asia/Dubai", "Etc/GMT+5", "UTC"). The shape is checked first, so a value that is
    /// not an identifier (a path, say) never reaches the lookup, which reads the host's time zone files.
    /// </summary>
    public static bool IsTimeZone(string? value)
    {
        var id = CleanRequired(value);
        if (id.Length is 0 or > MaxTimeZone || id[0] == '/' || id[^1] == '/' || id.Contains("//", StringComparison.Ordinal))
        {
            return false;
        }

        if (!id.All(character => character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '-' or '+' or '/'))
        {
            return false;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out _);
    }
}
