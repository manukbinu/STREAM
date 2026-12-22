using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Mail;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Security;

/// <summary>
/// Sends one email as a person, with the mail account they set up, or from the organization's mailbox (<c>POST /internal/v1/mail/send</c>), for the services that send something on a person's behalf.
/// Internal port and internal API key only; never routed by the gateway. A repeated request id sends nothing again.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/mail/send")]
public sealed class MailSendController(IHandler<SendMailAsUserCommand, SendMailResponse> send) : ErpControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Send([FromBody] SendMailRequest request, CancellationToken cancellationToken) =>
        FromResult(await send.HandleAsync(new SendMailAsUserCommand(request), cancellationToken));
}
