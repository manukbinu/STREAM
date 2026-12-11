using System.Text;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// An IBAN (ISO 13616): how it is tidied before it is stored and whether it could be a real one. The check digits catch a mistyped or swapped
/// character; the length is judged for the countries listed here, and between 15 and 34 for any other.
/// </summary>
public static class IbanFormat
{
    public const int MaxLength = 34;
    private const int MinLength = 15;

    private static readonly Dictionary<string, int> Lengths = new(StringComparer.Ordinal)
    {
        ["AD"] = 24, ["AE"] = 23, ["AL"] = 28, ["AT"] = 20, ["AZ"] = 28, ["BA"] = 20, ["BE"] = 16, ["BG"] = 22, ["BH"] = 22, ["BR"] = 29,
        ["BY"] = 28, ["CH"] = 21, ["CR"] = 22, ["CY"] = 28, ["CZ"] = 24, ["DE"] = 22, ["DK"] = 18, ["DO"] = 28, ["EE"] = 20, ["EG"] = 29,
        ["ES"] = 24, ["FI"] = 18, ["FO"] = 18, ["FR"] = 27, ["GB"] = 22, ["GE"] = 22, ["GI"] = 23, ["GL"] = 18, ["GR"] = 27, ["GT"] = 28,
        ["HR"] = 21, ["HU"] = 28, ["IE"] = 22, ["IL"] = 23, ["IQ"] = 23, ["IS"] = 26, ["IT"] = 27, ["JO"] = 30, ["KW"] = 30, ["KZ"] = 20,
        ["LB"] = 28, ["LC"] = 32, ["LI"] = 21, ["LT"] = 20, ["LU"] = 20, ["LV"] = 21, ["MC"] = 27, ["MD"] = 24, ["ME"] = 22, ["MK"] = 19,
        ["MR"] = 27, ["MT"] = 31, ["MU"] = 30, ["NL"] = 18, ["NO"] = 15, ["PK"] = 24, ["PL"] = 28, ["PS"] = 29, ["PT"] = 25, ["QA"] = 29,
        ["RO"] = 24, ["RS"] = 22, ["SA"] = 24, ["SC"] = 31, ["SE"] = 24, ["SI"] = 19, ["SK"] = 24, ["SM"] = 27, ["TN"] = 24, ["TR"] = 26,
        ["UA"] = 29, ["VA"] = 22, ["VG"] = 24, ["XK"] = 20,
    };

    /// <summary>Without spaces, in capitals; null when there is nothing.</summary>
    public static string? Normalize(string? value) => BankText.Compact(value);

    /// <summary>Whether a normalized value has the shape, the length and the check digits of an IBAN.</summary>
    public static bool IsValid(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length is < MinLength or > MaxLength
            || !char.IsAsciiLetterUpper(value[0]) || !char.IsAsciiLetterUpper(value[1])
            || !char.IsAsciiDigit(value[2]) || !char.IsAsciiDigit(value[3])
            || !value.All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character)))
        {
            return false;
        }

        if (Lengths.TryGetValue(value[..2], out var length) && value.Length != length)
        {
            return false;
        }

        // The first four characters go to the end, letters count from 10 (A) to 35 (Z), and the whole number must leave 1 when divided by 97.
        var remainder = 0;
        foreach (var character in string.Concat(value.AsSpan(4), value.AsSpan(0, 4)))
        {
            remainder = char.IsAsciiDigit(character)
                ? ((remainder * 10) + (character - '0')) % 97
                : ((remainder * 100) + (character - 'A' + 10)) % 97;
        }

        return remainder == 1;
    }
}

/// <summary>A SWIFT (BIC) code: four letters of the bank, two of the country, two of the place and, optionally, three of the branch.</summary>
public static class SwiftFormat
{
    public const int MaxLength = 11;

    public static string? Normalize(string? value) => BankText.Compact(value);

    /// <summary>Whether a normalized value has the shape of a SWIFT code: 8 or 11 characters.</summary>
    public static bool IsValid(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value.Length is 8 or MaxLength
            && value.Take(6).All(char.IsAsciiLetterUpper)
            && value.Skip(6).All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character));
    }
}

internal static class BankText
{
    /// <summary>People type these numbers in groups, in either case: neither is part of the number.</summary>
    public static string? Compact(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var kept = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (!char.IsWhiteSpace(character))
            {
                kept.Append(char.ToUpperInvariant(character));
            }
        }

        return kept.ToString();
    }
}
