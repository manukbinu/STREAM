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
/// The RFQs customers sent the working company (<c>/api/v1/operations/rfqs</c>). Every call needs <c>X-Company-Id</c>; making one also needs a branch, which the RFQ then belongs to.
/// An RFQ is only ever seen in its own branch: with a branch selected, that branch's RFQs; with none, those of the branches the person may use. An RFQ the person may not see is a 404.
/// A supplier appears here by its ID and name (docs/adr/0068), and never with an address, a telephone number or a contact.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfqs")]
public sealed class RfqsController(
    IHandler<ListRfqsQuery, PagedResult<RfqSummary>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<ExportRfqQuery, RecordFileContent> exportOne,
    IHandler<GetRfqQuery, RfqDetail> get,
    IHandler<GetRfqItemSuppliersQuery, RfqLineSupply> itemSuppliers,
    IHandler<GetEnquirySenderQuery, EnquirySender> enquirySender,
    IHandler<CreateRfqCommand, RfqDetail> create,
    IHandler<UpdateRfqCommand, RfqDetail> update,
    IHandler<DeleteRfqCommand, Unit> delete,
    IHandler<RestoreRfqCommand, RfqDetail> restore,
    IHandler<SubmitRfqCommand, RfqDetail> submit,
    IHandler<ApproveRfqCommand, RfqDetail> approve,
    IHandler<ReturnRfqCommand, RfqDetail> returnIt,
    IHandler<GetRfqFileQuery, RecordFileContent> file) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] long? customerId, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListRfqsQuery(request.ToPage(), request.Status, customerId), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetRfqQuery(id, includeDeleted), cancellationToken));

    /// <summary>The suppliers an enquiry for an item goes to, by ID and name, for a line whose item has just been chosen.</summary>
    [HttpGet("item-suppliers/{itemId:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> ItemSuppliers(long itemId, [FromQuery] string? manufacturerName, [FromQuery] string? manufacturerNumber, CancellationToken cancellationToken) =>
        FromResult(await itemSuppliers.HandleAsync(new GetRfqItemSuppliersQuery(itemId, manufacturerName, manufacturerNumber), cancellationToken));

    /// <summary>The mailbox enquiries and revisions leave from, the organization's own, and whether anything can be sent from it now.</summary>
    [HttpGet("enquiry-sender")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> EnquirySender(CancellationToken cancellationToken) =>
        FromResult(await enquirySender.HandleAsync(new GetEnquirySenderQuery(), cancellationToken));

    /// <summary>One of the RFQ's files (the customer's PDF or Excel sheet), always as a download.</summary>
    [HttpGet("{id:long}/files/{fileId:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> File(long id, long fileId, CancellationToken cancellationToken) =>
        FromResult(await file.HandleAsync(new GetRfqFileQuery(id, fileId), cancellationToken), content => this.RecordFile(content, download: true));

    [HttpPost]
    [RequireBranch]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Create)]
    public async Task<IActionResult> Create([FromBody] RfqInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateRfqCommand(input), cancellationToken),
            rfq => CreatedAtAction(nameof(GetById), new { id = rfq.Id }, rfq));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateRfqInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateRfqCommand(id, input.Version, input), cancellationToken));

    /// <summary>Deletes an RFQ that is still a draft or has been returned; one that others rely on is a 409.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteRfqCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreRfqCommand(id), cancellationToken));

    /// <summary>Hands the RFQ to the people who approve RFQs. It must be complete, and somebody must be chosen to approve it (Operations, RFQ Settings).</summary>
    [HttpPost("{id:long}/submit")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Edit)]
    public async Task<IActionResult> Submit(long id, [FromBody] SubmitRfqInput input, CancellationToken cancellationToken) =>
        FromResult(await submit.HandleAsync(new SubmitRfqCommand(id, input.Version), cancellationToken));

    /// <summary>One of the people who approve RFQs accepts it. Whether the caller is one of them is decided by the role they hold, not by a permission: anybody else gets <c>rfq.not_an_approver</c>.</summary>
    [HttpPost("{id:long}/approve")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> Approve(long id, CancellationToken cancellationToken) =>
        FromResult(await approve.HandleAsync(new ApproveRfqCommand(id), cancellationToken));

    /// <summary>One of the people who approve RFQs sends it back, saying why.</summary>
    [HttpPost("{id:long}/return")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> Return(long id, [FromBody] ReturnRfqInput input, CancellationToken cancellationToken) =>
        FromResult(await returnIt.HandleAsync(new ReturnRfqCommand(id, input.Reason), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] long? customerId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Rfqs, new ListExportFilters(request.ToPage(), request.Status, null, null, customerId), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, [FromQuery] long? customerId, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Rfqs, new ListExportFilters(request.ToPage(), request.Status, null, null, customerId), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    /// <summary>One RFQ with its lines as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. Suppliers appear by their IDs and names.</summary>
    [HttpGet("{id:long}/export")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Export)]
    public async Task<IActionResult> ExportOne(long id, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await exportOne.HandleAsync(new ExportRfqQuery(id, format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>One RFQ as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("{id:long}/print")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Print)]
    public async Task<IActionResult> PrintOne(long id, CancellationToken cancellationToken) =>
        FromResult(await exportOne.HandleAsync(new ExportRfqQuery(id, "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));
}
