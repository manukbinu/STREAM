using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Application.Exports;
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
/// The items of the working company (<c>/api/v1/procurement/items</c>). Items belong to the company, not to a branch, so every call needs <c>X-Company-Id</c> and nothing more.
/// A supplier appears here only by its ID, never by its name.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/procurement/items")]
public sealed class ItemsController(
    IHandler<ListItemsQuery, PagedResult<ItemSummary>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<ListItemOptionsQuery, IReadOnlyList<ItemOption>> options,
    IHandler<GetItemQuery, ItemDetail> get,
    IHandler<GetNextItemCodeQuery, NextItemCode> nextCode,
    IHandler<GetItemSuppliersQuery, ItemSupplierResolution> suppliers,
    IHandler<ListSupplierManufacturersQuery, IReadOnlyList<ManufacturerOption>> supplierManufacturers,
    IHandler<CreateItemCommand, ItemDetail> create,
    IHandler<UpdateItemCommand, ItemDetail> update,
    IHandler<SetItemActiveCommand, ItemDetail> setActive,
    IHandler<DeleteItemCommand, Unit> delete,
    IHandler<RestoreItemCommand, ItemDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] long? productGroupId, [FromQuery] long? manufacturerId, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListItemsQuery(request.ToPage(), request.Status, productGroupId, manufacturerId), cancellationToken));

    /// <summary>
    /// The active items that match <c>search</c> (their ID, name, part number or a customer's number for them), at most <c>take</c> of them (50 by default, 100 at most), for whoever picks an
    /// item on another record. Open to every signed-in person, as the other lists to choose from are.
    /// </summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options([FromQuery] string? search, [FromQuery] int? take, CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListItemOptionsQuery(search, take), cancellationToken));

    /// <summary>The item ID to propose for a new item.</summary>
    [HttpGet("next-code")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Create)]
    public async Task<IActionResult> NextCode(CancellationToken cancellationToken) =>
        FromResult(await nextCode.HandleAsync(new GetNextItemCodeQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetItemQuery(id, includeDeleted), cancellationToken));

    /// <summary>The suppliers an enquiry for the item goes to (by ID only), and whether they were found through the item, its manufacturer, its sub group or its main group.</summary>
    [HttpGet("{id:long}/suppliers")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.View)]
    public async Task<IActionResult> Suppliers(long id, CancellationToken cancellationToken) =>
        FromResult(await suppliers.HandleAsync(new GetItemSuppliersQuery(id), cancellationToken));

    /// <summary>
    /// The manufacturers a supplier deals in, for choosing what the supplier is approved for on an item. The supplier is named by the ID the caller already has; nothing about it is shown. A
    /// supplier the person may not see is not found.
    /// </summary>
    [HttpGet("suppliers/{supplierId:long}/manufacturers")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.View)]
    public async Task<IActionResult> SupplierManufacturers(long supplierId, CancellationToken cancellationToken) =>
        FromResult(await supplierManufacturers.HandleAsync(new ListSupplierManufacturersQuery(supplierId), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Create)]
    public async Task<IActionResult> Create([FromBody] ItemInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateItemCommand(input), cancellationToken),
            item => CreatedAtAction(nameof(GetById), new { id = item.Id }, item));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateItemInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateItemCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetItemActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetItemActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteItemCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreItemCommand(id), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] long? productGroupId, [FromQuery] long? manufacturerId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Items, new ListExportFilters(request.ToPage(), request.Status, productGroupId, manufacturerId, null), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Procurement.Basic.Items.Item.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, [FromQuery] long? productGroupId, [FromQuery] long? manufacturerId, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Items, new ListExportFilters(request.ToPage(), request.Status, productGroupId, manufacturerId, null), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));
}
