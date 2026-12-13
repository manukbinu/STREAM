using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// What the signed-in person is told (<c>/api/v1/me/notifications</c>): any signed-in person reads their own and nobody else's, because whose they are comes from the access token and from the
/// roles in the person's security snapshot. They are read across the companies the person works in, so they never read the working-context headers, whatever a tab remembers.
/// </summary>
[ApiVersion("1.0")]
[Authorize]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/me/notifications")]
public sealed class NotificationsController(
    IHandler<ListMyNotificationsQuery, MyNotifications> list,
    IHandler<GetUnreadNotificationCountQuery, UnreadNotificationCount> unread,
    IHandler<MarkNotificationReadCommand, Unit> markRead,
    IHandler<MarkAllNotificationsReadCommand, Unit> markAllRead) : ErpControllerBase
{
    /// <summary>The newest notifications, and how many the person has not read.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? take, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListMyNotificationsQuery(take), cancellationToken));

    /// <summary>How many the person has not read: what the bell asks every minute.</summary>
    [HttpGet("unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken cancellationToken) =>
        FromResult(await unread.HandleAsync(new GetUnreadNotificationCountQuery(), cancellationToken));

    [HttpPost("{id:long}/read")]
    public async Task<IActionResult> Read(long id, CancellationToken cancellationToken) =>
        FromResult(await markRead.HandleAsync(new MarkNotificationReadCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken cancellationToken) =>
        FromResult(await markAllRead.HandleAsync(new MarkAllNotificationsReadCommand(), cancellationToken), _ => NoContent());
}
