using Asp.Versioning;
using CompanyERP.Administration.Application.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// Sends every company and branch to Identity again (<c>POST /internal/v1/org/republish</c>), which is how its copy is rebuilt. It exists only on the internal
/// loopback port and needs the internal API key, so it is not part of the public API and is left out of its documents.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/org/republish")]
public sealed class OrgRepublishController(IHandler<RepublishOrgCommand, RepublishResult> republish) : ErpControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Republish(CancellationToken cancellationToken) =>
        FromResult(await republish.HandleAsync(new RepublishOrgCommand(), cancellationToken));
}
