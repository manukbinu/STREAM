using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Security;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Security;

/// <summary>
/// What the other services ask Identity: a user's security snapshot, and what changed since they last asked. Internal port and internal API key
/// only; never routed by the gateway.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/security")]
public sealed class SecurityController(
    IHandler<GetSecuritySnapshotQuery, SecuritySnapshot> snapshots,
    IHandler<GetAuthzChangesQuery, AuthzChanges> changes) : ErpControllerBase
{
    [HttpGet("snapshots/{userId:long}")]
    public async Task<IActionResult> Snapshot(long userId, CancellationToken cancellationToken) =>
        FromResult(await snapshots.HandleAsync(new GetSecuritySnapshotQuery(userId), cancellationToken));

    [HttpGet("changes")]
    public async Task<IActionResult> Changes([FromQuery] long? after, CancellationToken cancellationToken) =>
        FromResult(await changes.HandleAsync(new GetAuthzChangesQuery(after), cancellationToken));
}
