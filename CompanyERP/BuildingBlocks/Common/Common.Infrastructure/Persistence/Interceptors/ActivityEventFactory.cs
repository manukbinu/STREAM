using System.Text.Json;
using System.Text.Json.Serialization;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Requests;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>JSON settings shared by everything that writes or reads activity payloads.</summary>
public static class ActivityJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>Fills in the parts of an activity event that do not depend on what changed: who, where, from which request.</summary>
internal sealed class ActivityEventFactory(
    ICurrentUser currentUser,
    IOrgContext orgContext,
    IRequestInfo requestInfo,
    PersistenceSettings settings)
{
    public ActivityEvent Create(
        string activityType,
        string description,
        DateTimeOffset now,
        string? moduleName = null,
        string? sectionName = null,
        string? entityName = null,
        string? recordId = null,
        JsonElement? oldValues = null,
        JsonElement? newValues = null,
        JsonElement? metadata = null,
        long? userId = null,
        string? username = null,
        long? companyId = null,
        long? branchId = null,
        long? financialPeriodId = null)
    {
        long? actorId;
        string? actorName;

        if (userId is not null)
        {
            actorId = userId;
            actorName = username;
        }
        else if (currentUser.UserId is { } signedIn)
        {
            actorId = signedIn;
            actorName = currentUser.Username;
        }
        else
        {
            actorId = SystemIdentity.SystemUserId;
            actorName = SystemIdentity.SystemUsername;
        }

        var scoped = orgContext.Kind == OrgScopeKind.Scoped;

        return new ActivityEvent
        {
            EventId = Guid.CreateVersion7(),
            SourceService = settings.ServiceName,
            OccurredAt = now,
            UserId = actorId,
            Username = actorName,
            CompanyId = companyId ?? (scoped ? orgContext.CompanyId : null),
            BranchId = branchId ?? (scoped ? orgContext.BranchId : null),

            // Only when the activity is about a period. The period selected in the header says nothing about, for example, a change to a user.
            FinancialPeriodId = financialPeriodId,
            ActivityType = activityType,
            ModuleName = moduleName,
            SectionName = sectionName,
            EntityName = entityName,
            RecordId = recordId,
            ActionDescription = description,
            OldValues = oldValues,
            NewValues = newValues,
            IpAddress = requestInfo.IpAddress,
            BrowserInformation = requestInfo.UserAgent,
            RequestId = requestInfo.RequestId,
            CorrelationId = requestInfo.CorrelationId,
            AdditionalMetadata = metadata,
        };
    }
}
