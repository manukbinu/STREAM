using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Activity;

namespace CompanyERP.Administration.Application.Settings;

/// <summary>
/// The entries the settings of the organization write in the activity log, built in one place so every one of them has the same shape: module <c>Settings</c>, the section and the
/// entity named after what changed, the id of the record, its name (<c>labels.record</c>), a sentence a person can read and the old and new values. An action is one entry, whatever
/// number of rows it changed. Nothing here ever holds a secret or the content of a file: only the names of settings, their values (words and colours), and what describes an
/// image (its name, type, size and pixels).
/// </summary>
internal static class SettingsActivity
{
    public const string Module = "Settings";

    /// <summary>Where the appearance settings are filed: the organization's defaults and themes, and a person's own preferences and themes.</summary>
    public const string AppearanceSection = "Appearance";

    public const string LoginPageSection = "LoginPage";

    /// <summary>The activity log accepts a description of at most 1000 characters; a sentence that lists many settings stops well short of it.</summary>
    private const int MaxDescription = 900;

    private const int MaxLabel = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="type">One of <see cref="ActivityTypes"/>.</param>
    /// <param name="section">The section of the Settings module.</param>
    /// <param name="entity">What changed: the name of the group of settings or of the record.</param>
    /// <param name="recordId">The id of the record; a name that stays the same for a record that has no row of its own.</param>
    /// <param name="label">The name of the record, as a person knows it.</param>
    /// <param name="description">What happened, in a sentence.</param>
    /// <param name="oldValues">What there was; only what changed.</param>
    /// <param name="newValues">What there is; only what changed.</param>
    public static ActivityRecord Entry(
        string type,
        string section,
        string entity,
        string recordId,
        string label,
        string description,
        object? oldValues,
        object? newValues) => new(
            type,
            Cut(description, MaxDescription),
            Module,
            section,
            entity,
            recordId,
            Element(oldValues),
            Element(newValues),
            Label: Cut(label, MaxLabel));

    /// <summary>A change to the organization's settings: the type every one of them is written as.</summary>
    public static ActivityRecord Modified(string section, string entity, string recordId, string label, string description, object? oldValues, object? newValues) =>
        Entry(ActivityTypes.ModifySettings, section, entity, recordId, label, description, oldValues, newValues);

    private static JsonElement? Element(object? value) => value is null ? null : JsonSerializer.SerializeToElement(value, Json);

    public static string Cut(string text, int maxLength) => text.Length <= maxLength ? text : text[..(maxLength - 1)] + "…";
}
