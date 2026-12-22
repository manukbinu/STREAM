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
            || await QuotationLinesInUse(db).AnyAsync(line => line.UnitId == unitId, cancellationToken);
    }

    /// <summary>The items of the versions of every supplier quotation that is there, whichever branch it is of: a revision can ask for an item, or in a unit, that the RFQ itself does not name.</summary>
    private static IQueryable<SupplierQuotationLine> QuotationLinesInUse(IAdministrationDb db)
    {
        var quotations = db.AcrossBranches<SupplierQuotation>();
        return db.SupplierQuotationLines.Where(line => db.SupplierQuotationRevisions.Any(revision => revision.Id == line.RevisionId && quotations.Any(quotation => quotation.Id == revision.QuotationId)));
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
            || await QuotationLinesInUse(db).AnyAsync(line => line.ItemId == itemId, cancellationToken);
    }

    /// <summary>Whether a supplier has a quotation for one of the company's RFQs, in any branch (docs/adr/0067).</summary>
    public static Task<bool> HasQuotationAsync(this IAdministrationDb db, long supplierId, CancellationToken cancellationToken) =>
        db.AcrossBranches<SupplierQuotation>().AnyAsync(quotation => quotation.SupplierId == supplierId, cancellationToken);
}
