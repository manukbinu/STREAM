using Asp.Versioning;
using CompanyERP.Audit.Application.Ingestion;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Activity;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Audit.API.Controllers;

/// <summary>
/// Receives activity events from other services' outboxes (<c>POST /internal/v1/activity-events</c>). It exists only on the
/// internal loopback port and needs the internal API key, so it is not part of the public API and is left out of its documents.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/activity-events")]
public sealed class ActivityEventsController(IHandler<IngestActivityEventsCommand, ActivityEventBatchResult> handler)
    : ErpControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Ingest([FromBody] ActivityEventBatch batch, CancellationToken cancellationToken) =>
        FromResult(await handler.HandleAsync(new IngestActivityEventsCommand(batch), cancellationToken));
}
