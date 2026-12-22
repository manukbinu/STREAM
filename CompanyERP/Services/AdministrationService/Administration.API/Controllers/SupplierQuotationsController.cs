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
/// What suppliers quote for the working company's RFQs (<c>/api/v1/operations/supplier-quotations</c>, docs/adr/0067): one for each supplier of an RFQ, in versions, made from the supplier's mail or by hand.
/// Every call needs <c>X-Company-Id</c>. A quotation belongs to its RFQ's branch and is seen like it: with a branch selected, that branch's; with none, those of the branches the person may use. One the
/// person may not see is a 404. A supplier appears by its ID and name (docs/adr/0068); the address a mail came from is shown with that mail and nowhere else.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/supplier-quotations")]
public sealed class SupplierQuotationsController(
    IHandler<ListSupplierQuotationsQuery, PagedResult<SupplierQuotationSummary>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<GetSupplierQuotationQuery, SupplierQuotationDetail> get,
    IHandler<ListQuotationRfqOptionsQuery, IReadOnlyList<QuotationRfqOption>> rfqOptions,
    IHandler<ListQuotationSupplierOptionsQuery, IReadOnlyList<QuotationSupplierOption>> supplierOptions,
    IHandler<GetSupplierQuotationDraftQuery, SupplierQuotationDraft> draft,
    IHandler<AddSupplierQuotationCommand, SupplierQuotationDetail> add,
    IHandler<SaveSupplierQuotationCommand, SupplierQuotationDetail> save,
    IHandler<DeleteSupplierQuotationCommand, Unit> delete,
    IHandler<RestoreSupplierQuotationCommand, SupplierQuotationDetail> restore,
    IHandler<CheckSupplierQuotationCommand, SupplierQuotationDetail> check,
    IHandler<ChooseQuotationSupplierCommand, SupplierQuotationDetail> chooseSupplier,
    IHandler<GetSupplierQuotationFileQuery, RecordFileContent> file,
    IHandler<UseQuotationPricesCommand, SupplierQuotationDetail> usePrices) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? supplierId, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListSupplierQuotationsQuery(request.ToPage(), request.Status, rfqId, supplierId), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetSupplierQuotationQuery(id, includeDeleted), cancellationToken));

    /// <summary>The RFQs a quotation can be put in for: the approved and sent ones, by number or title, at most <c>take</c> (never more than 50); and the ones named in <c>ids</c>.</summary>
    [HttpGet("rfq-options")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> RfqOptions([FromQuery] string? search, [FromQuery] string? ids, [FromQuery] int? take, CancellationToken cancellationToken) =>
        FromResult(await rfqOptions.HandleAsync(new ListQuotationRfqOptionsQuery(search, IdLists.Parse(ids), take), cancellationToken));

    /// <summary>The suppliers a quotation can be from, by ID and name: the ones that were asked for the RFQ first. No address, telephone number or contact.</summary>
    [HttpGet("supplier-options")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> SupplierOptions([FromQuery] long? rfqId, [FromQuery] string? search, [FromQuery] string? ids, [FromQuery] int? take, CancellationToken cancellationToken) =>
        FromResult(await supplierOptions.HandleAsync(new ListQuotationSupplierOptionsQuery(rfqId, search, IdLists.Parse(ids), take), cancellationToken));

    /// <summary>What the form for a new quotation starts from: what this supplier was asked for this RFQ.</summary>
    [HttpGet("draft")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Create)]
    public async Task<IActionResult> Draft([FromQuery] long rfqId, [FromQuery] long supplierId, CancellationToken cancellationToken) =>
        FromResult(await draft.HandleAsync(new GetSupplierQuotationDraftQuery(rfqId, supplierId), cancellationToken));

    /// <summary>Puts one in by hand. It belongs to the RFQ's branch, so no branch has to be selected. A supplier that already has one for the RFQ is a 409 (<c>supplier_quotation.already_there</c>).</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Create)]
    public async Task<IActionResult> Create([FromBody] AddSupplierQuotationInput input, CancellationToken cancellationToken) =>
        FromResult(
            await add.HandleAsync(new AddSupplierQuotationCommand(input), cancellationToken),
            quotation => CreatedAtAction(nameof(GetById), new { id = quotation.Id }, quotation));

    /// <summary>Changes what the supplier answered in one version: the latest, or an earlier one that has no prices yet.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] SaveSupplierQuotationInput input, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveSupplierQuotationCommand(id, input), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteSupplierQuotationCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted quotation back, unless another was made for the same RFQ and supplier since.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreSupplierQuotationCommand(id), cancellationToken));

    /// <summary>Says that somebody has looked at what came in.</summary>
    [HttpPost("{id:long}/check")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Edit)]
    public async Task<IActionResult> Check(long id, CancellationToken cancellationToken) =>
        FromResult(await check.HandleAsync(new CheckSupplierQuotationCommand(id), cancellationToken));

    /// <summary>
    /// Says which supplier a quotation is from that came by mail and could not be told. If that supplier has one for the RFQ already the answer is a 409 (<c>supplier_quotation.supplier_has_one</c>), and
    /// with <c>merge</c> the mails move there; the quotation that is answered is then that one.
    /// </summary>
    [HttpPut("{id:long}/supplier")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Edit)]
    public async Task<IActionResult> ChooseSupplier(long id, [FromBody] ChooseQuotationSupplierInput input, CancellationToken cancellationToken) =>
        FromResult(await chooseSupplier.HandleAsync(new ChooseQuotationSupplierCommand(id, input.SupplierId, input.Merge), cancellationToken));

    /// <summary>One of the quotation's files, always as a download.</summary>
    [HttpGet("{id:long}/files/{fileId:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> File(long id, long fileId, CancellationToken cancellationToken) =>
        FromResult(await file.HandleAsync(new GetSupplierQuotationFileQuery(id, fileId), cancellationToken), content => this.RecordFile(content, download: true));

    /// <summary>
    /// Has the prices of a sheet that came by mail put in, when that was not done by itself: into the version the sheet answers, over what is there, or with <c>asNewRevision</c> as a revision of their own.
    /// <c>rowVersion</c> is that of the version the file fills, as it was read: answers that somebody else has changed since are a 409, and stay.
    /// </summary>
    [HttpPost("{id:long}/files/{fileId:long}/prices")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Edit)]
    public async Task<IActionResult> UsePrices(long id, long fileId, [FromBody] UseQuotationPricesInput? input, CancellationToken cancellationToken) =>
        FromResult(await usePrices.HandleAsync(new UseQuotationPricesCommand(id, fileId, input ?? new UseQuotationPricesInput()), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? supplierId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.SupplierQuotations, Filters(request, rfqId, supplierId), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? supplierId, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.SupplierQuotations, Filters(request, rfqId, supplierId), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    private static ListExportFilters Filters(ListRequest request, long? rfqId, long? supplierId) =>
        new(request.ToPage(), request.Status, null, null, null, RfqId: rfqId, SupplierId: supplierId);
}
