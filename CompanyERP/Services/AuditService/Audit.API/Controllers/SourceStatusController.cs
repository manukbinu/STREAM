using Asp.Versioning;
using CompanyERP.Audit.Application.Sources;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Audit.API.Controllers;

/// <summary>
/// Receives what each service says about the events it still has to deliver (<c>POST /internal/v1/source-status</c>), so the Activity Log screen can tell that a source is
/// behind. It exists only on the internal loopback port and needs the internal API key, so it is not part of the public API and is left out of its documents.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/source-status")]
public sealed class SourceStatusController(IHandler<ReportSourceStatusCommand, Unit> handler) : ErpControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Report([FromBody] SourceStatusReport report, CancellationToken cancellationToken) =>
        FromResult(await handler.HandleAsync(new ReportSourceStatusCommand(report), cancellationToken), _ => NoContent());
}
