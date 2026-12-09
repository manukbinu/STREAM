using System.Text.Json;
using CompanyERP.Administration.Domain.Preferences;

namespace CompanyERP.Administration.Application.Preferences;

/// <summary>The stored form of a set of choices (a JSON object of text), and the one place it is read and written.</summary>
internal static class StoredPreferences
{
    public static string Write(IReadOnlyDictionary<string, string> settings) => JsonSerializer.Serialize(settings);

    /// <summary>
    /// What is stored, as it is. Anything that is not a JSON object of text reads as nothing chosen: the column only ever holds what
    /// <see cref="Write"/> made, but a value written by hand must not turn into an error for the person it belongs to.
    /// </summary>
    public static SortedDictionary<string, string> Read(string? stored)
    {
        var settings = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(stored))
        {
            return settings;
        }

        try
        {
            using var document = JsonDocument.Parse(stored);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return settings;
            }

            foreach (var property in document.RootElement.EnumerateObject().Where(property => property.Value.ValueKind == JsonValueKind.String))
            {
                settings[property.Name] = property.Value.GetString()!;
            }
        }
        catch (JsonException)
        {
            settings.Clear();
        }

        return settings;
    }

    /// <summary>The choices the registry still stands behind (see <see cref="PreferenceRegistry.Sanitize"/>).</summary>
    public static IReadOnlyDictionary<string, string> ReadValid(string? stored) => PreferenceRegistry.Sanitize(Read(stored));

    public static bool AreSame(IReadOnlyDictionary<string, string> left, IReadOnlyDictionary<string, string> right) =>
        left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out var other) && string.Equals(pair.Value, other, StringComparison.Ordinal));
}
