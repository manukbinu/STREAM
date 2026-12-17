using Asp.Versioning;
using CompanyERP.Administration.Application.Exports;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The suppliers of the working company (<c>/api/v1/operations/suppliers</c>). Every call needs <c>X-Company-Id</c>; adding one also needs
/// a branch, which the supplier then belongs to. Whether a branch sees the other branches' suppliers is the company's choice; one the person
/// may not see is a 404.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/suppliers")]
public sealed class SuppliersController(
    IHandler<ListSuppliersQuery, PagedResult<SupplierSummary>> list,
    IHandler<ListSupplierIdOptionsQuery, IReadOnlyList<SupplierIdOption>> idOptions,
    IHandler<GetSupplierQuery, SupplierDetail> get,
    IHandler<GetNextSupplierCodeQuery, NextSupplierCode> nextCode,
    IHandler<FindSupplierDuplicatesQuery, IReadOnlyList<SupplierDuplicate>> duplicates,
    IHandler<CreateSupplierCommand, SupplierDetail> create,
    IHandler<UpdateSupplierCommand, SupplierDetail> update,
    IHandler<ActivateSupplierCommand, SupplierDetail> activate,
    IHandler<DeactivateSupplierCommand, SupplierDetail> deactivate,
    IHandler<DeleteSupplierCommand, Unit> delete,
    IHandler<RestoreSupplierCommand, SupplierDetail> restore,
    IHandler<GetSupplierPictureQuery, RecordFileContent> picture,
    IHandler<GetSupplierDocumentFileQuery, RecordFileContent> documentFile,
    IHandler<ExportListQuery, RecordFileContent> export) : ErpControllerBase
{
    /// <summary>The suppliers, optionally of one country and of one category (<c>supplierCategoryId</c>: the Manufacturer category lists the company's manufacturers).</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] string? countryCode, [FromQuery] long? supplierCategoryId, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListSuppliersQuery(request.ToPage(), request.Status, countryCode, supplierCategoryId), cancellationToken));

    /// <summary>
    /// The active suppliers the person may see whose ID contains <c>search</c>, at most <c>take</c> (never more than 50), by ID and nothing else: no name, no address, no e-mail; and the
    /// ones named in <c>ids</c> (comma separated) whatever their status. For whoever names suppliers without being shown who they are (the suppliers of an item), whatever they may do
    /// with the supplier list.
    /// </summary>
    [HttpGet("id-options")]
    [Authorize]
    public async Task<IActionResult> IdOptions([FromQuery] string? search, [FromQuery] string? ids, [FromQuery] int? take, CancellationToken cancellationToken) =>
        FromResult(await idOptions.HandleAsync(new ListSupplierIdOptionsQuery(search, IdLists.Parse(ids), take), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] string? countryCode, [FromQuery] long? supplierCategoryId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Suppliers, new ListExportFilters(request.ToPage(), request.Status, null, null, null, CountryCode: countryCode, SupplierCategoryId: supplierCategoryId), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, [FromQuery] string? countryCode, [FromQuery] long? supplierCategoryId, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Suppliers, new ListExportFilters(request.ToPage(), request.Status, null, null, null, CountryCode: countryCode, SupplierCategoryId: supplierCategoryId), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    /// <summary>The ID to propose for a new supplier.</summary>
    [HttpGet("next-code")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Create)]
    public async Task<IActionResult> NextCode(CancellationToken cancellationToken) =>
        FromResult(await nextCode.HandleAsync(new GetNextSupplierCodeQuery(), cancellationToken));

    /// <summary>The suppliers with the same TRN or trade licence number, to warn about before saving.</summary>
    [HttpGet("duplicates")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.View)]
    public async Task<IActionResult> Duplicates([FromQuery] string? taxNumber, [FromQuery] string? tradeLicenceNumber, [FromQuery] long? exceptId, CancellationToken cancellationToken) =>
        FromResult(await duplicates.HandleAsync(new FindSupplierDuplicatesQuery(taxNumber, tradeLicenceNumber, exceptId), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetSupplierQuery(id, includeDeleted), cancellationToken));

    /// <summary>The supplier's picture. It is not public: the application asks for it with the person's token and shows what it gets.</summary>
    [HttpGet("{id:long}/picture")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.View)]
    public async Task<IActionResult> Picture(long id, CancellationToken cancellationToken) =>
        FromResult(await picture.HandleAsync(new GetSupplierPictureQuery(id), cancellationToken), file => this.RecordFile(file, download: false));

    /// <summary>The file of one of the supplier's documents, always as a download.</summary>
    [HttpGet("{id:long}/documents/{documentId:long}/file")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.View)]
    public async Task<IActionResult> DocumentFile(long id, long documentId, CancellationToken cancellationToken) =>
        FromResult(await documentFile.HandleAsync(new GetSupplierDocumentFileQuery(id, documentId), cancellationToken), file => this.RecordFile(file, download: true));

    [HttpPost]
    [RequireBranch]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Create)]
    public async Task<IActionResult> Create([FromBody] SupplierInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateSupplierCommand(input), cancellationToken),
            supplier => CreatedAtAction(nameof(GetById), new { id = supplier.Id }, supplier));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateSupplierInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateSupplierCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await activate.HandleAsync(new ActivateSupplierCommand(id), cancellationToken));

    /// <summary>Switches the supplier off, for a reason that is kept.</summary>
    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Edit)]
    public async Task<IActionResult> Deactivate(long id, [FromBody] DeactivateSupplierInput input, CancellationToken cancellationToken) =>
        FromResult(await deactivate.HandleAsync(new DeactivateSupplierCommand(id, input.Reason), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteSupplierCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Basic.Suppliers.Supplier.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreSupplierCommand(id), cancellationToken));
}
