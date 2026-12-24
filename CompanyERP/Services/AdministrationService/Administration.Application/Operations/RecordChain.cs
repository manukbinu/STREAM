using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>One version of a price comparison or a cost sheet, for choosing which one to look at.</summary>
/// <param name="Number">0 for the original, then 1, 2 and so on.</param>
/// <param name="SettledAt">When it was completed, or approved; null while it can be changed.</param>
public sealed record RecordVersion(int Number, DateTimeOffset? SettledAt, string? SettledByName);

/// <summary>One of the records that belong together: the RFQ, and what was made from it one after another.</summary>
/// <param name="Kind"><c>rfq</c>, <c>price_comparison</c>, <c>cost_sheet</c> or <c>proposal</c>.</param>
/// <param name="Status">Where it stands, in the words of its own list.</param>
public sealed record RecordStep(string Kind, long Id, string Number, string Status);

/// <summary>
/// The RFQ, its price comparison, its cost sheet and its proposal, in the order the work runs, for the windows that lead from one to the other. A person is told of a record only if they hold the right to view that kind: one
/// who may not is not even told that it is there.
/// </summary>
internal sealed class RecordChain(IAdministrationDb db, ICallerSecurity caller)
{
    public const string Rfq = "rfq";
    public const string PriceComparison = "price_comparison";
    public const string CostSheet = "cost_sheet";
    public const string Proposal = "proposal";

    public async Task<IReadOnlyList<RecordStep>> OfAsync(long rfqId, CancellationToken cancellationToken)
    {
        var steps = new List<RecordStep>();
        if (caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)
            && await db.Rfqs.AsNoTracking().Where(rfq => rfq.Id == rfqId).Select(rfq => new { rfq.Id, rfq.Number, rfq.Status }).FirstOrDefaultAsync(cancellationToken) is { } asked)
        {
            steps.Add(new RecordStep(Rfq, asked.Id, asked.Number, RfqErrorsOf.Wire(asked.Status)));
        }

        if (caller.Allows(PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.View)
            && await db.PriceComparisons.AsNoTracking().Where(comparison => comparison.RfqId == rfqId).Select(comparison => new { comparison.Id, comparison.Number, comparison.Status, comparison.ClosedAs }).FirstOrDefaultAsync(cancellationToken) is { } compared)
        {
            steps.Add(new RecordStep(PriceComparison, compared.Id, compared.Number, ComparisonWire.Of(compared.Status, compared.ClosedAs)));
        }

        if (caller.Allows(PermissionCodes.Operations.Activity.CostSheets.CostSheet.View)
            && await db.CostSheets.AsNoTracking().Where(sheet => sheet.RfqId == rfqId).Select(sheet => new { sheet.Id, sheet.Number, sheet.Status, sheet.ClosedAs }).FirstOrDefaultAsync(cancellationToken) is { } costed)
        {
            steps.Add(new RecordStep(CostSheet, costed.Id, costed.Number, CostSheetWire.Of(costed.Status, costed.ClosedAs)));
        }

        if (caller.Allows(PermissionCodes.Operations.Activity.Proposals.Proposal.View)
            && await db.Proposals.AsNoTracking().Where(proposal => proposal.RfqId == rfqId).Select(proposal => new { proposal.Id, proposal.Number, proposal.Status }).FirstOrDefaultAsync(cancellationToken) is { } proposed)
        {
            steps.Add(new RecordStep(Proposal, proposed.Id, proposed.Number, ProposalWire.Of(proposed.Status)));
        }

        return steps;
    }
}
