using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Application.Navigation;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Authentication;

/// <summary>
/// The signed-in user, and what they may do. About the person and not about a company, so none of it reads the working-context headers: the menu and the permissions are
/// how a tab whose remembered company is no longer valid finds out, and gets the chance, to choose another.
/// </summary>
[ApiVersion("1.0")]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/me")]
public sealed class MeController(
    IHandler<GetMeQuery, SignedInUser> me,
    IHandler<GetMyPermissionsQuery, MyPermissions> permissions,
    IHandler<GetMyNavigationQuery, MyNavigation> navigation,
    IHandler<GetMyEffectivePermissionsQuery, IReadOnlyList<EffectivePermissionRow>> effective) : ErpControllerBase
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

    /// <summary>
    /// What the signed-in person may do on every page of the catalog that is switched on, one row for each page and action, with what decides it (the roles that grant it, or
    /// the direct rule that gives or refuses it): the same decision the permissions above are made from.
    /// </summary>
    [HttpGet("effective-permissions")]
    [Authorize]
    public async Task<IActionResult> GetEffectivePermissions(CancellationToken cancellationToken) =>
        FromResult(await effective.HandleAsync(new GetMyEffectivePermissionsQuery(), cancellationToken));

    /// <summary>
    /// The menu: the modules, sections, menus and pages the user may open, and the version of their permissions it was made from. Not available while a
    /// password change is required (there is nothing to navigate to yet), and never stored: it changes with the user's permissions.
    /// </summary>
    [HttpGet("navigation")]
    [Authorize]
    public async Task<IActionResult> GetNavigation(CancellationToken cancellationToken) =>
        FromResult(await navigation.HandleAsync(new GetMyNavigationQuery(), cancellationToken), menu =>
        {
            Response.Headers.CacheControl = "no-store";
            return Ok(menu);
        });
}
