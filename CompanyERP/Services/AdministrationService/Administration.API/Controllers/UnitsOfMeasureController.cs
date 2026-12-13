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

/// <summary>The units of measure of the working company (<c>/api/v1/procurement/units-of-measure</c>). They belong to the company, so every call needs <c>X-Company-Id</c> and nothing more.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/procurement/units-of-measure")]
public sealed class UnitsOfMeasureController(
    IHandler<ListUnitsOfMeasureQuery, PagedResult<UnitOfMeasureDetail>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<ListUnitOfMeasureOptionsQuery, IReadOnlyList<UnitOfMeasureOption>> options,
    IHandler<GetUnitOfMeasureQuery, UnitOfMeasureDetail> get,
    IHandler<CreateUnitOfMeasureCommand, UnitOfMeasureDetail> create,
    IHandler<UpdateUnitOfMeasureCommand, UnitOfMeasureDetail> update,
    IHandler<SetUnitOfMeasureActiveCommand, UnitOfMeasureDetail> setActive,
    IHandler<DeleteUnitOfMeasureCommand, Unit> delete,
    IHandler<RestoreUnitOfMeasureCommand, UnitOfMeasureDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListUnitsOfMeasureQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>The active ones, for a dropdown. Whoever fills in a form needs them, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListUnitOfMeasureOptionsQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetUnitOfMeasureQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Create)]
    public async Task<IActionResult> Create([FromBody] UnitOfMeasureInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateUnitOfMeasureCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateUnitOfMeasureInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateUnitOfMeasureCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetUnitOfMeasureActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetUnitOfMeasureActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteUnitOfMeasureCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreUnitOfMeasureCommand(id), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.UnitsOfMeasure, new ListExportFilters(request.ToPage(), request.Status, null, null, null), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.UnitsOfMeasure, new ListExportFilters(request.ToPage(), request.Status, null, null, null), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));
}
