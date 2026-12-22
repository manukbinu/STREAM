using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Mail;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Security;

/// <summary>
/// The organization's own mailbox (docs/adr/0066), for the service that keeps what suppliers answer: which one it is and whether it can be used (<c>GET /internal/v1/mail/organization</c>), what has come to
/// it since a moment (<c>POST .../messages</c>), and one file of one mail (<c>POST .../attachment</c>). Internal port and internal API key only; never routed by the gateway. The two that read are asked with a
/// body and not an address, because the ids of mails are long and would otherwise stand in every log of addresses.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/mail/organization")]
public sealed class OrganizationMailboxController(
    IHandler<GetOrganizationMailboxQuery, OrganizationMailbox> get,
    IHandler<ReadOrganizationMailboxQuery, ReadMailboxResponse> read,
    IHandler<ReadOrganizationAttachmentQuery, MailboxFile> readAttachment) : ErpControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) => FromResult(await get.HandleAsync(new GetOrganizationMailboxQuery(), cancellationToken));

    [HttpPost("messages")]
    public async Task<IActionResult> Read([FromBody] ReadMailboxRequest request, CancellationToken cancellationToken) =>
        FromResult(await read.HandleAsync(new ReadOrganizationMailboxQuery(request), cancellationToken));

    [HttpPost("attachment")]
    public async Task<IActionResult> ReadAttachment([FromBody] MailboxAttachmentRequest request, CancellationToken cancellationToken)
    {
        var file = await readAttachment.HandleAsync(new ReadOrganizationAttachmentQuery(request), cancellationToken);
        return file.IsSuccess ? File(file.Value.Content, "application/octet-stream") : FromResult(file);
    }
}
