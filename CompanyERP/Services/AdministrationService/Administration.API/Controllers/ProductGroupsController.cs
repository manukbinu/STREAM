using Asp.Versioning;
using CompanyERP.Administration.Application.Exports;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The product groups of the working company (<c>/api/v1/procurement/product-groups</c>): main groups, sub groups and product groups in one list. They belong to the company, so every
/// call needs <c>X-Company-Id</c> and nothing more. A customer's list is loaded from an Excel file (<c>POST import</c>).
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/procurement/product-groups")]
public sealed class ProductGroupsController(
    IHandler<ListProductGroupsQuery, PagedResult<ProductGroupDetail>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<ListProductGroupOptionsQuery, IReadOnlyList<ProductGroupOption>> options,
    IHandler<GetProductGroupQuery, ProductGroupDetail> get,
    IHandler<CreateProductGroupCommand, ProductGroupDetail> create,
    IHandler<UpdateProductGroupCommand, ProductGroupDetail> update,
    IHandler<SetProductGroupActiveCommand, ProductGroupDetail> setActive,
    IHandler<DeleteProductGroupCommand, Unit> delete,
    IHandler<RestoreProductGroupCommand, ProductGroupDetail> restore,
    IHandler<ImportProductGroupsCommand, ProductGroupImportResult> import) : RecordFileUploadController
{
    /// <param name="level"><c>all</c>, <c>main</c>, <c>sub</c> or <c>product</c>.</param>
    /// <param name="mainGroupId">A main group: only it and what sits under it.</param>
    [HttpGet]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] string? level, [FromQuery] long? mainGroupId, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListProductGroupsQuery(request.ToPage(), request.Status, level, mainGroupId), cancellationToken));

    /// <summary>The active ones of a kind (<c>level</c>: <c>main</c>, <c>sub</c> or <c>product</c>; by default the main and the sub groups), for a dropdown. Whoever fills in a form needs them, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options([FromQuery] string? level, CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListProductGroupOptionsQuery(level), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetProductGroupQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Create)]
    public async Task<IActionResult> Create([FromBody] ProductGroupInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateProductGroupCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateProductGroupInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateProductGroupCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetProductGroupActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetProductGroupActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteProductGroupCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreProductGroupCommand(id), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] string? level, [FromQuery] long? mainGroupId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.ProductGroups, new ListExportFilters(request.ToPage(), request.Status, null, null, null, level, mainGroupId), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, [FromQuery] string? level, [FromQuery] long? mainGroupId, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.ProductGroups, new ListExportFilters(request.ToPage(), request.Status, null, null, null, level, mainGroupId), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    /// <summary>
    /// Loads a customer's list of product groups from an Excel file (<c>multipart</c>, one part <c>file</c>). With <c>commit=false</c> (the default) nothing is saved and the answer says what
    /// loading it would do; with <c>commit=true</c> it is saved, all or nothing. Adding takes the right to add product groups; a list that also changes groups the company has takes the
    /// right to change them. The file is not kept.
    /// </summary>
    [HttpPost("import")]
    [HasPermission(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Create)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, ValueCountLimit = 8, MultipartHeadersCountLimit = 16)]
    [ReadsTheFormItself]
    public Task<IActionResult> Import([FromQuery] bool commit, CancellationToken cancellationToken) =>
        ReceiveAsync(
            RecordFileRules.ProductGroupLists,
            (purpose, fileName, content) => import.HandleAsync(new ImportProductGroupsCommand(purpose, fileName, content, commit), cancellationToken),
            cancellationToken,
            result => Ok(result));
}
