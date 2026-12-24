using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The way of a proposal to the customer and back (<c>/api/v1/operations/proposals/{id}/...</c>, docs/adr/0071): it is sent, revised, sent again, and ends as finalised or as not accepted. A revision and the end
/// act on the price comparison, the cost sheet and the proposal of the RFQ together, in one save; for that the person needs the right to the proposal and no other.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/proposals/{id:long}")]
public sealed class ProposalRoundsController(
    IHandler<SendProposalCommand, ProposalDetail> send,
    IHandler<MarkProposalSentCommand, ProposalDetail> markSent,
    IHandler<AddProposalRevisionCommand, ProposalDetail> addRevision,
    IHandler<RemoveProposalRevisionCommand, ProposalDetail> removeRevision,
    IHandler<FinaliseProposalCommand, ProposalDetail> finalise,
    IHandler<NotAcceptProposalCommand, ProposalDetail> notAccept,
    IHandler<ReopenProposalCommand, ProposalDetail> reopen) : ErpControllerBase
{
    /// <summary>
    /// Saves the input and sends the latest version to the customer, from the organization's mailbox, with its PDF and its Excel file. The <c>stamp</c> is that of the figures the person was looking at; if the
    /// cost sheet says something else by now, the answer is a 409 (<c>proposal.prices_changed</c>) and nothing is sent. Asking twice sends once; one that came back goes out again as a new mail.
    /// </summary>
    [HttpPost("send")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Send)]
    public async Task<IActionResult> Send(long id, [FromBody] SendProposalInput input, CancellationToken cancellationToken) =>
        FromResult(await send.HandleAsync(new SendProposalCommand(id, input), cancellationToken));

    /// <summary>Saves the input and says that a person sends the latest version some other way, such as through the customer's portal. Its documents are made and kept as if it had been mailed.</summary>
    [HttpPost("mark-sent")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Send)]
    public async Task<IActionResult> MarkSent(long id, [FromBody] MarkProposalSentInput input, CancellationToken cancellationToken) =>
        FromResult(await markSent.HandleAsync(new MarkProposalSentCommand(id, input), cancellationToken));

    /// <summary>The customer asked for a change: the next version of the price comparison, the cost sheet and the proposal, each starting as a copy of the last. The cost sheet has to be approved again.</summary>
    [HttpPost("revisions")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Edit)]
    public async Task<IActionResult> AddRevision(long id, [FromBody] AddProposalRevisionInput input, CancellationToken cancellationToken) =>
        FromResult(await addRevision.HandleAsync(new AddProposalRevisionCommand(id, input.Version, input.ChangeNote), cancellationToken));

    /// <summary>Takes the latest revision away from all three, while it has not gone to the customer.</summary>
    [HttpDelete("revisions/{number:int}")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Edit)]
    public async Task<IActionResult> RemoveRevision(long id, int number, [FromQuery] uint? version, CancellationToken cancellationToken) =>
        FromResult(await removeRevision.HandleAsync(new RemoveProposalRevisionCommand(id, number, version), cancellationToken));

    /// <summary>The customer accepted what it was sent last, with the number, the day and the file of its order if there are any. All three records are locked.</summary>
    [HttpPost("finalise")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Finalise)]
    public async Task<IActionResult> Finalise(long id, [FromBody] FinaliseProposalInput input, CancellationToken cancellationToken) =>
        FromResult(await finalise.HandleAsync(new FinaliseProposalCommand(id, input), cancellationToken));

    /// <summary>The customer did not accept it, for a reason. All three records are locked.</summary>
    [HttpPost("not-accepted")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Finalise)]
    public async Task<IActionResult> NotAccepted(long id, [FromBody] ProposalReasonInput input, CancellationToken cancellationToken) =>
        FromResult(await notAccept.HandleAsync(new NotAcceptProposalCommand(id, input), cancellationToken));

    /// <summary>Opens all three again after the end, for a reason: the proposal is with the customer again, and the work goes on with the next revision.</summary>
    [HttpPost("reopen")]
    [HasPermission(PermissionCodes.Operations.Activity.Proposals.Proposal.Reopen)]
    public async Task<IActionResult> Reopen(long id, [FromBody] ProposalReasonInput input, CancellationToken cancellationToken) =>
        FromResult(await reopen.HandleAsync(new ReopenProposalCommand(id, input), cancellationToken));
}
