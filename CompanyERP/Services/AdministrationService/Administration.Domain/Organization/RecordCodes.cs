using System.Globalization;

namespace CompanyERP.Administration.Domain.Organization;

/// <summary>The ID to propose for a new record that people identify by an ID they can read (a supplier, an item). A proposal only: whoever adds the record may type another.</summary>
public static class RecordCodes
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

    /// <summary>
    /// <see cref="Next"/> for the company's own IDs: when some IDs have letters in them (SED-S012, ITM-00009), only those are followed, so that numbers a customer's list brought in
    /// (a supplier's 91000020, an item's 122010) are never taken for the company's own pattern and "one past the highest" is never an ID a later list might bring. Without such IDs it is
    /// <see cref="Next"/> itself.
    /// </summary>
    public static string? NextOwn(IReadOnlyList<string> used)
    {
        ArgumentNullException.ThrowIfNull(used);

        var lettered = used.Where(code => code.Any(character => !char.IsAsciiDigit(character))).ToList();
        return Next(lettered.Count > 0 ? lettered : used);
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
