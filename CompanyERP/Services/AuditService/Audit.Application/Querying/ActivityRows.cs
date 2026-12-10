using System.Text.Json;
using CompanyERP.Audit.Domain.Activity;

namespace CompanyERP.Audit.Application.Querying;

/// <summary>The columns of an entry a list needs, and no more: the values before and after can be large, and only a single entry shows them.</summary>
internal sealed record ActivityRow(
    long Id,
    DateTimeOffset ActivityDateTime,
    long? UserId,
    string? Username,
    long? CompanyId,
    long? BranchId,
    long? FinancialPeriodId,
    string ActivityType,
    string? ModuleName,
    string? SectionName,
    string? EntityName,
    string? RecordId,
    string ActionDescription,
    string SourceService,
    string? AdditionalMetadata);

/// <summary>The same, with the values before and after: what a history needs to say which properties an entry changed.</summary>
internal sealed record ActivityHistoryRow(
    long Id,
    DateTimeOffset ActivityDateTime,
    long? UserId,
    string? Username,
    long? CompanyId,
    long? BranchId,
    long? FinancialPeriodId,
    string ActivityType,
    string? ModuleName,
    string? SectionName,
    string? EntityName,
    string? RecordId,
    string ActionDescription,
    string SourceService,
    string? AdditionalMetadata,
    string? OldValues,
    string? NewValues);

/// <summary>Turns what the database gave back into what the API answers with, and writes the queries that select it.</summary>
internal static class ActivityRows
{
    public static IQueryable<ActivityRow> SelectRows(this IQueryable<ActivityLog> logs) =>
        logs.Select(log => new ActivityRow(
            log.Id,
            log.ActivityDateTime,
            log.UserId,
            log.Username,
            log.CompanyId,
            log.BranchId,
            log.FinancialPeriodId,
            log.ActivityType,
            log.ModuleName,
            log.SectionName,
            log.EntityName,
            log.RecordId,
            log.ActionDescription,
            log.SourceService,
            log.AdditionalMetadata));

    public static IQueryable<ActivityHistoryRow> SelectHistoryRows(this IQueryable<ActivityLog> logs) =>
        logs.Select(log => new ActivityHistoryRow(
            log.Id,
            log.ActivityDateTime,
            log.UserId,
            log.Username,
            log.CompanyId,
            log.BranchId,
            log.FinancialPeriodId,
            log.ActivityType,
            log.ModuleName,
            log.SectionName,
            log.EntityName,
            log.RecordId,
            log.ActionDescription,
            log.SourceService,
            log.AdditionalMetadata,
            log.OldValues,
            log.NewValues));

    public static ActivityItem ToItem(this ActivityRow row)
    {
        var names = ActivityLabels.Read(row.AdditionalMetadata);

        return new ActivityItem
        {
            Id = row.Id,
            ActivityDateTime = row.ActivityDateTime,
            UserId = row.UserId,
            Username = row.Username,
            CompanyId = row.CompanyId,
            CompanyName = row.CompanyId is null ? null : names.Company,
            BranchId = row.BranchId,
            BranchName = row.BranchId is null ? null : names.Branch,
            FinancialPeriodId = row.FinancialPeriodId,
            FinancialPeriodName = row.FinancialPeriodId is null ? null : names.FinancialPeriod,
            ActivityType = row.ActivityType,
            Module = row.ModuleName,
            Section = row.SectionName,
            Entity = row.EntityName,
            RecordId = row.RecordId,
            ActionDescription = row.ActionDescription,
            SourceService = row.SourceService,
        };
    }

    public static ActivityHistoryItem ToHistoryItem(this ActivityHistoryRow row)
    {
        var names = ActivityLabels.Read(row.AdditionalMetadata);

        return new ActivityHistoryItem
        {
            Id = row.Id,
            ActivityDateTime = row.ActivityDateTime,
            UserId = row.UserId,
            Username = row.Username,
            CompanyId = row.CompanyId,
            CompanyName = row.CompanyId is null ? null : names.Company,
            BranchId = row.BranchId,
            BranchName = row.BranchId is null ? null : names.Branch,
            FinancialPeriodId = row.FinancialPeriodId,
            FinancialPeriodName = row.FinancialPeriodId is null ? null : names.FinancialPeriod,
            ActivityType = row.ActivityType,
            Module = row.ModuleName,
            Section = row.SectionName,
            Entity = row.EntityName,
            RecordId = row.RecordId,
            ActionDescription = row.ActionDescription,
            SourceService = row.SourceService,
            ChangedProperties = ChangedPropertiesOf(row.OldValues, row.NewValues),
        };
    }

    public static ActivityDetail ToDetail(ActivityLog log)
    {
        var names = ActivityLabels.Read(log.AdditionalMetadata);

        return new ActivityDetail
        {
            Id = log.Id,
            EventId = log.EventId,
            ActivityDateTime = log.ActivityDateTime,
            UserId = log.UserId,
            Username = log.Username,
            CompanyId = log.CompanyId,
            CompanyName = log.CompanyId is null ? null : names.Company,
            BranchId = log.BranchId,
            BranchName = log.BranchId is null ? null : names.Branch,
            FinancialPeriodId = log.FinancialPeriodId,
            FinancialPeriodName = log.FinancialPeriodId is null ? null : names.FinancialPeriod,
            ActivityType = log.ActivityType,
            Module = log.ModuleName,
            Section = log.SectionName,
            Entity = log.EntityName,
            RecordId = log.RecordId,
            ActionDescription = log.ActionDescription,
            SourceService = log.SourceService,
            OldValues = Json(log.OldValues),
            NewValues = Json(log.NewValues),
            AdditionalMetadata = Json(log.AdditionalMetadata),
            IpAddress = log.IpAddress,
            Browser = log.BrowserInformation,
            Device = log.DeviceInformation,
            RequestId = log.RequestId,
            CorrelationId = log.CorrelationId,
        };
    }

    /// <summary>
    /// The properties an entry changed: the keys of the values it recorded after, and any only the values before had (an entry that removed a record has only the values
    /// before), each once, in alphabetical order (the database keeps the keys of a JSON object in an order of its own). An entry that recorded no values changed none.
    /// </summary>
    public static IReadOnlyList<string> ChangedPropertiesOf(string? oldValues, string? newValues) =>
        [.. KeysOf(newValues).Concat(KeysOf(oldValues)).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ThenBy(name => name, StringComparer.Ordinal)];

    private static IEnumerable<string> KeysOf(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object ? [.. document.RootElement.EnumerateObject().Select(property => property.Name)] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static JsonElement? Json(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
