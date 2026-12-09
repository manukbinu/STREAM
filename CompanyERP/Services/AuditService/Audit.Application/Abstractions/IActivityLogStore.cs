namespace CompanyERP.Audit.Application.Abstractions;

/// <summary>An event, validated and scrubbed, ready to be stored. JSON values are already text.</summary>
public sealed record NewActivityLog(
    Guid EventId,
    string SourceService,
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
    string? OldValues,
    string? NewValues,
    DateTimeOffset ActivityDateTime,
    string? IpAddress,
    string? BrowserInformation,
    string? DeviceInformation,
    string? RequestId,
    string? CorrelationId,
    string? AdditionalMetadata);

/// <param name="EventId">The event this is about.</param>
/// <param name="Inserted">False when it had been stored before (a redelivery).</param>
public sealed record StoredActivity(Guid EventId, bool Inserted);

/// <summary>Appends events to the activity log. Storing an event that is already there is a no-op, not an error.</summary>
public interface IActivityLogStore
{
    Task<IReadOnlyList<StoredActivity>> StoreAsync(IReadOnlyList<NewActivityLog> logs, CancellationToken cancellationToken);
}
