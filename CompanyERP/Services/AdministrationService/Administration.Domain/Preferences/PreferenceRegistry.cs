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

    public const string AppearanceSecondary = "appearance.secondary";

    public const string AppearanceAccent = "appearance.accent";

    public const string AppearanceBackground = "appearance.background";

    public const string AppearanceText = "appearance.text";

    public const string AppearanceDepth = "appearance.depth";

    public const string TypographyFamily = "typography.family";

    public const string TypographyScale = "typography.scale";

    public const string TypographyWeight = "typography.weight";

    public const string NavbarStyle = "navbar.style";

    public const string NavbarHeight = "navbar.height";

    public const string NavbarPosition = "navbar.position";

    public const string SidebarState = "sidebar.state";

    public const string SidebarPosition = "sidebar.position";

    public const string SidebarStyle = "sidebar.style";

    public const string LayoutContentWidth = "layout.contentWidth";

    public const string LayoutRadius = "layout.radius";

    public const string LayoutCardStyle = "layout.cardStyle";

    public const string LayoutButtonStyle = "layout.buttonStyle";

    public const string LayoutTableStyle = "layout.tableStyle";

    public const string LayoutIconSize = "layout.iconSize";

    public const string LayoutFieldStyle = "layout.fieldStyle";
}

/// <summary>The shape of a preference's value.</summary>
public enum PreferenceKind
{
    /// <summary>One of a fixed list of words, written exactly as listed.</summary>
    Choice = 0,

    /// <summary>A colour written as <c>#</c> and six hexadecimal digits, in either case; kept in lower case.</summary>
    Colour = 1,
}

/// <summary>
/// A colour as the platform writes it: <c>#</c> and six hexadecimal digits. Shared by the preferences, the login page and anything else that stores a colour, so every
/// colour in the database has one spelling. No raw CSS is ever accepted: <c>rgb(...)</c>, names, three-digit forms and alpha are all refused.
/// </summary>
public static class HexColour
{
    /// <summary>What to tell someone whose colour was refused: how to write a valid one.</summary>
    public const string Requirement = "Use a colour written as # and six hexadecimal digits, for example #1a73e8.";

    /// <summary>The colour in lower case if it is acceptable, or null if it is not (including null itself).</summary>
    public static string? Normalize(string? value)
    {
        // Not a regular expression: "$" would let a trailing newline through, and #abc (three digits) is deliberately not a form we accept.
        if (value is not { Length: 7 } || value[0] != '#')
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

/// <summary>One preference the registry knows: its key, the shape of its value, the words it may be, what applies when nobody has said anything, and whether a theme may carry it.</summary>
public sealed class PreferenceDefinition
{
    internal PreferenceDefinition(string key, PreferenceKind kind, IReadOnlyList<string> choices, string? systemDefault, bool inThemes, bool lockable)
    {
        Key = key;
        Kind = kind;
        Choices = choices;
        SystemDefault = systemDefault;
        InThemes = inThemes;
        Lockable = lockable;
    }

    public string Key { get; }

    public PreferenceKind Kind { get; }

    /// <summary>The words a <see cref="PreferenceKind.Choice"/> value may be. Empty for any other kind.</summary>
    public IReadOnlyList<string> Choices { get; }

    /// <summary>
    /// What applies to a setting nobody has set: the application's own look. Null for a colour, which has no value of its own: the built-in colour of the design system
    /// is what shows, and the theme engine knows it.
    /// </summary>
    public string? SystemDefault { get; }

    /// <summary>Whether a custom theme (a named bundle of settings) may hold it: the colours, the mode, the depth and the effects level.</summary>
    public bool InThemes { get; }

    /// <summary>
    /// Whether the organization may lock it. The accessibility settings (the text size and the effects level) cannot be: a person must always be able to choose what they can read and what
    /// they can bear. The organization can still give them a default, which is only where a person starts. A lock stored for one is ignored.
    /// </summary>
    public bool Lockable { get; }

    /// <summary>What to tell someone whose value was refused: how to write a valid one.</summary>
    public string Requirement => Kind == PreferenceKind.Colour ? HexColour.Requirement : $"Use one of: {string.Join(", ", Choices)}.";

    /// <summary>The value as it is stored if it is acceptable (a colour in lower case), or null if it is not.</summary>
    public string? Normalize(string value) => Kind switch
    {
        PreferenceKind.Colour => HexColour.Normalize(value),
        _ => Choices.Contains(value, StringComparer.Ordinal) ? value : null,
    };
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
/// differ between the endpoint and anything else that stores one (the organization's defaults, a theme). A key that is not here is refused rather than
/// kept: the stored set never holds anything the application does not understand. Nothing here is free text: a colour is six hexadecimal digits, everything
/// else is one word of a list, so no raw CSS, no font name and no address can be stored.
/// </summary>
public static class PreferenceRegistry
{
    /// <summary>The most entries one request may carry: well beyond the keys that exist, so a mistake is told apart from abuse that would need an answer as large.</summary>
    public const int MaxEntries = 100;

    public const string UnknownKey = "This setting does not exist.";

    /// <summary>Said of a theme that holds a setting a theme may not hold (the density, the text size, the layout).</summary>
    public const string NotForThemes = "A theme can hold colours, the mode, the depth and the effects level only.";

    /// <summary>Said of an attempt to lock a setting that cannot be locked (see <see cref="PreferenceDefinition.Lockable"/>).</summary>
    public const string NotLockable = "This is an accessibility setting, so people always keep the choice of it and it cannot be locked. You can still set a default for it.";

    private static readonly Dictionary<string, PreferenceDefinition> ByKey = Build();

    /// <summary>Every preference, in key order.</summary>
    public static IReadOnlyList<PreferenceDefinition> Definitions { get; } = [.. ByKey.Values.OrderBy(definition => definition.Key, StringComparer.Ordinal)];

    /// <summary>The settings that have a value of their own when nobody has chosen, key to value, in key order. A colour has none.</summary>
    public static IReadOnlyDictionary<string, string> SystemDefaults { get; } =
        new SortedDictionary<string, string>(
            ByKey.Values.Where(definition => definition.SystemDefault is not null).ToDictionary(definition => definition.Key, definition => definition.SystemDefault!, StringComparer.Ordinal),
            StringComparer.Ordinal);

    public static bool TryGet(string key, [NotNullWhen(true)] out PreferenceDefinition? definition) => ByKey.TryGetValue(key, out definition);

    /// <summary>
    /// Judges a whole submitted set, every entry on its own. A key the registry does not know is refused, whatever its value; a value of JSON
    /// <c>null</c> on a known key means "no explicit value" and is dropped; any other value must be text of the shape the key asks for.
    /// </summary>
    public static PreferenceCheck Check(IReadOnlyDictionary<string, JsonElement?> submitted) => Check(submitted, themeOnly: false);

    /// <summary>
    /// Judges the settings of a theme: the same rules as <see cref="Check(IReadOnlyDictionary{string, JsonElement?})"/>, and a key that exists but that a theme may not hold
    /// (see <see cref="PreferenceDefinition.InThemes"/>) is refused as well.
    /// </summary>
    public static PreferenceCheck CheckTheme(IReadOnlyDictionary<string, JsonElement?> submitted) => Check(submitted, themeOnly: true);

    private static PreferenceCheck Check(IReadOnlyDictionary<string, JsonElement?> submitted, bool themeOnly)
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

            if (themeOnly && !definition.InThemes)
            {
                problems[key] = NotForThemes;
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

    private static Dictionary<string, PreferenceDefinition> Build()
    {
        // The system default of a choice is the look the application has today (the glass bars, raised cards and buttons, inset fields, the system font, the
        // operating system's own light or dark), and the word "default" where the list has one. A colour has none. Only the colours, the mode, the depth and
        // the effects level may be part of a theme.
        PreferenceDefinition[] all =
        [
            Choice(PreferenceKeys.AppearanceMode, "system", themes: true, "light", "dark", "system"),
            Choice(PreferenceKeys.AppearanceDensity, "comfortable", themes: false, "comfortable", "compact"),
            AccessibilityChoice(PreferenceKeys.AppearanceEffects, "full", themes: true, "full", "reduced", "off"),
            Colour(PreferenceKeys.AppearancePrimary),
            Colour(PreferenceKeys.AppearanceSecondary),
            Colour(PreferenceKeys.AppearanceAccent),
            Colour(PreferenceKeys.AppearanceBackground),
            Colour(PreferenceKeys.AppearanceText),
            Choice(PreferenceKeys.AppearanceDepth, "default", themes: true, "subtle", "default", "strong"),
            Choice(PreferenceKeys.TypographyFamily, "system", themes: false, "system", "inter", "source-sans-3", "noto-sans", "open-sans", "nunito-sans"),
            AccessibilityChoice(PreferenceKeys.TypographyScale, "default", themes: false, "small", "default", "large", "larger"),
            Choice(PreferenceKeys.TypographyWeight, "regular", themes: false, "regular", "medium"),
            Choice(PreferenceKeys.NavbarStyle, "glass", themes: false, "glass", "solid"),
            Choice(PreferenceKeys.NavbarHeight, "default", themes: false, "compact", "default", "tall"),
            Choice(PreferenceKeys.NavbarPosition, "fixed", themes: false, "fixed", "scrolling"),
            Choice(PreferenceKeys.SidebarState, "expanded", themes: false, "expanded", "collapsed", "overlay"),
            Choice(PreferenceKeys.SidebarPosition, "start", themes: false, "start", "end"),
            Choice(PreferenceKeys.SidebarStyle, "glass", themes: false, "glass", "solid"),
            Choice(PreferenceKeys.LayoutContentWidth, "default", themes: false, "narrow", "default", "wide", "full"),
            Choice(PreferenceKeys.LayoutRadius, "default", themes: false, "sharp", "default", "round"),
            Choice(PreferenceKeys.LayoutCardStyle, "raised", themes: false, "raised", "flat"),
            Choice(PreferenceKeys.LayoutButtonStyle, "raised", themes: false, "raised", "flat"),
            Choice(PreferenceKeys.LayoutTableStyle, "plain", themes: false, "plain", "striped"),
            Choice(PreferenceKeys.LayoutIconSize, "default", themes: false, "small", "default", "large"),
            Choice(PreferenceKeys.LayoutFieldStyle, "inset", themes: false, "inset", "outlined"),
        ];

        return all.ToDictionary(definition => definition.Key, StringComparer.Ordinal);
    }

    private static PreferenceDefinition Choice(string key, string systemDefault, bool themes, params string[] choices) => Choice(key, systemDefault, themes, lockable: true, choices);

    /// <summary>A choice the organization may give a default and may not lock: the text size and the effects level. A person always keeps the choice of what they can read and bear.</summary>
    private static PreferenceDefinition AccessibilityChoice(string key, string systemDefault, bool themes, params string[] choices) => Choice(key, systemDefault, themes, lockable: false, choices);

    private static PreferenceDefinition Choice(string key, string systemDefault, bool themes, bool lockable, string[] choices)
    {
        if (!choices.Contains(systemDefault, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"The system default of {key} is not one of its choices.");
        }

        return new PreferenceDefinition(key, PreferenceKind.Choice, choices, systemDefault, themes, lockable);
    }

    // Every colour a person can set may be part of a theme, and may be locked.
    private static PreferenceDefinition Colour(string key) => new(key, PreferenceKind.Colour, [], systemDefault: null, inThemes: true, lockable: true);
}
