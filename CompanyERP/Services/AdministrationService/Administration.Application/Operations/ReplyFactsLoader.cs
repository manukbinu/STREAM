using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Looks up what a mail names: the enquiries and quotations its references stand for, and the RFQs of those numbers, with the suppliers that were asked. The mailbox is the organization's and an RFQ is one
/// company's, so this looks in every company, under the reason the reading of replies has for that (docs/adr/0066); it only reads.
/// </summary>
internal sealed class ReplyFactsLoader(IAdministrationDb db)
{
    private sealed record Asked(long RfqId, long SupplierId);

    public async Task<ReplyFacts> LoadAsync(ReplyClues clues, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clues);
        var references = clues.References();
        var targets = new List<ReplyTarget>();
        if (references.Count > 0)
        {
            targets.AddRange(await db.RfqEnquiries.AsNoTracking()
                .Where(enquiry => references.Contains(enquiry.Id))
                .Select(enquiry => new ReplyTarget(enquiry.Id, enquiry.RfqId, enquiry.SupplierId))
                .ToListAsync(cancellationToken));

            // A quotation that was deleted still says whose the answer is: a new one is made for it.
            targets.AddRange(await db.SupplierQuotationsIncludingDeleted().AsNoTracking()
                .Where(quotation => references.Contains(quotation.Id) && quotation.SupplierId != null)
                .Select(quotation => new ReplyTarget(quotation.Id, quotation.RfqId, quotation.SupplierId!.Value))
                .ToListAsync(cancellationToken));
        }

        var numbers = clues.Numbers();
        var named = targets.Select(target => target.RfqId).Distinct().ToList();
        var rfqs = named.Count == 0 && numbers.Count == 0
            ? []
            : await db.Rfqs.AsNoTracking()
                .Where(rfq => (named.Contains(rfq.Id) || numbers.Contains(rfq.Number)) && (rfq.Status == RfqStatus.Approved || rfq.Status == RfqStatus.Sent))
                .OrderBy(rfq => rfq.Id)
                .Select(rfq => new { rfq.Id, rfq.Number, rfq.CompanyId, rfq.BranchId })
                .ToListAsync(cancellationToken);
        if (rfqs.Count == 0)
        {
            return new ReplyFacts([], targets);
        }

        var ids = rfqs.ConvertAll(rfq => rfq.Id);
        var asked = await db.RfqEnquiries.AsNoTracking()
            .Where(RfqEnquiry.HasLeft)
            .Where(enquiry => ids.Contains(enquiry.RfqId))
            .Select(enquiry => new Asked(enquiry.RfqId, enquiry.SupplierId))
            .ToListAsync(cancellationToken);
        var quotations = await db.SupplierQuotations.AsNoTracking()
            .Where(quotation => ids.Contains(quotation.RfqId) && quotation.SupplierId != null)
            .Select(quotation => new { quotation.Id, quotation.RfqId, SupplierId = quotation.SupplierId!.Value })
            .ToListAsync(cancellationToken);
        asked = [.. asked.Concat(quotations.Select(quotation => new Asked(quotation.RfqId, quotation.SupplierId))).Concat(targets.Select(target => new Asked(target.RfqId, target.SupplierId))).Distinct()];

        var supplierIds = asked.Select(one => one.SupplierId).Distinct().ToList();
        var suppliers = await db.AcrossBranches<Supplier>(includeDeleted: true).AsNoTracking()
            .Where(supplier => supplierIds.Contains(supplier.Id))
            .Select(supplier => new { supplier.Id, supplier.Code, supplier.Email })
            .ToListAsync(cancellationToken);
        var contacts = await db.SupplierContacts.AsNoTracking()
            .Where(contact => supplierIds.Contains(contact.SupplierId) && contact.Email != null)
            .Select(contact => new { contact.SupplierId, contact.Email })
            .ToListAsync(cancellationToken);

        // A colleague who has handed in an answer has not become the supplier by it.
        var quotationIds = quotations.ConvertAll(quotation => quotation.Id);
        var writers = (await db.SupplierQuotationMails.AsNoTracking()
            .Where(mail => quotationIds.Contains(mail.QuotationId) && mail.Direction == SupplierMailDirection.Received && mail.SenderAddress != null)
            .Select(mail => new { mail.QuotationId, Address = mail.SenderAddress! })
            .Distinct()
            .ToListAsync(cancellationToken))
            .FindAll(writer => !MailAddresses.IsOf(writer.Address, clues.OwnDomain));

        return new ReplyFacts(
            [
                .. rfqs.Select(rfq => new ReplyRfq(
                    rfq.Id,
                    rfq.Number,
                    rfq.CompanyId,
                    rfq.BranchId,
                    [
                        .. from one in asked
                           where one.RfqId == rfq.Id
                           join supplier in suppliers on one.SupplierId equals supplier.Id
                           let own = quotations.Where(quotation => quotation.RfqId == rfq.Id && quotation.SupplierId == supplier.Id).Select(quotation => quotation.Id).ToList()
                           select new ReplySupplier(
                               supplier.Id,
                               supplier.Code,
                               EnquiryPlanner.Recipients(supplier.Email, contacts.Where(contact => contact.SupplierId == supplier.Id).Select(contact => contact.Email)),
                               [.. writers.Where(writer => own.Contains(writer.QuotationId)).Select(writer => writer.Address)]),
                    ])),
            ],
            targets);
    }
}
