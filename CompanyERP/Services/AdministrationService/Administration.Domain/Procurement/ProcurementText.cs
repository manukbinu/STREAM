using System.Text;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// The text of the procurement masters, tidied and compared one way everywhere: by the entities when they keep a name, an alias or a customer's material number,
/// and by the readers of a customer's RFQ when they look one up, so that what is typed and what is found cannot disagree.
/// </summary>
public static class ProcurementText
{
    public const int MaxAliases = 20;
    public const int MaxAlias = 100;

    /// <summary>What was typed, without the spaces around it and with each run of white space as one space; nothing (null) when it is blank.</summary>
    public static string? Tidy(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = new StringBuilder(value.Length);
        var space = false;
        foreach (var character in value.Trim())
        {
            if (char.IsWhiteSpace(character))
            {
                space = true;
                continue;
            }

            if (space)
            {
                text.Append(' ');
                space = false;
            }

            text.Append(character);
        }

        return text.ToString();
    }

    /// <summary>What was typed, tidied; an empty string when it is missing, so a required value is judged, not crashed on.</summary>
    public static string TidyRequired(string? value) => Tidy(value) ?? string.Empty;

    /// <summary>The form a text is kept apart and looked up by: tidied and upper-cased, so "Pieces", "PIECES" and " pieces " are one.</summary>
    public static string Normalize(string? value) => TidyRequired(value).ToUpperInvariant();

    /// <summary>
    /// The other names a person typed, tidied, without blanks and without a name given twice (whatever its case). A name that is the entry's own is dropped by the caller:
    /// only it knows what its own names are.
    /// </summary>
    public static IReadOnlyList<string> TidyAliases(IEnumerable<string?>? aliases)
    {
        var kept = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var alias in aliases ?? [])
        {
            if (Tidy(alias) is { } tidy && seen.Add(Normalize(tidy)))
            {
                kept.Add(tidy);
            }
        }

        return kept;
    }
}
