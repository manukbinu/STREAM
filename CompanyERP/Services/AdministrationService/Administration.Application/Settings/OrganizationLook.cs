using System.Text.Json;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Administration.Domain.Themes;

namespace CompanyERP.Administration.Application.Settings;

/// <summary>
/// The look a new installation starts with, as the seed file says it: the organization's default for each appearance setting (and whether it is locked), and the
/// organization's themes, ready to be added (docs/adr/0037). The file is judged by the same rules as what an administrator saves on the screens
/// (<see cref="AppearancePolicyRules"/>, <see cref="PreferenceRegistry.CheckTheme"/> and <see cref="ThemeRules"/>), so it can say nothing the application would refuse;
/// a file that does is a mistake in the file, and is refused whole rather than half applied.
/// </summary>
/// <param name="Defaults">One per setting the organization says something about.</param>
/// <param name="Themes">The organization's themes, each with a name of its own.</param>
public sealed record OrganizationLook(IReadOnlyList<AppearancePolicy> Defaults, IReadOnlyList<Theme> Themes)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <exception cref="InvalidDataException">The text is not the JSON it should be, or says something the settings registry refuses; the message says what.</exception>
    public static OrganizationLook Read(string json)
    {
        LookFile? file;
        try
        {
            file = JsonSerializer.Deserialize<LookFile>(json, Json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The organization's look is not the JSON it should be: {exception.Message}", exception);
        }

        if (file is null)
        {
            throw new InvalidDataException("The organization's look is empty.");
        }

        var policies = AppearancePolicyRules.Check(file.Defaults ?? []);
        if (!policies.IsValid)
        {
            throw Refused("defaults", policies.Problems.Concat(policies.NotLockable));
        }

        var defaults = policies.Accepted.Select(entry => AppearancePolicy.Create(entry.Key, entry.Value.Value, entry.Value.Locked)).ToList();

        var themes = new List<Theme>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var theme in file.Themes ?? [])
        {
            if (ThemeRules.NameProblem(theme.Name) is { } problem)
            {
                throw new InvalidDataException($"A theme of the organization's look has a name that is not accepted: {problem}");
            }

            if (!names.Add(ThemeRules.NormalizeName(theme.Name!)))
            {
                throw new InvalidDataException($"The organization's look has two themes called '{ThemeRules.CleanName(theme.Name)}'.");
            }

            var settings = PreferenceRegistry.CheckTheme(theme.Settings ?? []);
            if (settings.Problems.Count > 0)
            {
                throw Refused($"theme '{ThemeRules.CleanName(theme.Name)}'", settings.Problems);
            }

            themes.Add(Theme.CreateOrganization(theme.Name!, StoredPreferences.Write(settings.Accepted)));
        }

        return new OrganizationLook(defaults, themes);
    }

    private static InvalidDataException Refused(string what, IEnumerable<KeyValuePair<string, string>> problems) =>
        new($"The organization's look has {what} that are not accepted: {string.Join("; ", problems.Select(problem => $"{problem.Key}: {problem.Value}"))}");

    private sealed record LookFile(Dictionary<string, PolicyInput?>? Defaults, List<LookTheme>? Themes);

    private sealed record LookTheme(string? Name, Dictionary<string, JsonElement?>? Settings);
}
