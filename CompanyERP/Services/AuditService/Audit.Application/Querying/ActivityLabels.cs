using System.Text.Json;

namespace CompanyERP.Audit.Application.Querying;

/// <summary>
/// The display names a writer puts in the metadata of an entry, under <c>labels</c>, because it knew them when it wrote the entry and nobody else will: the log is
/// read long after, and a record may have been renamed or removed since (and this service never asks another one):
/// <code>
/// "labels": {
///   "record": "Linus Other",                         the name of the record the entry is about
///   "company": "Acme Ltd", "branch": "Main", "financialPeriod": "December 2026",   the names of the ids the entry carries
///   "values": { "roleId": { "3": "Accountant" } }    for an id in the old or new values: the property, the id, what it stood for
/// }
/// </code>
/// Every part is optional. This reads the three names a list shows; the rest travels with the entry's metadata as the writer wrote it.
/// </summary>
public static class ActivityLabels
{
    public const string Key = "labels";

    public readonly record struct Names(string? Company, string? Branch, string? FinancialPeriod);

    /// <summary>The names of the company, the branch and the financial period of an entry, as its writer labelled them. Missing or malformed metadata names nothing.</summary>
    public static Names Read(string? additionalMetadata)
    {
        if (string.IsNullOrEmpty(additionalMetadata))
        {
            return default;
        }

        try
        {
            using var document = JsonDocument.Parse(additionalMetadata);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty(Key, out var labels)
                || labels.ValueKind != JsonValueKind.Object)
            {
                return default;
            }

            return new Names(Text(labels, "company"), Text(labels, "branch"), Text(labels, "financialPeriod"));
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static string? Text(JsonElement labels, string name) =>
        labels.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
