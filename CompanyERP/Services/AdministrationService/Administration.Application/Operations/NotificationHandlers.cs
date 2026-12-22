using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>One notification, as the bell shows it.</summary>
public sealed record NotificationItem(long Id, string Kind, string Title, string? Body, string? Link, long CompanyId, long? BranchId, DateTimeOffset CreatedAt, bool IsRead);

/// <summary>What the person is told: how many they have not read, and the newest of them.</summary>
public sealed record MyNotifications(int UnreadCount, IReadOnlyList<NotificationItem> Items);

public sealed record UnreadNotificationCount(int Count);

public sealed record ListMyNotificationsQuery(int? Take) : IQuery<MyNotifications>;

public sealed record GetUnreadNotificationCountQuery : IQuery<UnreadNotificationCount>;

public sealed record MarkNotificationReadCommand(long Id) : IRequest<Unit>;

public sealed record MarkAllNotificationsReadCommand : IRequest<Unit>;

internal static class NotificationErrors
{
    public static readonly Error NotFound = Error.NotFound("notification.not_found", "The notification was not found.");
}

/// <summary>
/// What a person may be told. A notification is read through the person and where they may work: what is addressed to them, or to any role they hold, in a company they may use, and in a branch
/// they may use if it names one, that has not been answered. What a person does not see is not there for them, never "forbidden".
/// </summary>
internal static class NotificationScope
{
    public static IQueryable<Notification> For(IAdministrationDb db, SecuritySnapshot me)
    {
        var usable = me.Scope.UsableCompanies.ToList();
        var everywhere = usable.Where(company => company.AllBranches).Select(company => company.CompanyId).ToArray();
        var restricted = usable.Where(company => !company.AllBranches).ToList();
        var restrictedCompanies = restricted.Select(company => company.CompanyId).ToArray();
        var restrictedBranches = restricted.SelectMany(company => company.Branches.Where(branch => branch.IsUsable).Select(branch => branch.BranchId)).ToArray();
        var roles = me.RoleIds.ToArray();
        var user = me.UserId;

        return db.Notifications.Where(notification =>
            notification.ResolvedAt == null
            && (notification.UserId == user || (notification.RoleIds != null && notification.RoleIds.Any(role => roles.Contains(role))))
            && (everywhere.Contains(notification.TargetCompanyId)
                || (restrictedCompanies.Contains(notification.TargetCompanyId) && (notification.TargetBranchId == null || restrictedBranches.Contains(notification.TargetBranchId.Value)))));
    }

    /// <summary>The ones among them this person has not read.</summary>
    public static IQueryable<Notification> Unread(IAdministrationDb db, SecuritySnapshot me)
    {
        var user = me.UserId;
        var reads = db.NotificationReads;
        return For(db, me).Where(notification => !reads.Any(read => read.NotificationId == notification.Id && read.UserId == user));
    }
}

internal sealed class ListMyNotificationsHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<ListMyNotificationsQuery, MyNotifications>
{
    public const int DefaultTake = 30;
    public const int MostTake = 100;

    public async Task<Result<MyNotifications>> HandleAsync(ListMyNotificationsQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var take = Math.Clamp(query.Take ?? DefaultTake, 1, MostTake);
        var visible = NotificationScope.For(db, me).AsNoTracking();
        var found = await visible
            .OrderByDescending(notification => notification.CreatedAt).ThenByDescending(notification => notification.Id)
            .Take(take)
            .Select(notification => new { notification.Id, notification.Kind, notification.Title, notification.Body, notification.Link, notification.TargetCompanyId, notification.TargetBranchId, notification.CreatedAt })
            .ToListAsync(cancellationToken);

        var ids = found.Select(item => item.Id).ToList();
        var user = me.UserId;
        var read = (await db.NotificationReads.AsNoTracking().Where(candidate => candidate.UserId == user && ids.Contains(candidate.NotificationId)).Select(candidate => candidate.NotificationId).ToListAsync(cancellationToken)).ToHashSet();
        var unread = await NotificationScope.Unread(db, me).CountAsync(cancellationToken);

        return new MyNotifications(
            unread,
            [.. found.Select(item => new NotificationItem(item.Id, item.Kind, item.Title, item.Body, item.Link, item.TargetCompanyId, item.TargetBranchId, item.CreatedAt, read.Contains(item.Id)))]);
    }
}

internal sealed class GetUnreadNotificationCountHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<GetUnreadNotificationCountQuery, UnreadNotificationCount>
{
    public async Task<Result<UnreadNotificationCount>> HandleAsync(GetUnreadNotificationCountQuery query, CancellationToken cancellationToken) =>
        caller.Snapshot is { } me
            ? new UnreadNotificationCount(await NotificationScope.Unread(db, me).AsNoTracking().CountAsync(cancellationToken))
            : CommonErrors.NotSignedIn;
}

internal sealed class MarkNotificationReadHandler(IAdministrationDb db, ICallerSecurity caller, TimeProvider time) : IHandler<MarkNotificationReadCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(MarkNotificationReadCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            // One that the person could not have been shown is not there for them.
            if (!await NotificationScope.For(db, me).AnyAsync(notification => notification.Id == command.Id, cancellationToken))
            {
                return NotificationErrors.NotFound;
            }

            if (!await db.NotificationReads.AnyAsync(read => read.NotificationId == command.Id && read.UserId == me.UserId, cancellationToken))
            {
                db.NotificationReads.Add(NotificationRead.Of(command.Id, me.UserId, time.GetUtcNow()));
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class MarkAllNotificationsReadHandler(IAdministrationDb db, ICallerSecurity caller, TimeProvider time) : IHandler<MarkAllNotificationsReadCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(MarkAllNotificationsReadCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var now = time.GetUtcNow();
            foreach (var id in await NotificationScope.Unread(db, me).Select(notification => notification.Id).ToListAsync(cancellationToken))
            {
                db.NotificationReads.Add(NotificationRead.Of(id, me.UserId, now));
            }

            await db.SaveChangesAsync(cancellationToken);
            return Unit.Value;
        });
}
