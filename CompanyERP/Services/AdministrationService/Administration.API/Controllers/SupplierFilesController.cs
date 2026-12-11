using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>Uploading a file for a supplier (<c>POST /api/v1/operations/supplier-files</c>); see <see cref="RecordFileUploadController"/>.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/supplier-files")]
public sealed class SupplierFilesController(IHandler<UploadSupplierFileCommand, SupplierFileDetail> upload) : RecordFileUploadController
{
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.View)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public Task<IActionResult> Post(CancellationToken cancellationToken) =>
        ReceiveAsync(
            RecordFileRules.Suppliers,
            (purpose, fileName, content) => upload.HandleAsync(new UploadSupplierFileCommand(purpose, fileName, content), cancellationToken),
            cancellationToken);
}
