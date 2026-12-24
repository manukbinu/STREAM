using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Whether the RFQs of the company still use something that belongs to Procurement. A unit of measure or an item that a line names cannot be deleted, as one that an item names
/// cannot: it is made inactive instead. Every branch's RFQs count, not only the ones the person can see, and only the ones that are not deleted.
/// </summary>
internal static class RfqUse
{
    public static async Task<bool> UsesUnitAsync(this IAdministrationDb db, long unitId, CancellationToken cancellationToken)
    {
        var rfqs = db.AcrossBranches<Rfq>();
        return await db.RfqLines.AnyAsync(line => line.UnitId == unitId && rfqs.Any(rfq => rfq.Id == line.RfqId), cancellationToken)
            || await QuotationLinesInUse(db).AnyAsync(line => line.UnitId == unitId, cancellationToken)
            || await ComparisonLinesInUse(db).AnyAsync(line => line.UnitId == unitId, cancellationToken);
    }

    /// <summary>The items of the versions of every supplier quotation that is there, whichever branch it is of: a revision can ask for an item, or in a unit, that the RFQ itself does not name.</summary>
    private static IQueryable<SupplierQuotationLine> QuotationLinesInUse(IAdministrationDb db)
    {
        var quotations = db.AcrossBranches<SupplierQuotation>();
        return db.SupplierQuotationLines.Where(line => db.SupplierQuotationRevisions.Any(revision => revision.Id == line.RevisionId && quotations.Any(quotation => quotation.Id == revision.QuotationId)));
    }

    /// <summary>
    /// The items of every price comparison that is there (docs/adr/0069): one can be compared in another unit than the RFQ asks in. A cost sheet has the same items in the same units, and its comparison cannot be
    /// deleted while it is there, so what it uses is counted here.
    /// </summary>
    private static IQueryable<PriceComparisonLine> ComparisonLinesInUse(IAdministrationDb db)
    {
        var comparisons = db.AcrossBranches<PriceComparison>();
        return db.PriceComparisonLines.Where(line => db.PriceComparisonRevisions.Any(revision => revision.Id == line.RevisionId && comparisons.Any(comparison => comparison.Id == revision.ComparisonId)));
    }

    /// <summary>
    /// The number of the price comparison that was completed with the prices of this quotation, if there is one. Only completing writes offers down, so a comparison that is a draft uses none: it shows what the
    /// quotations say.
    /// </summary>
    public static Task<string?> ComparisonUsingAsync(this IAdministrationDb db, long quotationId, CancellationToken cancellationToken) =>
        db.AcrossBranches<PriceComparison>()
            .Where(comparison => db.PriceComparisonRevisions.Any(revision =>
                revision.ComparisonId == comparison.Id
                && db.PriceComparisonLines.Any(line => line.RevisionId == revision.Id && db.PriceComparisonOffers.Any(offer => offer.LineId == line.Id && offer.QuotationId == quotationId))))
            .Select(comparison => (string?)comparison.Number)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// The number of the cost sheet that is made from this price comparison, if there is one (docs/adr/0070). One that is handed in holds the comparison as it is; one that can still be changed only needs it to
    /// be there.
    /// </summary>
    /// <param name="handedIn">Only a cost sheet that is waiting for approval or approved.</param>
    public static Task<string?> CostSheetUsingAsync(this IAdministrationDb db, long comparisonId, bool handedIn, CancellationToken cancellationToken) =>
        db.CostSheets.AsNoTracking()
            .Where(sheet => sheet.ComparisonId == comparisonId && (!handedIn || sheet.Status == CostSheetStatus.Submitted || sheet.Status == CostSheetStatus.Approved))
            .Select(sheet => (string?)sheet.Number)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>The number of the proposal that is made from this cost sheet, if there is one (docs/adr/0071).</summary>
    public static Task<string?> ProposalUsingAsync(this IAdministrationDb db, long costSheetId, CancellationToken cancellationToken) =>
        db.Proposals.AsNoTracking().Where(proposal => proposal.CostSheetId == costSheetId).Select(proposal => (string?)proposal.Number).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// The number of the proposal whose latest version went to the customer, or may have, with the prices this cost sheet has now. While that version is only being prepared, the sheet can be taken back.
    /// </summary>
    public static Task<string?> ProposalSentWithAsync(this IAdministrationDb db, long costSheetId, CancellationToken cancellationToken) =>
        db.Proposals.AsNoTracking()
            .Where(proposal => proposal.CostSheetId == costSheetId
                && db.ProposalRevisions.Where(ProposalRevision.HasLeft).Any(revision => revision.ProposalId == proposal.Id && revision.Number == proposal.LatestRevision))
            .Select(proposal => (string?)proposal.Number)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Whether a charge of one of the company's cost sheets, in any branch, is of this type.</summary>
    public static Task<bool> UsesChargeTypeAsync(this IAdministrationDb db, long chargeTypeId, CancellationToken cancellationToken)
    {
        var sheets = db.AcrossBranches<CostSheet>();
        return db.CostSheetCharges.AnyAsync(
            charge => charge.ChargeTypeId == chargeTypeId && db.CostSheetRevisions.Any(revision => revision.Id == charge.RevisionId && sheets.Any(sheet => sheet.Id == revision.CostSheetId)),
            cancellationToken);
    }

    /// <summary>Whether a line of one of the company's RFQs asks for this product certificate (docs/adr/0065).</summary>
    public static Task<bool> UsesCertificateAsync(this IAdministrationDb db, long certificateId, CancellationToken cancellationToken)
    {
        var rfqs = db.AcrossBranches<Rfq>();
        return db.RfqLineCertificates.AnyAsync(
            link => link.CertificateId == certificateId && db.RfqLines.Any(line => line.Id == link.RfqLineId && rfqs.Any(rfq => rfq.Id == line.RfqId)),
            cancellationToken);
    }

    /// <summary>Whether a principal's document of one of the company's RFQs is of this document type (docs/adr/0059).</summary>
    public static Task<bool> UsesDocumentTypeAsync(this IAdministrationDb db, long documentTypeId, CancellationToken cancellationToken)
    {
        var rfqs = db.AcrossBranches<Rfq>();
        return db.RfqBidDocuments.AnyAsync(document => document.DocumentTypeId == documentTypeId && rfqs.Any(rfq => rfq.Id == document.RfqId), cancellationToken);
    }

    /// <summary>Whether an RFQ of the company, in any branch, is of this type.</summary>
    public static Task<bool> UsesRfqTypeAsync(this IAdministrationDb db, long rfqTypeId, CancellationToken cancellationToken) =>
        db.AcrossBranches<Rfq>().AnyAsync(rfq => rfq.RfqTypeId == rfqTypeId, cancellationToken);

    public static async Task<bool> UsesItemAsync(this IAdministrationDb db, long itemId, CancellationToken cancellationToken)
    {
        var rfqs = db.AcrossBranches<Rfq>();
        return await db.RfqLines.AnyAsync(line => line.ItemId == itemId && rfqs.Any(rfq => rfq.Id == line.RfqId), cancellationToken)
            || await QuotationLinesInUse(db).AnyAsync(line => line.ItemId == itemId, cancellationToken)
            || await ComparisonLinesInUse(db).AnyAsync(line => line.ItemId == itemId, cancellationToken);
    }

    /// <summary>Whether a supplier has a quotation for one of the company's RFQs, in any branch (docs/adr/0067).</summary>
    public static Task<bool> HasQuotationAsync(this IAdministrationDb db, long supplierId, CancellationToken cancellationToken) =>
        db.AcrossBranches<SupplierQuotation>().AnyAsync(quotation => quotation.SupplierId == supplierId, cancellationToken);
}
