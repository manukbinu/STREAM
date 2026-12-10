using Asp.Versioning;
using CompanyERP.Administration.Application.LoginPage;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>What an administrator sends to say what the sign-in page says and shows. Everything on the page is replaced: a field that is left out is cleared.</summary>
public sealed record LoginPageBody(string? Headline, string? Message, string? AccentColor, string? BackgroundColor, long? LogoAssetId, long? BackgroundAssetId);

/// <summary>
/// What the sign-in page says and shows (<c>/api/v1/settings/login-page</c>): the headline, the message, the colours and the two pictures. For the whole organization, not for a
/// company: the working-context headers are not looked at. What anybody sees before signing in is <c>GET /api/v1/public/branding</c>.
/// </summary>
[ApiVersion("1.0")]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/settings/login-page")]
public sealed class LoginPageController(
    IHandler<GetLoginPageQuery, LoginPageView> get,
    IHandler<SaveLoginPageCommand, LoginPageView> save) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Settings.LoginPage.View)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetLoginPageQuery(), cancellationToken));

    /// <summary>
    /// Replaces what the page says. A picture is kept by naming the id the page already has, and taken off by leaving it out; pictures are put on the page by uploading them
    /// (<c>POST /api/v1/settings/media</c>). Answers with the page as saved.
    /// </summary>
    [HttpPut]
    [HasPermission(PermissionCodes.Settings.LoginPage.Edit)]
    public async Task<IActionResult> Put([FromBody] LoginPageBody body, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(
            new SaveLoginPageCommand(body.Headline, body.Message, body.AccentColor, body.BackgroundColor, body.LogoAssetId, body.BackgroundAssetId),
            cancellationToken));
}
