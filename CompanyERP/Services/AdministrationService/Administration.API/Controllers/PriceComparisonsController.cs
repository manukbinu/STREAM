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
/// The suppliers' prices for the working company's RFQs side by side, and which supplier is selected for each item (<c>/api/v1/operations/price-comparisons</c>, docs/adr/0069): one for an RFQ. Every call needs
/// <c>X-Company-Id</c>. A comparison belongs to its RFQ's branch and is seen like it: with a branch selected, that branch's; with none, those of the branches the person may use. One the person may not see is
/// a 404. A supplier appears by its ID and name (docs/adr/0068), never with an address, a telephone number or a contact.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/price-comparisons")]
public sealed class PriceComparisonsController(
    IHandler<ListPriceComparisonsQuery, PagedResult<PriceComparisonSummary>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<ExportPriceComparisonQuery, RecordFileContent> exportOne,
    IHandler<GetPriceComparisonQuery, PriceComparisonDetail> get,
    IHandler<ListComparisonRfqOptionsQuery, IReadOnlyList<ComparisonRfqOption>> rfqOptions,
    IHandler<CreatePriceComparisonCommand, PriceComparisonDetail> create,
    IHandler<PreviewPriceComparisonQuery, ComparisonFigures> preview,
    IHandler<SavePriceComparisonCommand, PriceComparisonDetail> save,
    IHandler<CompletePriceComparisonCommand, PriceComparisonDetail> complete,
    IHandler<ReopenPriceComparisonCommand, PriceComparisonDetail> reopen,
    IHandler<DeletePriceComparisonCommand, Unit> delete,
    IHandler<RestorePriceComparisonCommand, PriceComparisonDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListPriceComparisonsQuery(request.ToPage(), request.Status, rfqId, customerId), cancellationToken));

    /// <summary>One comparison: its latest version, or with <c>revision</c> an earlier one, as it was when it was completed.</summary>
    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, [FromQuery] int? revision, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetPriceComparisonQuery(id, includeDeleted, revision), cancellationToken));

    /// <summary>
    /// The RFQs whose prices can be compared: approved or sent, with a price from at least one supplier and no comparison yet, by number or title, at most <c>take</c> (never more than 50); with
    /// <c>compared=true</c>, the ones that have a comparison, for the filter of the list; and the ones named in <c>ids</c>, whatever they are, with the comparison they have.
    /// </summary>
    [HttpGet("rfq-options")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.View)]
    public async Task<IActionResult> RfqOptions([FromQuery] string? search, [FromQuery] string? ids, [FromQuery] int? take, [FromQuery] bool compared, CancellationToken cancellationToken) =>
        FromResult(await rfqOptions.HandleAsync(new ListComparisonRfqOptionsQuery(search, IdLists.Parse(ids), take, compared), cancellationToken));

    /// <summary>Makes the comparison of an RFQ, as a draft in the RFQ's branch, so no branch has to be selected. An RFQ that has one is a 409 (<c>price_comparison.already_there</c>).</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Create)]
    public async Task<IActionResult> Create([FromBody] CreatePriceComparisonInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreatePriceComparisonCommand(input), cancellationToken),
            comparison => CreatedAtAction(nameof(GetById), new { id = comparison.Id }, comparison));

    /// <summary>What would come of this input, for a draft. Nothing is saved: the window asks it as a person selects and types, and calculates nothing itself.</summary>
    [HttpPost("{id:long}/preview")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Edit)]
    public async Task<IActionResult> Preview(long id, [FromBody] ComparisonInput input, CancellationToken cancellationToken) =>
        FromResult(await preview.HandleAsync(new PreviewPriceComparisonQuery(id, input), cancellationToken));

    /// <summary>Saves what a person has decided in a draft.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] SavePriceComparisonInput input, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SavePriceComparisonCommand(id, input), cancellationToken));

    /// <summary>
    /// Saves the input and completes the comparison: the prices are kept as they stand. The <c>stamp</c> is that of the figures the person was looking at; if a supplier's price is another by now, the answer is a
    /// 409 (<c>price_comparison.prices_changed</c>) and nothing is saved. What was pointed out has to be confirmed with <c>acknowledged</c>.
    /// </summary>
    [HttpPost("{id:long}/complete")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Edit)]
    public async Task<IActionResult> Complete(long id, [FromBody] CompletePriceComparisonInput input, CancellationToken cancellationToken) =>
        FromResult(await complete.HandleAsync(new CompletePriceComparisonCommand(id, input), cancellationToken));

    /// <summary>Takes a completed comparison back to change it: it is a draft again and follows the suppliers' quotations.</summary>
    [HttpPost("{id:long}/change-again")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Edit)]
    public async Task<IActionResult> ChangeAgain(long id, CancellationToken cancellationToken) =>
        FromResult(await reopen.HandleAsync(new ReopenPriceComparisonCommand(id), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeletePriceComparisonCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted comparison back, unless another was made for the same RFQ since.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestorePriceComparisonCommand(id), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.PriceComparisons, Filters(request, rfqId, customerId), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.PriceComparisons, Filters(request, rfqId, customerId), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    /// <summary>One comparison with every supplier's prices, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. It is for the company's own people. A PDF takes at most 8 suppliers.</summary>
    [HttpGet("{id:long}/export")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Export)]
    public async Task<IActionResult> ExportOne(long id, [FromQuery] string? format, [FromQuery] int? revision, CancellationToken cancellationToken) =>
        FromResult(await exportOne.HandleAsync(new ExportPriceComparisonQuery(id, format, Inline: false, revision), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>One comparison as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("{id:long}/print")]
    [HasPermission(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Print)]
    public async Task<IActionResult> PrintOne(long id, [FromQuery] int? revision, CancellationToken cancellationToken) =>
        FromResult(await exportOne.HandleAsync(new ExportPriceComparisonQuery(id, "pdf", Inline: true, revision), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    private static ListExportFilters Filters(ListRequest request, long? rfqId, long? customerId) => new(request.ToPage(), request.Status, null, null, customerId, RfqId: rfqId);
}
