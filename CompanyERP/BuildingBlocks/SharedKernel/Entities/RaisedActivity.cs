using System.Text.Json;
using System.Text.Json.Serialization;

namespace CompanyERP.SharedKernel.Entities;

/// <summary>
/// An activity an entity raised itself, such as "CloseFinancialPeriod", waiting to be written to the activity log in the same save as the
/// change that caused it. See <see cref="AuditableEntity"/>.
/// </summary>
public sealed record RaisedActivity(
    string ActivityType,
    string Description,
    JsonElement? OldValues,
    JsonElement? NewValues,
    JsonElement? Details,
    long? FinancialPeriodId)
{
    internal static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}
