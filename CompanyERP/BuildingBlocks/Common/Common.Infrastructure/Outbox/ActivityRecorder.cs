using System.Text.Json;
using System.Text.Json.Nodes;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>
/// Writes explicit activity events (login, failed login, permission changes, ...) to the outbox. <see cref="Stage"/> joins the
/// current unit of work; <see cref="RecordAsync"/> uses a fresh context and its own transaction, so the event survives even when
/// the business transaction rolled back or never existed.
/// </summary>
public sealed class ActivityRecorder<TContext>(
    TContext context,
    IServiceScopeFactory scopes,
    ICurrentUser currentUser,
    IOrgContext orgContext,
    IRequestInfo requestInfo,
    TimeProvider timeProvider,
    PersistenceSettings settings)
    : IActivityRecorder
    where TContext : ErpDbContext
{
    public void Stage(ActivityRecord activity) => context.Set<OutboxMessage>().Add(Build(activity));

    public async Task RecordAsync(ActivityRecord activity, CancellationToken cancellationToken = default)
    {
        var message = Build(activity);

        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.ActivityRecorder);
        var own = scope.ServiceProvider.GetRequiredService<TContext>();

        own.Set<OutboxMessage>().Add(message);
        await own.SaveChangesAsync(cancellationToken);
    }

    private OutboxMessage Build(ActivityRecord activity)
    {
        var factory = new ActivityEventFactory(currentUser, orgContext, requestInfo, settings);

        var evt = factory.Create(
            activity.ActivityType,
            activity.ActionDescription,
            timeProvider.GetUtcNow(),
            activity.ModuleName,
            activity.SectionName,
            activity.EntityName,
            activity.RecordId,
            activity.OldValues,
            activity.NewValues,
            ActivityMetadata.Labelled(activity.AdditionalMetadata, activity.Label),
            activity.UserId,
            activity.Username,
            activity.CompanyId,
            activity.BranchId,
            activity.FinancialPeriodId);

        return OutboxMessage.Create(
            evt.EventId,
            OutboxDestinations.Audit,
            OutboxMessageTypes.ActivityRecorded,
            JsonSerializer.Serialize(evt, ActivityJson.Options),
            evt.OccurredAt);
    }
}

/// <summary>What the metadata of an entry is made of, written once for everything that writes an entry.</summary>
public static class ActivityMetadata
{
    /// <summary>
    /// The metadata of an activity, with the record's name in it as <c>label</c> and <c>labels.record</c> (see <see cref="ActivityRecord.Label"/>). What the writer gave is kept as it is,
    /// <c>labels</c> included: the record's name is only added where the writer did not already say it.
    /// </summary>
    public static JsonElement? Labelled(JsonElement? metadata, string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return metadata;
        }

        var merged = metadata is { ValueKind: JsonValueKind.Object } given
            ? JsonNode.Parse(given.GetRawText())!.AsObject()
            : metadata is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } other ? new JsonObject { ["details"] = JsonNode.Parse(other.GetRawText()) } : [];

        merged["label"] ??= label;
        var labels = merged["labels"] as JsonObject;
        if (labels is null)
        {
            labels = [];
            merged["labels"] = labels;
        }

        labels["record"] ??= label;
        return JsonSerializer.SerializeToElement(merged);
    }
}
