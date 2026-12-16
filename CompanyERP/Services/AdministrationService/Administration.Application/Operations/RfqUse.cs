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
    public static Task<bool> UsesUnitAsync(this IAdministrationDb db, long unitId, CancellationToken cancellationToken)
    {
        var rfqs = db.AcrossBranches<Rfq>();
        return db.RfqLines.AnyAsync(line => line.UnitId == unitId && rfqs.Any(rfq => rfq.Id == line.RfqId), cancellationToken);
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

    public static Task<bool> UsesItemAsync(this IAdministrationDb db, long itemId, CancellationToken cancellationToken)
    {
        var rfqs = db.AcrossBranches<Rfq>();
        return db.RfqLines.AnyAsync(line => line.ItemId == itemId && rfqs.Any(rfq => rfq.Id == line.RfqId), cancellationToken);
    }
}
