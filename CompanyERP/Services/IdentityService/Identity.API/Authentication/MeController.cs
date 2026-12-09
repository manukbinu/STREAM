using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Authentication;

/// <summary>The signed-in user, and what they may do.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/me")]
public sealed class MeController(
    IHandler<GetMeQuery, SignedInUser> me,
    IHandler<GetMyPermissionsQuery, MyPermissions> permissions) : ErpControllerBase
{
    /// <summary>Who the access token belongs to. Allowed while a password change is still required, so the application can show who is changing it.</summary>
    [HttpGet]
    [Authorize]
    [AllowWhenPasswordChangeRequired]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await me.HandleAsync(new GetMeQuery(), cancellationToken));

    /// <summary>The flat codes of every permission the user holds, and the version of them (also sent in every response header as <c>X-Authz-Version</c>).</summary>
    [HttpGet("permissions")]
    [Authorize]
    public async Task<IActionResult> GetPermissions(CancellationToken cancellationToken) =>
        FromResult(await permissions.HandleAsync(new GetMyPermissionsQuery(), cancellationToken));
}
