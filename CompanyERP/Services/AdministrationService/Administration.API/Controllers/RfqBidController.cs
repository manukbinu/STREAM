using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The bid of an RFQ (<c>/api/v1/operations/rfqs/{id}/...</c>, docs/adr/0059): the answers and fixed documents of the Technical details and Bidder ICV tabs, and the principal's part with its documents. It is
/// open to change in every status of a live RFQ, each part against a version of its own (never the RFQ's), so saving it never makes a window that holds the RFQ, or the plan of its suppliers, out of date. The
/// answers of the first two tabs come with the RFQ's own detail; the principal's part has a right of its own and its own addresses, so that what a principal quoted is read only by those who may.
/// A principal's document is never told of by the name it was uploaded with.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfqs/{id:long}")]
public sealed class RfqBidController(
    IHandler<SaveRfqBidCommand, RfqBidDetail> saveBid,
    IHandler<GetRfqPrincipalQuery, RfqPrincipalDetail> getPrincipal,
    IHandler<SaveRfqPrincipalCommand, RfqPrincipalDetail> savePrincipal,
    IHandler<GetRfqBidDocumentFileQuery, RecordFileContent> bidFile,
    IHandler<GetRfqPrincipalDocumentFileQuery, RecordFileContent> principalFile) : ErpControllerBase
{
    /// <summary>Saves the ten answers and the fixed documents of the bid, in any status of the RFQ. A stale version is a 409.</summary>
    [HttpPut("bid")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Edit)]
    public async Task<IActionResult> SaveBid(long id, [FromBody] RfqBidInput input, CancellationToken cancellationToken) =>
        FromResult(await saveBid.HandleAsync(new SaveRfqBidCommand(id, input), cancellationToken));

    /// <summary>One of the eight fixed documents of the bid, always as a download.</summary>
    [HttpGet("bid-documents/{documentId:long}/file")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> BidDocumentFile(long id, long documentId, CancellationToken cancellationToken) =>
        FromResult(await bidFile.HandleAsync(new GetRfqBidDocumentFileQuery(id, documentId), cancellationToken), content => this.RecordFile(content, download: true));

    /// <summary>The principal's part of the bid: three answers and the documents, which have no file names. For whoever holds the right to the principal's documents.</summary>
    [HttpGet("principal")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.View)]
    public async Task<IActionResult> GetPrincipal(long id, CancellationToken cancellationToken) =>
        FromResult(await getPrincipal.HandleAsync(new GetRfqPrincipalQuery(id), cancellationToken));

    /// <summary>Saves the principal's part: its three answers and its documents (the whole list, in order). A stale version is a 409.</summary>
    [HttpPut("principal")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.Edit)]
    public async Task<IActionResult> SavePrincipal(long id, [FromBody] RfqPrincipalInput input, CancellationToken cancellationToken) =>
        FromResult(await savePrincipal.HandleAsync(new SaveRfqPrincipalCommand(id, input), cancellationToken));

    /// <summary>One of the principal's documents, always as a download, under a name made of the RFQ's number and the document's type.</summary>
    [HttpGet("principal/documents/{documentId:long}/file")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.View)]
    public async Task<IActionResult> PrincipalDocumentFile(long id, long documentId, CancellationToken cancellationToken) =>
        FromResult(await principalFile.HandleAsync(new GetRfqPrincipalDocumentFileQuery(id, documentId), cancellationToken), content => this.RecordFile(content, download: true));
}
