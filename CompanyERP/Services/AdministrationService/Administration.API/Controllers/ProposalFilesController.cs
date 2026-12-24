using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// Uploading a file for a proposal (<c>POST /api/v1/operations/proposal-files</c>), such as the customer's order; see <see cref="RecordFileUploadController"/>. A PDF, a picture, a Word, Excel or PowerPoint file
/// without macros, or a .zip of such files. Whether the person may, is judged by the handler: whoever may change a proposal, and whoever may finalise one.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/proposal-files")]
public sealed class ProposalFilesController(IHandler<UploadProposalFileCommand, ProposalFileDetail> upload) : RecordFileUploadController
{
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.View)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public Task<IActionResult> Post(CancellationToken cancellationToken) =>
        ReceiveAsync(
            RecordFileRules.Proposals,
            (purpose, fileName, content) => upload.HandleAsync(new UploadProposalFileCommand(purpose, fileName, content), cancellationToken),
            cancellationToken);
}
