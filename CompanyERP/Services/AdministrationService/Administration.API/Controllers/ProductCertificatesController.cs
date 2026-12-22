using Asp.Versioning;
using CompanyERP.Administration.Application.Exports;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Application.Procurement;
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
/// The product certificates of the working company (<c>/api/v1/procurement/product-certificates</c>, docs/adr/0065). They belong to the company, so every call needs <c>X-Company-Id</c> and nothing
/// more.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/procurement/product-certificates")]
public sealed class ProductCertificatesController(
    IHandler<ListProductCertificatesQuery, PagedResult<ProductCertificateDetail>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<ListProductCertificateOptionsQuery, IReadOnlyList<ProductCertificateOption>> options,
    IHandler<GetProductCertificateQuery, ProductCertificateDetail> get,
    IHandler<CreateProductCertificateCommand, ProductCertificateDetail> create,
    IHandler<UpdateProductCertificateCommand, ProductCertificateDetail> update,
    IHandler<SetProductCertificateActiveCommand, ProductCertificateDetail> setActive,
    IHandler<DeleteProductCertificateCommand, Unit> delete,
    IHandler<RestoreProductCertificateCommand, ProductCertificateDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListProductCertificatesQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>
    /// The active certificates a line of an RFQ can ask for. With <c>itemId</c> (or, for an item about to be made, <c>productGroupId</c>) only the ones for that product; with neither, all of them.
    /// Whoever fills in a form needs them, whatever they may do with the list.
    /// </summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options([FromQuery] long? itemId, [FromQuery] long? productGroupId, CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListProductCertificateOptionsQuery(itemId, productGroupId), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetProductCertificateQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Create)]
    public async Task<IActionResult> Create([FromBody] ProductCertificateInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateProductCertificateCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateProductCertificateInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateProductCertificateCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetProductCertificateActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetProductCertificateActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteProductCertificateCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreProductCertificateCommand(id), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.ProductCertificates, new ListExportFilters(request.ToPage(), request.Status, null, null, null), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.ProductCertificates, new ListExportFilters(request.ToPage(), request.Status, null, null, null), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));
}
