using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Looks up what a mail names: the enquiries, quotations and proposals its references stand for, and the RFQs of those numbers, with the suppliers that were asked and the customer. The mailbox is the
/// organization's and an RFQ is one company's, so this looks in every company, under the reason the reading of replies has for that (docs/adr/0066); it only reads.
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

        // A customer knows its proposal by its number, and may have left out the reference.
        var offers = clues.Proposals();
        var offered = references.Count == 0 && offers.Count == 0
            ? []
            : await db.Proposals.AsNoTracking()
                .Where(proposal => references.Contains(proposal.Id) || offers.Contains(proposal.Number))
                .Select(proposal => new { proposal.Id, proposal.RfqId })
                .ToListAsync(cancellationToken);
        targets.AddRange(offered.Where(proposal => references.Contains(proposal.Id)).Select(proposal => new ReplyTarget(proposal.Id, proposal.RfqId, SupplierId: null)));

        var numbers = clues.Numbers();
        var named = targets.Select(target => target.RfqId).Concat(offered.Select(proposal => proposal.RfqId)).Distinct().ToList();
        var rfqs = named.Count == 0 && numbers.Count == 0
            ? []
            : await db.Rfqs.AsNoTracking()
                .Where(rfq => (named.Contains(rfq.Id) || numbers.Contains(rfq.Number)) && (rfq.Status == RfqStatus.Approved || rfq.Status == RfqStatus.Sent))
                .OrderBy(rfq => rfq.Id)
                .Select(rfq => new { rfq.Id, rfq.Number, rfq.CompanyId, rfq.BranchId, rfq.CustomerId, rfq.BuyerEmail })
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
        asked =
        [
            .. asked
                .Concat(quotations.Select(quotation => new Asked(quotation.RfqId, quotation.SupplierId)))
                .Concat(targets.Where(target => target.SupplierId is not null).Select(target => new Asked(target.RfqId, target.SupplierId!.Value)))
                .Distinct(),
        ];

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

        // The customers: what is on record for them, and wherever a proposal of theirs was sent, a colleague's copy left out.
        var customerIds = rfqs.Select(rfq => rfq.CustomerId).Distinct().ToList();
        var customers = await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking()
            .Where(customer => customerIds.Contains(customer.Id))
            .Select(customer => new { customer.Id, customer.Email })
            .ToListAsync(cancellationToken);
        var people = await db.CustomerContacts.AsNoTracking()
            .Where(contact => customerIds.Contains(contact.CustomerId) && contact.Email != null)
            .Select(contact => new { contact.CustomerId, contact.Email })
            .ToListAsync(cancellationToken);
        var proposals = await db.Proposals.AsNoTracking()
            .Where(proposal => ids.Contains(proposal.RfqId))
            .Select(proposal => new { proposal.Id, proposal.RfqId, proposal.Number })
            .ToListAsync(cancellationToken);
        var proposalIds = proposals.ConvertAll(proposal => proposal.Id);
        var sent = (await db.ProposalRevisions.AsNoTracking()
            .Where(ProposalRevision.HasLeft)
            .Where(revision => proposalIds.Contains(revision.ProposalId))
            .ToListAsync(cancellationToken))
            .ToLookup(revision => revision.ProposalId, revision => new[] { revision.Recipient }.Concat(revision.Cc().Where(address => !MailAddresses.IsOf(address, clues.OwnDomain))));
        var customerWriters = (await db.ProposalMails.AsNoTracking()
            .Where(mail => proposalIds.Contains(mail.ProposalId) && mail.Direction == ProposalMailDirection.Received && mail.SenderAddress != null)
            .Select(mail => new { mail.ProposalId, Address = mail.SenderAddress! })
            .Distinct()
            .ToListAsync(cancellationToken))
            .FindAll(writer => !MailAddresses.IsOf(writer.Address, clues.OwnDomain));

        ReplyProposal? OfferedFor(long rfqId) =>
            proposals.Find(proposal => proposal.RfqId == rfqId) is { } proposal ? new ReplyProposal(proposal.Id, proposal.Number, sent.Contains(proposal.Id)) : null;

        ReplyCustomer CustomerOf(long customerId, string? buyer, ReplyProposal? proposal) => new(
            EnquiryPlanner.Recipients(
                customers.Find(customer => customer.Id == customerId)?.Email,
                people.Where(contact => contact.CustomerId == customerId).Select(contact => contact.Email).Append(buyer).Concat(proposal is null ? [] : sent[proposal.Id].SelectMany(addresses => addresses))),
            [.. customerWriters.Where(writer => writer.ProposalId == proposal?.Id).Select(writer => writer.Address)]);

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
                    ])
                {
                    Proposal = OfferedFor(rfq.Id),
                    Customer = CustomerOf(rfq.CustomerId, rfq.BuyerEmail, OfferedFor(rfq.Id)),
                }),
            ],
            targets);
    }
}
