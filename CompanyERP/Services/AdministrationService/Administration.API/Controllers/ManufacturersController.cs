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

/// <summary>The manufacturers of the working company (<c>/api/v1/procurement/manufacturers</c>). They belong to the company, so every call needs <c>X-Company-Id</c> and nothing more.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/procurement/manufacturers")]
public sealed class ManufacturersController(
    IHandler<ListManufacturersQuery, PagedResult<ManufacturerDetail>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<ListManufacturerOptionsQuery, IReadOnlyList<ManufacturerOption>> options,
    IHandler<GetManufacturerQuery, ManufacturerDetail> get,
    IHandler<CreateManufacturerCommand, ManufacturerDetail> create,
    IHandler<UpdateManufacturerCommand, ManufacturerDetail> update,
    IHandler<SetManufacturerActiveCommand, ManufacturerDetail> setActive,
    IHandler<DeleteManufacturerCommand, Unit> delete,
    IHandler<RestoreManufacturerCommand, ManufacturerDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListManufacturersQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>
    /// The active manufacturers whose ID, name or other name contains <c>search</c>, at most <c>take</c> (never more than 50), for a dropdown that searches as the person types; and the ones named
    /// in <c>ids</c> (comma separated) whatever their status. Whoever fills in a form needs them, whatever they may do with the list.
    /// </summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options([FromQuery] string? search, [FromQuery] string? ids, [FromQuery] int? take, CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListManufacturerOptionsQuery(search, IdLists.Parse(ids), take), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetManufacturerQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Create)]
    public async Task<IActionResult> Create([FromBody] ManufacturerInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateManufacturerCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateManufacturerInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateManufacturerCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetManufacturerActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetManufacturerActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteManufacturerCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreManufacturerCommand(id), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Manufacturers, new ListExportFilters(request.ToPage(), request.Status, null, null, null), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Manufacturers, new ListExportFilters(request.ToPage(), request.Status, null, null, null), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));
}
