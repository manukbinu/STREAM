using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Themes;

/// <summary>Who a theme belongs to.</summary>
public static class ThemeScopes
{
    /// <summary>A person's own: nobody else reads or changes it.</summary>
    public const string Personal = "personal";

    /// <summary>The organization's: every signed-in person may apply it, and a person who may edit the organization's defaults saves and changes it.</summary>
    public const string Organization = "organization";

    public static bool IsKnown(string? scope) => scope is Personal or Organization;
}

/// <summary>The rules for a theme's name and for how many a person may keep, written once so the validator, the entity and the tests agree.</summary>
public static class ThemeRules
{
    public const int MaxName = 60;

    /// <summary>The most themes one person keeps. The organization's themes are not counted: an administrator publishes as many as they need.</summary>
    public const int MaxPersonalThemes = 20;

    /// <summary>The name as it is stored: without the spaces around it.</summary>
    public static string CleanName(string? name) => OrgText.CleanRequired(name);

    /// <summary>Why a name cannot be used, in words for the person, or null when it can.</summary>
    public static string? NameProblem(string? name)
    {
        var clean = CleanName(name);

        if (clean.Length == 0)
        {
            return "Enter a name for the theme.";
        }

        if (clean.Length > MaxName)
        {
            return $"The name can have at most {MaxName} characters.";
        }

        return clean.Any(char.IsControl) ? "The name can use letters, digits, spaces and punctuation only." : null;
    }

    /// <summary>The form of a name used for uniqueness: "Ocean" and "ocean " are one name.</summary>
    public static string NormalizeName(string name) => CleanName(name).ToUpperInvariant();
}

/// <summary>
/// A named bundle of the look (colours, mode, depth, effects level) that a person saves, applies and deletes, or that an administrator publishes for everybody. Applying one is
/// the screen copying its values into the person's own preferences, so a theme is never what is shown by itself and a lock still wins.
/// <para>
/// The platform does not audit it row by row: its changes are written by the handler as entries of their own (a person's own themes the way their own preferences are, the
/// organization's as <c>ModifySettings</c>), so one action is exactly one entry and the entry says what it is about.
/// </para>
/// </summary>
[NotAudited]
public sealed class Theme : AuditableEntity, IHasAuditLabel
{
    private Theme()
    {
    }

    /// <summary>See <see cref="ThemeScopes"/>. Never changes.</summary>
    public string Scope { get; private set; } = ThemeScopes.Personal;

    /// <summary>
    /// The person a personal theme belongs to: the id of a user of the Identity service, a logical reference only (no key crosses a service boundary). Null for the
    /// organization's themes.
    /// </summary>
    public long? OwnerUserId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>The name in the form used for uniqueness. Derived from <see cref="Name"/>, so it is never news.</summary>
    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>
    /// The settings the theme holds, a JSON object of setting key to value (a <c>jsonb</c> column, as in the person's own preferences). Whoever writes it has already passed the set
    /// through <c>PreferenceRegistry.CheckTheme</c>, so it holds only known keys a theme may hold, with valid, normalised values.
    /// </summary>
    [RecordedAsJson]
    public string Settings { get; private set; } = "{}";

    public string AuditLabel => Name;

    public bool IsPersonal => Scope == ThemeScopes.Personal;

    public static Theme CreatePersonal(long ownerUserId, string name, string settings) => new()
    {
        Scope = ThemeScopes.Personal,
        OwnerUserId = ownerUserId,
        Name = ThemeRules.CleanName(name),
        NormalizedName = ThemeRules.NormalizeName(name),
        Settings = settings,
    };

    public static Theme CreateOrganization(string name, string settings) => new()
    {
        Scope = ThemeScopes.Organization,
        OwnerUserId = null,
        Name = ThemeRules.CleanName(name),
        NormalizedName = ThemeRules.NormalizeName(name),
        Settings = settings,
    };

    /// <summary>Saves the form over the theme: its name and its settings. Who it belongs to never changes.</summary>
    public void Update(string name, string settings)
    {
        Name = ThemeRules.CleanName(name);
        NormalizedName = ThemeRules.NormalizeName(name);
        Settings = settings;
    }
}
