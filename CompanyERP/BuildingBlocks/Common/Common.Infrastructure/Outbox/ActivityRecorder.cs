using System.Text.Json;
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
            activity.AdditionalMetadata,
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
