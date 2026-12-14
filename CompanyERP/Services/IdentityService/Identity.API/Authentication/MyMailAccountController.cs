using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Identity.Application.Mail;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Authentication;

/// <summary>What a person saves of their own mail. The mail server of their own is optional: left out, the organization's way is used, as before.</summary>
public sealed record SaveMyMailAccountRequest(
    string Address,
    string? SenderName,
    string? Username,
    string? Password,
    long? Version,
    bool OwnServer = false,
    string? Host = null,
    int Port = 587,
    bool UseTls = true);

public sealed record ConfirmMailRequest(string? Code);

/// <summary>
/// The signed-in person's own mail (<c>/api/v1/me/mail-account</c>): the address mail is sent from when they send something themselves, such as an enquiry to a supplier. About the person
/// and not about a company, so it reads no working-context headers. Anybody signed in has one and nobody else can read or change it: whose it is comes from the access token alone.
/// </summary>
[ApiVersion("1.0")]
[Authorize]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/me/mail-account")]
public sealed class MyMailAccountController(
    IHandler<GetMyMailAccountQuery, MyMailAccountView> get,
    IHandler<SaveMyMailAccountCommand, MyMailAccountView> save,
    IHandler<SendMailCodeCommand, Unit> sendCode,
    IHandler<ConfirmMailCommand, MyMailAccountView> confirm,
    IHandler<SendMyTestMailCommand, Unit> test) : ErpControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetMyMailAccountQuery(), cancellationToken));

    /// <summary>
    /// Replaces what the person gave. An empty password keeps the one saved, while it still goes to the same place; a different address has to be confirmed again.
    /// </summary>
    [HttpPut]
    public async Task<IActionResult> Save([FromBody] SaveMyMailAccountRequest request, CancellationToken cancellationToken) =>
        FromResult(
            await save.HandleAsync(
                new SaveMyMailAccountCommand(
                    request.Address,
                    request.SenderName,
                    request.Username,
                    request.Password,
                    request.Version,
                    request.OwnServer,
                    request.Host,
                    request.Port,
                    request.UseTls),
                cancellationToken));

    /// <summary>Emails a code to the person's own address, for the places where the address has to be proved.</summary>
    [HttpPost("code")]
    public async Task<IActionResult> SendCode(CancellationToken cancellationToken) =>
        FromResult(await sendCode.HandleAsync(new SendMailCodeCommand(), cancellationToken), _ => NoContent());

    [HttpPost("confirm")]
    public async Task<IActionResult> Confirm([FromBody] ConfirmMailRequest request, CancellationToken cancellationToken) =>
        FromResult(await confirm.HandleAsync(new ConfirmMailCommand(request.Code), cancellationToken));

    /// <summary>Sends a short email from the person's mail account to their own address and says what the mail service answered.</summary>
    [HttpPost("test")]
    public async Task<IActionResult> Test(CancellationToken cancellationToken) =>
        FromResult(await test.HandleAsync(new SendMyTestMailCommand(), cancellationToken), _ => NoContent());
}
