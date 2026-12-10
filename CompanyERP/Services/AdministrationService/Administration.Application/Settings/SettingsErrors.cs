using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Themes;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Settings;

/// <summary>The failures of the settings of the organization, with the stable codes the application switches on.</summary>
internal static class SettingsErrors
{
    /// <summary>A person tried to choose a setting the organization has locked. The field errors name each one, as <c>settings.&lt;key&gt;</c>.</summary>
    public const string LockedCode = "settings.locked";

    public const string LockedMessage = "This setting is set by your organization and cannot be changed.";

    /// <summary>An administrator tried to lock a setting that cannot be locked (the text size and the effects level). The field errors name each one, as <c>settings.&lt;key&gt;</c>.</summary>
    public const string NotLockableCode = "settings.not_lockable";

    public const string NotLockableMessage = "Some of these settings cannot be locked. They are accessibility settings: people always keep the choice of them. You can still set a default for them.";

    public static readonly Error ThemeNotFound = Error.NotFound("theme.not_found", "The theme was not found.");

    /// <summary>The organization's themes are for people who may edit the organization's defaults; everybody may read and apply them.</summary>
    public static readonly Error OrganizationThemeForbidden = Error.Forbidden("auth.permission_denied", "Only a person who may change the organization defaults can change the organization's themes.");

    public static readonly Error ThemeLimitReached = Error.BusinessRule(
        "theme.limit_reached",
        $"You can keep at most {ThemeRules.MaxPersonalThemes} themes of your own. Delete one to save another.");

    public static Error ThemeNameTaken() => CommonErrors.ConflictOnField("theme.name_taken", "name", "You already have a theme with this name. Choose a different one.");

    public static Error OrganizationThemeNameTaken() => CommonErrors.ConflictOnField("theme.name_taken", "name", "The organization already has a theme with this name. Choose a different one.");

    /// <summary>A deleted theme cannot come back while a live one has taken its name; there is no form here to give it another.</summary>
    public static Error RestoreThemeNameTaken(bool personal) => CommonErrors.ConflictOnField(
        "theme.name_taken",
        "name",
        $"{(personal ? "You already have" : "The organization already has")} a theme with this name. Rename or delete that one, then restore this one.");

    /// <summary>A body that is not what the endpoint takes at all, or a rule of one field: said against that field.</summary>
    public static Error Invalid(string field, string message) =>
        Error.Validation(ValidationErrors.Code, "One or more validation errors occurred.", new Dictionary<string, string[]> { [field] = [message] });

    public static Error Invalid(IReadOnlyDictionary<string, string[]> fields) =>
        Error.Validation(ValidationErrors.Code, "One or more validation errors occurred.", fields);
}
