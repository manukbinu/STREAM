using Asp.Versioning;
using CompanyERP.Administration.Application.Exports;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// What the customers are asked for the items of the working company's RFQs: the selected suppliers' prices, the charges and the profit (<c>/api/v1/operations/cost-sheets</c>, docs/adr/0070): one for an RFQ.
/// Every call needs <c>X-Company-Id</c>. A cost sheet belongs to its RFQ's branch and is seen like it: with a branch selected, that branch's; with none, those of the branches the person may use. One the person may
/// not see is a 404. It is for the company's own people: a supplier appears by its ID and name (docs/adr/0068), never with an address, a telephone number or a contact.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/cost-sheets")]
public sealed class CostSheetsController(
    IHandler<ListCostSheetsQuery, PagedResult<CostSheetSummary>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<ExportCostSheetQuery, RecordFileContent> exportOne,
    IHandler<GetCostSheetQuery, CostSheetDetail> get,
    IHandler<ListCostSheetRfqOptionsQuery, IReadOnlyList<CostSheetRfqOption>> rfqOptions,
    IHandler<CreateCostSheetCommand, CostSheetDetail> create,
    IHandler<PreviewCostSheetQuery, CostSheetFigures> preview,
    IHandler<SaveCostSheetCommand, CostSheetDetail> save,
    IHandler<SubmitCostSheetCommand, CostSheetDetail> submit,
    IHandler<ApproveCostSheetCommand, CostSheetDetail> approve,
    IHandler<ReturnCostSheetCommand, CostSheetDetail> returnIt,
    IHandler<ReopenCostSheetCommand, CostSheetDetail> reopen,
    IHandler<DeleteCostSheetCommand, Unit> delete,
    IHandler<RestoreCostSheetCommand, CostSheetDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListCostSheetsQuery(request.ToPage(), request.Status, rfqId, customerId), cancellationToken));

    /// <summary>One cost sheet: its latest version, or with <c>revision</c> an earlier one, as it was when it was approved.</summary>
    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, [FromQuery] int? revision, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetCostSheetQuery(id, includeDeleted, revision), cancellationToken));

    /// <summary>
    /// The RFQs a cost sheet can be made for: those whose price comparison is completed and that have none yet, by number or title, at most <c>take</c> (never more than 50); with <c>costed=true</c>, the ones that
    /// have a cost sheet, for the filter of the list; and the ones named in <c>ids</c>, whatever they are, with the cost sheet they have.
    /// </summary>
    [HttpGet("rfq-options")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.View)]
    public async Task<IActionResult> RfqOptions([FromQuery] string? search, [FromQuery] string? ids, [FromQuery] int? take, [FromQuery] bool costed, CancellationToken cancellationToken) =>
        FromResult(await rfqOptions.HandleAsync(new ListCostSheetRfqOptionsQuery(search, IdLists.Parse(ids), take, costed), cancellationToken));

    /// <summary>Makes the cost sheet of an RFQ whose prices have been compared, as a draft in the RFQ's branch, so no branch has to be selected. An RFQ that has one is a 409 (<c>cost_sheet.already_there</c>).</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Create)]
    public async Task<IActionResult> Create([FromBody] CreateCostSheetInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateCostSheetCommand(input), cancellationToken),
            sheet => CreatedAtAction(nameof(GetById), new { id = sheet.Id }, sheet));

    /// <summary>What would come of this input. Nothing is saved: the window asks it as a person types, and calculates nothing itself.</summary>
    [HttpPost("{id:long}/preview")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Edit)]
    public async Task<IActionResult> Preview(long id, [FromBody] CostSheetInput input, CancellationToken cancellationToken) =>
        FromResult(await preview.HandleAsync(new PreviewCostSheetQuery(id, input), cancellationToken));

    /// <summary>Saves what a person has set in a draft, or in one that was sent back.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] SaveCostSheetInput input, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveCostSheetCommand(id, input), cancellationToken));

    /// <summary>
    /// Saves the input and hands the cost sheet to the people who approve cost sheets (Operations, RFQ Settings). The <c>stamp</c> is that of the figures the person was looking at; if the price comparison says
    /// something else by now, the answer is a 409 (<c>cost_sheet.costs_changed</c>) and nothing is saved.
    /// </summary>
    [HttpPost("{id:long}/submit")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Edit)]
    public async Task<IActionResult> Submit(long id, [FromBody] SubmitCostSheetInput input, CancellationToken cancellationToken) =>
        FromResult(await submit.HandleAsync(new SubmitCostSheetCommand(id, input), cancellationToken));

    /// <summary>One of the people who approve cost sheets accepts it. Whether the caller is one of them is decided by the role they hold, not by a permission: anybody else gets <c>cost_sheet.not_an_approver</c>.</summary>
    [HttpPost("{id:long}/approve")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.View)]
    public async Task<IActionResult> Approve(long id, [FromBody] CostSheetVersionInput input, CancellationToken cancellationToken) =>
        FromResult(await approve.HandleAsync(new ApproveCostSheetCommand(id, input.Version), cancellationToken));

    /// <summary>One of the people who approve cost sheets sends it back, saying why.</summary>
    [HttpPost("{id:long}/return")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.View)]
    public async Task<IActionResult> Return(long id, [FromBody] ReturnCostSheetInput input, CancellationToken cancellationToken) =>
        FromResult(await returnIt.HandleAsync(new ReturnCostSheetCommand(id, input.Version, input.Reason), cancellationToken));

    /// <summary>Takes a submitted or approved cost sheet back to change it: it is a draft again, follows the price comparison, and has to be approved again.</summary>
    [HttpPost("{id:long}/change-again")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Edit)]
    public async Task<IActionResult> ChangeAgain(long id, [FromBody] CostSheetVersionInput input, CancellationToken cancellationToken) =>
        FromResult(await reopen.HandleAsync(new ReopenCostSheetCommand(id, input.Version), cancellationToken));

    /// <summary>Deletes a cost sheet that is a draft or was sent back; one that is waiting for approval or approved is a 409.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteCostSheetCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted cost sheet back, unless another was made for the same RFQ since, or its price comparison is deleted.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreCostSheetCommand(id), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.CostSheets, Filters(request, rfqId, customerId), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.CostSheets, Filters(request, rfqId, customerId), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    /// <summary>One cost sheet with its costs and profit, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. It is for the company's own people, never for the customer.</summary>
    [HttpGet("{id:long}/export")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Export)]
    public async Task<IActionResult> ExportOne(long id, [FromQuery] string? format, [FromQuery] int? revision, CancellationToken cancellationToken) =>
        FromResult(await exportOne.HandleAsync(new ExportCostSheetQuery(id, format, Inline: false, revision), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>One cost sheet as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("{id:long}/print")]
    [HasPermission(PermissionCodes.Operations.Activity.CostSheets.CostSheet.Print)]
    public async Task<IActionResult> PrintOne(long id, [FromQuery] int? revision, CancellationToken cancellationToken) =>
        FromResult(await exportOne.HandleAsync(new ExportCostSheetQuery(id, "pdf", Inline: true, revision), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    private static ListExportFilters Filters(ListRequest request, long? rfqId, long? customerId) => new(request.ToPage(), request.Status, null, null, customerId, RfqId: rfqId);
}
