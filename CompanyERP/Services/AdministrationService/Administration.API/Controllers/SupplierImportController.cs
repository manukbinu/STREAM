using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The loading of a customer's approved vendor list (<c>/api/v1/operations/suppliers/import</c>): suppliers, the manufacturers they deal in, and what each is approved for on which item. A manufacturer
/// is a supplier of the Manufacturer category (docs/adr/0063), so the manufacturers the list adds are made as suppliers. It is the supplier's own page that offers it, so it takes the right to add suppliers
/// (the manufacturers' too) and a selected branch, which the suppliers it makes then belong to.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/suppliers/import")]
public sealed class SupplierImportController(
    IHandler<ImportApprovedVendorListCommand, ApprovedVendorImportResult> import,
    IHandler<GetVendorImportLeftOutQuery, VendorImportLeftOut> leftOut) : RecordFileUploadController
{
    /// <summary>The vendor numbers the company left out of its last import, which the import window offers again.</summary>
    [HttpGet("left-out")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Create)]
    public async Task<IActionResult> LeftOut(CancellationToken cancellationToken) =>
        FromResult(await leftOut.HandleAsync(new GetVendorImportLeftOutQuery(), cancellationToken));

    /// <summary>
    /// Loads an approved vendor list from an Excel file (<c>multipart</c>: the part <c>file</c>, and the text part <c>leaveOut</c> with the vendor numbers to leave out, separated by commas, spaces
    /// or new lines). With <c>commit=false</c> (the default) nothing is saved and the answer says what loading it would do; with <c>commit=true</c> it is saved, all or nothing. The file is not kept.
    /// </summary>
    [HttpPost]
    [RequireBranch]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Create)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public Task<IActionResult> Import([FromQuery] bool commit, CancellationToken cancellationToken) =>
        ReceiveAsync(
            RecordFileRules.VendorLists,
            (purpose, fileName, content, form) => import.HandleAsync(new ImportApprovedVendorListCommand(purpose, fileName, content, form["leaveOut"].ToString(), commit), cancellationToken),
            cancellationToken,
            result => Ok(result));
}
