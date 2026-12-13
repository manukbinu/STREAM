using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>Uploading a file for an RFQ (<c>POST /api/v1/operations/rfq-files</c>); see <see cref="RecordFileUploadController"/>. Only a PDF or an Excel sheet is kept.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfq-files")]
public sealed class RfqFilesController(IHandler<UploadRfqFileCommand, RfqFileDetail> upload) : RecordFileUploadController
{
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public Task<IActionResult> Post(CancellationToken cancellationToken) =>
        ReceiveAsync(
            RecordFileRules.Rfqs,
            (purpose, fileName, content) => upload.HandleAsync(new UploadRfqFileCommand(purpose, fileName, content), cancellationToken),
            cancellationToken);
}
