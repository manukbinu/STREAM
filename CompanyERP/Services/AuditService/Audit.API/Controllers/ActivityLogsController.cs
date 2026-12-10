using Asp.Versioning;
using CompanyERP.Audit.Application.Querying;
using CompanyERP.Audit.Application.Sources;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Audit.API.Controllers;

/// <summary>
/// The activity log (<c>/api/v1/administration/activity-logs</c>), for whoever may open the Activity Log page. It only reads: there is no way to change or delete an entry, and the
/// database would refuse it. What a person sees is what is in their scope (<see cref="ActivityScopeRule"/>): an entry of a company they have not been given, or of a branch
/// they have not been given, is left out of a list and is a 404, never a 403, when asked for by itself.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/activity-logs")]
[HasPermission(PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)]
public sealed class ActivityLogsController(
    IHandler<ListActivityLogsQuery, ActivityPage> list,
    IHandler<ListUserActivityQuery, ActivityPage> userActivity,
    IHandler<GetActivityLogQuery, ActivityDetail> get,
    IHandler<GetRecordHistoryQuery, IReadOnlyList<ActivityHistoryItem>> history,
    IHandler<GetActivityMetaQuery, ActivityMeta> meta,
    IHandler<ListSourcesQuery, IReadOnlyList<SourceView>> sources) : ErpControllerBase
{
    /// <summary>A page of the log, newest first. See <see cref="ActivityListRequest"/> for the query string.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] ActivityListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListActivityLogsQuery(request.ToInput()), cancellationToken));

    /// <summary>One entry in full, with the values before and after as JSON objects.</summary>
    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetById(long id, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetActivityLogQuery(id), cancellationToken));

    /// <summary>Everything the log says about one record, oldest first (the first 500 entries), each with the names of the properties it changed.</summary>
    [HttpGet("records/{entity}/{recordId}")]
    public async Task<IActionResult> History(string entity, string recordId, CancellationToken cancellationToken) =>
        FromResult(await history.HandleAsync(new GetRecordHistoryQuery(entity, recordId), cancellationToken));

    /// <summary>What one person did, newest first, a page at a time, narrowed like the whole log (<c>userId</c> in the query string is ignored: the person is the one in the address).</summary>
    [HttpGet("users/{userId:long}")]
    public async Task<IActionResult> ByUser(long userId, [FromQuery] ActivityListRequest request, CancellationToken cancellationToken) =>
        FromResult(await userActivity.HandleAsync(new ListUserActivityQuery(userId, request.ToInput()), cancellationToken));

    /// <summary>What the screen offers to filter by: the activity types the platform knows, and the modules, sections, entities and services the log holds (kept for a minute).</summary>
    [HttpGet("meta")]
    public async Task<IActionResult> Meta(CancellationToken cancellationToken) =>
        FromResult(await meta.HandleAsync(new GetActivityMetaQuery(), cancellationToken));

    /// <summary>
    /// Whether each source service is getting its events to the log: what it last reported it has waiting, and whether that, or its silence, means it is behind. A source
    /// that is behind has events that are not in the log yet.
    /// </summary>
    [HttpGet("sources")]
    public async Task<IActionResult> Sources(CancellationToken cancellationToken) =>
        FromResult(await sources.HandleAsync(new ListSourcesQuery(), cancellationToken));
}
