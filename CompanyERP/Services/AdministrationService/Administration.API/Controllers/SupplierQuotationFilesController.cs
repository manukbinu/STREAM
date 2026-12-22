using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// Uploading a file for a supplier's quotation (<c>POST /api/v1/operations/supplier-quotation-files</c>); see <see cref="RecordFileUploadController"/>. A PDF, a picture, a Word, Excel or PowerPoint file
/// without macros, or a .zip of such files.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/supplier-quotation-files")]
public sealed class SupplierQuotationFilesController(IHandler<UploadSupplierQuotationFileCommand, QuotationFileDetail> upload) : RecordFileUploadController
{
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public Task<IActionResult> Post(CancellationToken cancellationToken) =>
        ReceiveAsync(
            RecordFileRules.SupplierQuotations,
            (purpose, fileName, content) => upload.HandleAsync(new UploadSupplierQuotationFileCommand(purpose, fileName, content), cancellationToken),
            cancellationToken);
}
