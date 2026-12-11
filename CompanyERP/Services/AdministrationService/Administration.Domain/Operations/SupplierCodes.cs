using System.Globalization;
using CompanyERP.Administration.Domain.Organization;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>The supplier ID to propose for a new supplier. A proposal only: whoever adds the supplier may type another.</summary>
public static class SupplierCodes
{
    private const int MaxDigits = 18;

    /// <summary>
    /// Follows the pattern of the ID added last that ends in a number (SED-S012: "SED-S", three digits) and goes one past the highest number
    /// that pattern has reached, so that a deleted or skipped number is not used again.
    /// </summary>
    /// <param name="used">Every ID the company has used, deleted ones included, oldest first.</param>
    /// <returns>Null when no ID ends in a number, so there is no pattern to follow.</returns>
    public static string? Next(IReadOnlyList<string> used)
    {
        ArgumentNullException.ThrowIfNull(used);

        var numbered = used.Select(Split).OfType<(string Prefix, long Number, int Width)>().ToList();
        if (numbered.Count == 0)
        {
            return null;
        }

        var (prefix, _, width) = numbered[^1];
        var highest = numbered.Where(code => string.Equals(code.Prefix, prefix, StringComparison.OrdinalIgnoreCase)).Max(code => code.Number);
        var next = prefix + (highest + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');
        return next.Length <= OrgText.MaxCode ? next : null;
    }

    private static (string Prefix, long Number, int Width)? Split(string code)
    {
        var digits = 0;
        while (digits < code.Length && char.IsAsciiDigit(code[code.Length - 1 - digits]))
        {
            digits++;
        }

        return digits is 0 or > MaxDigits
            ? null
            : (code[..^digits], long.Parse(code.AsSpan(code.Length - digits), CultureInfo.InvariantCulture), digits);
    }
}
