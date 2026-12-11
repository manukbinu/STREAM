using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>Uploading a file for a customer (<c>POST /api/v1/operations/customer-files</c>); see <see cref="RecordFileUploadController"/>.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/customer-files")]
public sealed class CustomerFilesController(IHandler<UploadCustomerFileCommand, CustomerFileDetail> upload) : RecordFileUploadController
{
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.View)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public Task<IActionResult> Post(CancellationToken cancellationToken) =>
        ReceiveAsync(
            RecordFileRules.Customers,
            (purpose, fileName, content) => upload.HandleAsync(new UploadCustomerFileCommand(purpose, fileName, content), cancellationToken),
            cancellationToken);
}
