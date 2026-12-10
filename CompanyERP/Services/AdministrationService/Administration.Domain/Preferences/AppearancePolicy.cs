using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Preferences;

/// <summary>
/// What the organization says about one appearance setting: the value everybody starts with (the organization's default, which may be absent) and whether people may change
/// it (a locked setting is the organization's value, whatever anyone chose). One live row per key; a key the organization says nothing about has no row.
/// <para>
/// The platform does not audit it row by row: an administrator saves the whole set in one action, and that is one <c>ModifySettings</c> entry written by the handler, with
/// the old and new values of every setting that changed. (A row of its own for each key would make a save of ten settings ten entries.)
/// </para>
/// </summary>
[NotAudited]
public sealed class AppearancePolicy : AuditableEntity, IHasAuditLabel
{
    private AppearancePolicy()
    {
    }

    /// <summary>The key of the setting (see <see cref="PreferenceKeys"/>). Unique among live rows.</summary>
    public string SettingKey { get; private set; } = string.Empty;

    /// <summary>The organization's value for it, as <see cref="PreferenceRegistry"/> normalised it; null when the organization only locks it (to the application's own default).</summary>
    public string? DefaultValue { get; private set; }

    public bool IsLocked { get; private set; }

    public string AuditLabel => SettingKey;

    public static AppearancePolicy Create(string settingKey, string? defaultValue, bool isLocked) =>
        new() { SettingKey = settingKey, DefaultValue = defaultValue, IsLocked = isLocked };

    /// <summary>Says something else about the setting. Returns false, and changes nothing, when it is what the row already says.</summary>
    public bool Set(string? defaultValue, bool isLocked)
    {
        if (string.Equals(DefaultValue, defaultValue, StringComparison.Ordinal) && IsLocked == isLocked)
        {
            return false;
        }

        DefaultValue = defaultValue;
        IsLocked = isLocked;
        return true;
    }
}
