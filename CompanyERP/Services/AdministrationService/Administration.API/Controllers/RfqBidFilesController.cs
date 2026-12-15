using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// Uploading a document for an RFQ's bid (<c>POST /api/v1/operations/rfq-bid-files</c>, docs/adr/0059); see <see cref="RecordFileUploadController"/>. The request has the parts <c>file</c> and <c>kind</c> (one
/// of the eight entries of the customer's sheet that ask for a file, or <c>principal</c>). A PDF, a picture, a Word, Excel or PowerPoint file without macros, or a .zip of such files is kept.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfq-bid-files")]
public sealed class RfqBidFilesController(IHandler<UploadRfqBidFileCommand, RfqBidDocumentDetail> upload) : RecordFileUploadController
{
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public Task<IActionResult> Post(CancellationToken cancellationToken) =>
        ReceiveAsync(
            RecordFileRules.RfqBidDocuments,
            (_, fileName, content, form) => upload.HandleAsync(new UploadRfqBidFileCommand(form["kind"].Count == 1 ? form["kind"][0] : null, fileName, content), cancellationToken),
            cancellationToken);
}
