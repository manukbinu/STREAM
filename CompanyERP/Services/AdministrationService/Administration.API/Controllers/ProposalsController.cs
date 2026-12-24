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
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// What the working company offers its customers for their RFQs (<c>/api/v1/operations/proposals</c>, docs/adr/0071): one for an RFQ, in versions. Every call needs <c>X-Company-Id</c>. A proposal belongs to its
/// RFQ's branch and is seen like it: with a branch selected, that branch's; with none, those of the branches the person may use. One the person may not see is a 404. It holds what the customer reads and nothing
/// else: whoever has only the rights to this page learns no supplier, cost, charge or profit from it. What happens to all three records of an RFQ together is <see cref="ProposalRoundsController"/>.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/proposals")]
public sealed class ProposalsController(
    IHandler<ListProposalsQuery, PagedResult<ProposalSummary>> list,
    IHandler<ExportListQuery, RecordFileContent> export,
    IHandler<GetProposalQuery, ProposalDetail> get,
    IHandler<ListProposalRfqOptionsQuery, IReadOnlyList<ProposalRfqOption>> rfqOptions,
    IHandler<CreateProposalCommand, ProposalDetail> create,
    IHandler<PreviewProposalQuery, ProposalFigures> preview,
    IHandler<GetProposalDocumentQuery, RecordFileContent> document,
    IHandler<SaveProposalCommand, ProposalDetail> save,
    IHandler<DeleteProposalCommand, Unit> delete,
    IHandler<RestoreProposalCommand, ProposalDetail> restore,
    IHandler<AddProposalFilesCommand, ProposalDetail> addFiles,
    IHandler<RemoveProposalFileCommand, ProposalDetail> removeFile,
    IHandler<GetProposalFileQuery, RecordFileContent> file) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListProposalsQuery(request.ToPage(), request.Status, rfqId, customerId), cancellationToken));

    /// <summary>One proposal with one of its versions: the latest, or the one named by <c>revision</c>.</summary>
    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] int? revision, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetProposalQuery(id, revision, includeDeleted), cancellationToken));

    /// <summary>
    /// The RFQs a proposal can be made for: those whose cost sheet is approved and that have none yet, by number or title, at most <c>take</c> (never more than 50); with <c>proposed=true</c>, the ones that have a
    /// proposal, for the filter of the list; and the ones named in <c>ids</c>, whatever they are, with the proposal they have.
    /// </summary>
    [HttpGet("rfq-options")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.View)]
    public async Task<IActionResult> RfqOptions([FromQuery] string? search, [FromQuery] string? ids, [FromQuery] int? take, [FromQuery] bool proposed, CancellationToken cancellationToken) =>
        FromResult(await rfqOptions.HandleAsync(new ListProposalRfqOptionsQuery(search, IdLists.Parse(ids), take, proposed), cancellationToken));

    /// <summary>Makes the proposal of an RFQ whose cost sheet is approved, as a draft in the RFQ's branch, so no branch has to be selected. An RFQ that has one is a 409 (<c>proposal.already_there</c>).</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Create)]
    public async Task<IActionResult> Create([FromBody] CreateProposalInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateProposalCommand(input), cancellationToken),
            proposal => CreatedAtAction(nameof(GetById), new { id = proposal.Id }, proposal));

    /// <summary>What would come of this input. Nothing is saved: the window asks it as a person types, and calculates nothing itself.</summary>
    [HttpPost("{id:long}/preview")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Edit)]
    public async Task<IActionResult> Preview(long id, [FromBody] ProposalInput input, CancellationToken cancellationToken) =>
        FromResult(await preview.HandleAsync(new PreviewProposalQuery(id, input), cancellationToken));

    /// <summary>
    /// The document the customer gets, as a PDF or an Excel file (<c>format=pdf|xlsx</c>): of the latest version, with the input that is sent along or as it is saved, marked as a draft; or, once that version has
    /// gone to the customer, the very file that was sent. The documents of earlier versions are among the files.
    /// </summary>
    [HttpPost("{id:long}/document")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.View)]
    public async Task<IActionResult> Document(long id, [FromQuery] string? format, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ProposalInput? input, CancellationToken cancellationToken) =>
        FromResult(await document.HandleAsync(new GetProposalDocumentQuery(id, format, input), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>Saves what a person has set in the latest version: all of it before it goes to the customer, and the mail alone after it came back.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] SaveProposalInput input, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveProposalCommand(id, input), cancellationToken));

    /// <summary>Deletes a proposal of which no version ever went to the customer; any other is a 409.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteProposalCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted proposal back, unless another was made for the same RFQ since, or its cost sheet is deleted.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreProposalCommand(id), cancellationToken));

    /// <summary>Puts uploaded files in with the latest version, for the company's own people. The customer is sent the proposal itself and nothing else.</summary>
    [HttpPost("{id:long}/files")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Edit)]
    public async Task<IActionResult> AddFiles(long id, [FromBody] AddProposalFilesInput input, CancellationToken cancellationToken) =>
        FromResult(await addFiles.HandleAsync(new AddProposalFilesCommand(id, input.FileIds), cancellationToken));

    /// <summary>One of the proposal's files, always as a download.</summary>
    [HttpGet("{id:long}/files/{fileId:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.View)]
    public async Task<IActionResult> File(long id, long fileId, CancellationToken cancellationToken) =>
        FromResult(await file.HandleAsync(new GetProposalFileQuery(id, fileId), cancellationToken), content => this.RecordFile(content, download: true));

    /// <summary>Takes a file away that a person put in. What came with a mail, what was sent and the customer's order stay.</summary>
    [HttpDelete("{id:long}/files/{fileId:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Edit)]
    public async Task<IActionResult> RemoveFile(long id, long fileId, CancellationToken cancellationToken) =>
        FromResult(await removeFile.HandleAsync(new RemoveProposalFileCommand(id, fileId), cancellationToken));

    /// <summary>Every row of the list as it is filtered and sorted, as an Excel file or a PDF (<c>format=xlsx|pdf</c>), always as a download. A list with too many rows is refused, never cut short.</summary>
    [HttpGet("export")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Export)]
    public async Task<IActionResult> Export([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Proposals, Filters(request, rfqId, customerId), format, Inline: false), cancellationToken), content => this.GeneratedDocument(content, inline: false));

    /// <summary>The same rows as a PDF shown in the browser, to be printed from there.</summary>
    [HttpGet("print")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Print)]
    public async Task<IActionResult> Print([FromQuery] ListRequest request, [FromQuery] long? rfqId, [FromQuery] long? customerId, CancellationToken cancellationToken) =>
        FromResult(await export.HandleAsync(new ExportListQuery(ExportLists.Proposals, Filters(request, rfqId, customerId), "pdf", Inline: true), cancellationToken), content => this.GeneratedDocument(content, inline: true));

    private static ListExportFilters Filters(ListRequest request, long? rfqId, long? customerId) => new(request.ToPage(), request.Status, null, null, customerId, RfqId: rfqId);
}
