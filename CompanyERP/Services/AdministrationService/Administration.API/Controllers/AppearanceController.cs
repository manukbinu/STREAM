using Asp.Versioning;
using CompanyERP.Administration.Application.Appearance;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// How the interface looks to the signed-in person and why (<c>/api/v1/settings/appearance</c>): the effective value of every setting, the organization's defaults, the settings it has
/// locked and what the person has chosen themselves. Any signed-in person may read their own; whose it is comes from the access token. It belongs to the person and to the whole
/// organization, not to a company, so the working-context headers are not looked at (a tab that still holds a company that has gone can still show its person's appearance).
/// </summary>
[ApiVersion("1.0")]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/settings/appearance")]
public sealed class AppearanceController(IHandler<GetAppearanceQuery, AppearanceView> get) : ErpControllerBase
{
    /// <summary><c>{ values, defaults, locked, own }</c>. Never cached: it is the person's own.</summary>
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetAppearanceQuery(), cancellationToken));
}
