using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Security;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Security;

/// <summary>The roles that are switched on, by id and name, for the services that address work to a role (<c>GET /internal/v1/roles</c>). Internal port and internal API key only; never routed by the gateway.</summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/roles")]
public sealed class RolesDirectoryController(IHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOption>> roles) : ErpControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        FromResult(await roles.HandleAsync(new ListRoleOptionsQuery(), cancellationToken));
}
