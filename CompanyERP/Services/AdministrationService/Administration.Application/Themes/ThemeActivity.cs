using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Domain.Themes;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Activity;

namespace CompanyERP.Administration.Application.Themes;

/// <summary>
/// What a change to a theme says in the activity log. A person's own themes are written the way their own preferences are (a creation, an update, a deletion, a restore: their private
/// business, in the shape every record has), and the organization's as <c>ModifySettings</c>, like everything else an administrator changes about the organization. Either way one action is one
/// entry, whose record is the theme's name, and which holds the name and the settings (colours and words, nothing else).
/// </summary>
internal static class ThemeActivity
{
    private const string PersonalEntity = "Theme";

    private const string OrganizationEntity = "OrganizationTheme";

    public static ActivityRecord Created(Theme theme, IReadOnlyDictionary<string, string> values) =>
        Write(theme, ActivityTypes.Create, $"Created Theme '{theme.Name}'", $"Created the organization theme '{theme.Name}'", null, new { name = theme.Name, values });

    public static ActivityRecord Updated(Theme theme, string oldName, IReadOnlyDictionary<string, string> oldValues, IReadOnlyDictionary<string, string> newValues)
    {
        var renamed = !string.Equals(oldName, theme.Name, StringComparison.Ordinal);
        var changedValues = !Preferences.StoredPreferences.AreSame(oldValues, newValues);

        var old = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        var current = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        var changed = new List<string>();

        if (renamed)
        {
            old["name"] = oldName;
            current["name"] = theme.Name;
            changed.Add("name");
        }

        if (changedValues)
        {
            old["values"] = oldValues;
            current["values"] = newValues;
            changed.Add("settings");
        }

        return Write(
            theme,
            ActivityTypes.Update,
            $"Updated Theme '{theme.Name}' ({string.Join(", ", changed)})",
            $"Changed the organization theme '{theme.Name}' ({string.Join(", ", changed)})",
            old,
            current);
    }

    public static ActivityRecord Deleted(Theme theme, IReadOnlyDictionary<string, string> values) =>
        Write(theme, ActivityTypes.Delete, $"Deleted Theme '{theme.Name}'", $"Deleted the organization theme '{theme.Name}'", new { name = theme.Name, values }, null);

    public static ActivityRecord Restored(Theme theme, IReadOnlyDictionary<string, string> values) =>
        Write(theme, ActivityTypes.Restore, $"Restored Theme '{theme.Name}'", $"Restored the organization theme '{theme.Name}'", null, new { name = theme.Name, values });

    private static ActivityRecord Write(Theme theme, string personalType, string personalSentence, string organizationSentence, object? oldValues, object? newValues) =>
        theme.IsPersonal
            ? SettingsActivity.Entry(personalType, SettingsActivity.AppearanceSection, PersonalEntity, Id(theme), theme.Name, personalSentence, oldValues, newValues)
            : SettingsActivity.Modified(SettingsActivity.AppearanceSection, OrganizationEntity, Id(theme), theme.Name, organizationSentence, oldValues, newValues);

    private static string Id(Theme theme) => theme.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
