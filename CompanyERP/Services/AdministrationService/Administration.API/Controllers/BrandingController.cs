using Asp.Versioning;
using CompanyERP.Administration.Application.Branding;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>How the application introduces itself to someone who has not signed in. Public: it is what the login page shows.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/public/branding")]
public sealed class BrandingController(IHandler<GetBrandingQuery, PublicBranding> branding) : ErpControllerBase
{
    /// <summary>
    /// What every API response is given by default (<c>no-store</c>, see the security headers) is the opposite of what this wants: it says the same to
    /// everyone and changes rarely, so a browser or the gateway may keep it for a minute. The headers middleware only adds <c>no-store</c> when nobody has set one.
    /// </summary>
    private const string CacheControl = "public, max-age=60";

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await branding.HandleAsync(new GetBrandingQuery(), cancellationToken), result =>
        {
            Response.Headers.CacheControl = CacheControl;
            return Ok(result);
        });
}
