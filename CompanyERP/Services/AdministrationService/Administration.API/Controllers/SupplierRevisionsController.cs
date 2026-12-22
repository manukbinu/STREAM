using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The revisions of a supplier's quotation (<c>/api/v1/operations/supplier-quotations/{id}/revisions</c>, docs/adr/0067): asking the supplier again, about anything it was asked, with a new sheet. A revision
/// needs no approval and never changes the RFQ. Making one that is to be sent, and sending it, take the right to send enquiries; one that is only recorded takes the right to change quotations. Which it is
/// stands in the body, so those are judged by the handlers.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/supplier-quotations/{id:long}")]
public sealed class SupplierRevisionsController(
    IHandler<GetQuotationRevisionDraftQuery, QuotationRevisionDraft> draft,
    IHandler<AddQuotationRevisionCommand, AddedQuotationRevisions> add,
    IHandler<SendQuotationRevisionCommand, SupplierQuotationDetail> send,
    IHandler<RemoveQuotationRevisionCommand, RemovedQuotationRevision> remove,
    IHandler<GetQuotationSheetQuery, RecordFileContent> sheet) : ErpControllerBase
{
    /// <summary>What the window for a new revision starts from: the latest version, words to start with, and the other suppliers that could get the same changes.</summary>
    [HttpGet("revision-draft")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> Draft(long id, CancellationToken cancellationToken) =>
        FromResult(await draft.HandleAsync(new GetQuotationRevisionDraftQuery(id), cancellationToken));

    /// <summary>
    /// Makes the next revision, and the same one for each other supplier that is named. Nothing is sent here: the answer lists what was made, and each is sent with a request of its own, so that what one mail
    /// service says about one supplier is told apart from the rest.
    /// </summary>
    [HttpPost("revisions")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> Add(long id, [FromBody] AddQuotationRevisionInput input, CancellationToken cancellationToken) =>
        FromResult(await add.HandleAsync(new AddQuotationRevisionCommand(id, input), cancellationToken));

    /// <summary>
    /// Sends one revision to its supplier, from the organization's mailbox. Answers the quotation as it then is; a refusal by the mail service is an error with its words (no address in them).
    /// </summary>
    [HttpPost("revisions/{number:int}/send")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> Send(long id, int number, [FromBody] SendQuotationRevisionInput? input, CancellationToken cancellationToken) =>
        FromResult(await send.HandleAsync(new SendQuotationRevisionCommand(id, number, input?.AcknowledgeWarnings ?? false), cancellationToken));

    /// <summary>Takes the latest revision away, while it has not been sent and nothing has come back for it.</summary>
    [HttpDelete("revisions/{number:int}")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> Remove(long id, int number, CancellationToken cancellationToken) =>
        FromResult(await remove.HandleAsync(new RemoveQuotationRevisionCommand(id, number), cancellationToken));

    /// <summary>The sheet of one version, as <c>xlsx</c> or <c>pdf</c>, always as a download. Once sent, it is the very file that was sent.</summary>
    [HttpGet("revisions/{number:int}/sheet")]
    [HasPermission(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View)]
    public async Task<IActionResult> Sheet(long id, int number, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await sheet.HandleAsync(new GetQuotationSheetQuery(id, number, format), cancellationToken), content => this.RecordFile(content, download: true));
}
