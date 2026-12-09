using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace CompanyERP.Administration.Domain.Preferences;

/// <summary>The keys of the preferences a person can set. Every key the application may store is listed here and nowhere else.</summary>
public static class PreferenceKeys
{
    public const string AppearanceMode = "appearance.mode";

    public const string AppearanceDensity = "appearance.density";

    public const string AppearanceEffects = "appearance.effects";

    public const string AppearancePrimary = "appearance.primary";

    public const string TypographyScale = "typography.scale";
}

/// <summary>The shape of a preference's value.</summary>
public enum PreferenceKind
{
    /// <summary>One of a fixed list of words, written exactly as listed.</summary>
    OneOf = 0,

    /// <summary>A colour written as <c>#</c> and six hexadecimal digits, in either case; kept in lower case.</summary>
    HexColour = 1,
}

/// <summary>One preference the registry knows: its key, the shape of its value and, for a choice, the words it may be.</summary>
public sealed class PreferenceDefinition
{
    internal PreferenceDefinition(string key, PreferenceKind kind, IReadOnlyList<string> choices)
    {
        Key = key;
        Kind = kind;
        Choices = choices;
    }

    public string Key { get; }

    public PreferenceKind Kind { get; }

    /// <summary>The words a <see cref="PreferenceKind.OneOf"/> value may be. Empty for any other kind.</summary>
    public IReadOnlyList<string> Choices { get; }

    /// <summary>What to tell someone whose value was refused: how to write a valid one.</summary>
    public string Requirement => Kind == PreferenceKind.HexColour
        ? "Use a colour written as # and six hexadecimal digits, for example #1a73e8."
        : $"Use one of: {string.Join(", ", Choices)}.";

    /// <summary>The value as it is stored if it is acceptable (a colour in lower case), or null if it is not.</summary>
    public string? Normalize(string value) => Kind switch
    {
        PreferenceKind.HexColour => NormalizeColour(value),
        _ => Choices.Contains(value, StringComparer.Ordinal) ? value : null,
    };

    private static string? NormalizeColour(string value)
    {
        // Not a regular expression: "$" would let a trailing newline through, and #abc (three digits) is deliberately not a form we accept.
        if (value.Length != 7 || value[0] != '#')
        {
            return null;
        }

        for (var index = 1; index < value.Length; index++)
        {
            if (!char.IsAsciiHexDigit(value[index]))
            {
                return null;
            }
        }

        return string.Create(value.Length, value, static (span, source) =>
        {
            span[0] = '#';
            for (var index = 1; index < span.Length; index++)
            {
                span[index] = char.ToLowerInvariant(source[index]);
            }
        });
    }
}

/// <summary>What <see cref="PreferenceRegistry.Check"/> found out about a submitted set.</summary>
/// <param name="Accepted">The set to store: every key that is known and has a valid value, the value normalised, in key order. A value of null is not in it.</param>
/// <param name="Problems">One message per key that was refused, under the key as it was sent.</param>
public sealed record PreferenceCheck(IReadOnlyDictionary<string, string> Accepted, IReadOnlyDictionary<string, string> Problems)
{
    public bool IsValid => Problems.Count == 0;
}

/// <summary>
/// The preferences a person can set, and what each may hold. A pure description, so what is accepted is tested without a database and cannot
/// differ between the endpoint and anything else that stores one. A key that is not here is refused rather than kept: the stored set never
/// holds anything the application does not understand.
/// </summary>
public static class PreferenceRegistry
{
    /// <summary>The most entries one request may carry: well beyond the keys that exist, so a mistake is told apart from abuse that would need an answer as large.</summary>
    public const int MaxEntries = 100;

    public const string UnknownKey = "This setting does not exist.";

    private static readonly Dictionary<string, PreferenceDefinition> ByKey = new(StringComparer.Ordinal)
    {
        [PreferenceKeys.AppearanceMode] = Choice(PreferenceKeys.AppearanceMode, "light", "dark", "system"),
        [PreferenceKeys.AppearanceDensity] = Choice(PreferenceKeys.AppearanceDensity, "comfortable", "compact"),
        [PreferenceKeys.AppearanceEffects] = Choice(PreferenceKeys.AppearanceEffects, "full", "reduced", "off"),
        [PreferenceKeys.AppearancePrimary] = new(PreferenceKeys.AppearancePrimary, PreferenceKind.HexColour, []),
        [PreferenceKeys.TypographyScale] = Choice(PreferenceKeys.TypographyScale, "small", "default", "large", "larger"),
    };

    /// <summary>Every preference, in key order.</summary>
    public static IReadOnlyList<PreferenceDefinition> Definitions { get; } = [.. ByKey.Values.OrderBy(definition => definition.Key, StringComparer.Ordinal)];

    public static bool TryGet(string key, [NotNullWhen(true)] out PreferenceDefinition? definition) => ByKey.TryGetValue(key, out definition);

    /// <summary>
    /// Judges a whole submitted set, every entry on its own. A key the registry does not know is refused, whatever its value; a value of JSON
    /// <c>null</c> on a known key means "no explicit value" and is dropped; any other value must be text of the shape the key asks for.
    /// </summary>
    public static PreferenceCheck Check(IReadOnlyDictionary<string, JsonElement?> submitted)
    {
        var accepted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var problems = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var (key, value) in submitted)
        {
            if (!ByKey.TryGetValue(key, out var definition))
            {
                problems[key] = UnknownKey;
                continue;
            }

            if (value is not { } element || element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                continue;
            }

            var normalized = element.ValueKind == JsonValueKind.String ? definition.Normalize(element.GetString()!) : null;
            if (normalized is null)
            {
                problems[key] = definition.Requirement;
            }
            else
            {
                accepted[key] = normalized;
            }
        }

        return new PreferenceCheck(accepted, problems);
    }

    /// <summary>
    /// What is left of a stored set that the registry still stands behind: entries whose key is no longer known, or whose value is no longer
    /// valid (a choice that has been retired), are left out, so what is read back is always something the application can use.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Sanitize(IEnumerable<KeyValuePair<string, string>> stored)
    {
        var kept = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var (key, value) in stored)
        {
            if (ByKey.TryGetValue(key, out var definition) && definition.Normalize(value) is { } normalized)
            {
                kept[key] = normalized;
            }
        }

        return kept;
    }

    private static PreferenceDefinition Choice(string key, params string[] choices) => new(key, PreferenceKind.OneOf, choices);
}
