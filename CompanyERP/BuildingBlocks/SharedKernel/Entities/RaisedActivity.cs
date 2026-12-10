using System.Text.Json;
using System.Text.Json.Serialization;

namespace CompanyERP.SharedKernel.Entities;

/// <summary>
/// An activity an entity raised itself, such as "CloseFinancialPeriod", waiting to be written to the activity log in the same save as the
/// change that caused it. See <see cref="AuditableEntity"/>.
/// </summary>
/// <param name="Module">Where the entry is filed instead of where its entity says (a person's own password change belongs to "Authentication", not to the people screen). Set together with <paramref name="Section"/>, which may then be empty.</param>
/// <param name="Section">See <paramref name="Module"/>.</param>
public sealed record RaisedActivity(
    string ActivityType,
    string Description,
    JsonElement? OldValues,
    JsonElement? NewValues,
    JsonElement? Details,
    long? FinancialPeriodId,
    string? Module = null,
    string? Section = null)
{
    internal static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}
