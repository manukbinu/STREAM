using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Identity.Application.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Administration;

/// <summary>
/// The permission catalog (<c>/api/v1/administration/permissions</c>): the tree of modules, sections, menus and pages that a role's permissions and a person's direct
/// permissions are written on, and the actions each node offers. Not tied to a company.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/permissions")]
public sealed class PermissionsController(IHandler<GetPermissionCatalogQuery, PermissionCatalog> catalog) : ErpControllerBase
{
    /// <summary>
    /// The actions to offer and the nodes in the order of the menu, each with its parent, whether it is switched on and the actions that mean something on it (the built-in
    /// <c>all</c> among them). Only nodes that are switched on, unless <c>includeInactive=true</c>. For anyone signed in who may view a role's permissions or a person's access:
    /// anybody else is refused (403).
    /// </summary>
    [HttpGet("catalog")]
    [Authorize]
    public async Task<IActionResult> GetCatalog([FromQuery] bool includeInactive = false, CancellationToken cancellationToken = default) =>
        FromResult(await catalog.HandleAsync(new GetPermissionCatalogQuery(includeInactive), cancellationToken));
}
