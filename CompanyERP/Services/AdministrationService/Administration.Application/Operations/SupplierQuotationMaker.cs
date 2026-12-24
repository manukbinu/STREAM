using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Organization;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What one supplier was asked for an RFQ, as the first version of its quotation keeps it.</summary>
/// <param name="Enquiry">The enquiry that went to it; null when it was not written to, and the items are then all the RFQ's.</param>
internal sealed record QuotationOriginal(QuotationAsked Asked, IReadOnlyList<QuotationLineAsked> Lines, RfqEnquiry? Enquiry);

/// <summary>A quotation that has just been made, with its first version. Nothing is saved yet: the caller saves it with whatever else it does.</summary>
internal sealed record MadeQuotation(SupplierQuotation Quotation, SupplierQuotationRevision Original, IReadOnlyList<SupplierQuotationLine> Lines);

/// <summary>
/// Makes a supplier's quotation for an RFQ (docs/adr/0067), whoever asks for it: a person who puts one in by hand, the reading of the mailbox, or a revision for a supplier that has not answered yet. The
/// first version is always made here, so that its items and their numbers are the ones on the sheet the supplier has.
/// </summary>
internal sealed class SupplierQuotationMaker(IAdministrationDb db, DocumentNumberService numbers)
{
    /// <summary>
    /// What this supplier was asked: its enquiry if that has gone (or is going), numbered as its sheet is; otherwise everything the RFQ asks for, because the supplier was asked in some way the application
    /// does not know. An RFQ no longer changes once its suppliers can be asked, so the lines are read as they are.
    /// </summary>
    public async Task<QuotationOriginal> OriginalAsync(Rfq rfq, long supplierId, CancellationToken cancellationToken)
    {
        var enquiry = await db.RfqEnquiries.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.RfqId == rfq.Id && candidate.SupplierId == supplierId, cancellationToken);
        if (enquiry is { IsLocked: false })
        {
            enquiry = null;
        }

        var lines = await db.RfqLines.AsNoTracking()
            .Where(line => line.RfqId == rfq.Id)
            .OrderBy(line => line.SortOrder).ThenBy(line => line.Id)
            .ToListAsync(cancellationToken);
        if (enquiry is not null)
        {
            var asked = await db.RfqEnquiryLines.AsNoTracking().Where(line => line.EnquiryId == enquiry.Id).Select(line => line.RfqLineId).ToListAsync(cancellationToken);
            lines = [.. lines.Where(line => asked.Contains(line.Id))];
        }

        string? subject = null;
        string? body = null;
        if (enquiry is not null)
        {
            var settings = await db.RfqSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            subject = enquiry.Subject ?? rfq.EnquirySubject ?? EnquiryPlanner.DefaultSubject(rfq, settings);
            body = enquiry.Body ?? rfq.EnquiryBody ?? EnquiryPlanner.DefaultBody(rfq, settings);
        }

        return new QuotationOriginal(new QuotationAsked(subject, body, rfq.ReplyBy, rfq.Currency, rfq.Incoterm), await AskedAsync(lines, cancellationToken), enquiry);
    }

    /// <summary>Everything the RFQ asks for, in its order and numbered from 1, as a supplier would be asked for it.</summary>
    public async Task<IReadOnlyList<QuotationLineAsked>> LinesOfAsync(long rfqId, CancellationToken cancellationToken) =>
        await AskedAsync(
            await db.RfqLines.AsNoTracking().Where(line => line.RfqId == rfqId).OrderBy(line => line.SortOrder).ThenBy(line => line.Id).ToListAsync(cancellationToken),
            cancellationToken);

    private async Task<IReadOnlyList<QuotationLineAsked>> AskedAsync(List<RfqLine> lines, CancellationToken cancellationToken)
    {
        // Items and units are named whether or not they are still offered, and read apart from the lines: "including deleted" applies to a whole query.
        var itemIds = lines.Select(line => line.ItemId).OfType<long>().Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.ItemsIncludingDeleted().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Code, cancellationToken);
        var unitIds = lines.Select(line => line.UnitId).OfType<long>().Distinct().ToList();
        var units = unitIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.UnitsOfMeasureIncludingDeleted().AsNoTracking().Where(unit => unitIds.Contains(unit.Id)).ToDictionaryAsync(unit => unit.Id, unit => unit.Code, cancellationToken);

        return
        [
            .. lines.Select((line, position) => new QuotationLineAsked(
                position + 1,
                line.Id,
                line.ItemId,
                line.ItemId is { } itemId ? items.GetValueOrDefault(itemId) : null,
                line.Description,
                line.Specification,
                line.ManufacturerName,
                line.PartNumber,
                line.Quantity,
                line.UnitId,
                line.UnitId is { } unitId ? units.GetValueOrDefault(unitId) : null,
                line.RequiredDate)),
        ];
    }

    /// <summary>
    /// Makes the quotation and its first version, in the RFQ's own branch, and gives it the next number of the company; it needs a transaction, which holds the number until it is saved. The mail the
    /// supplier was sent is put in as its first mail.
    /// </summary>
    /// <param name="original">What the supplier was asked; null while the supplier is still to be chosen, and then nothing is known of it.</param>
    public async Task<MadeQuotation> MakeAsync(Func<string, SupplierQuotation> create, QuotationOriginal? original, string? madeByName, CancellationToken cancellationToken)
    {
        var quotation = create(await numbers.NextSupplierQuotationNumberAsync(cancellationToken));
        db.SupplierQuotations.Add(quotation);
        var first = SupplierQuotationRevision.FirstOf(quotation, original?.Asked ?? new QuotationAsked(null, null, null, null, null), madeByName);
        db.SupplierQuotationRevisions.Add(first);
        var lines = original is null ? [] : AddLines(first, original.Lines);
        if (original?.Enquiry is { } enquiry && SentMailOf(first, enquiry) is { } mail)
        {
            db.SupplierQuotationMails.Add(mail);
        }

        return new MadeQuotation(quotation, first, lines);
    }

    public IReadOnlyList<SupplierQuotationLine> AddLines(SupplierQuotationRevision revision, IEnumerable<QuotationLineAsked> asked)
    {
        var lines = asked.Select(line => SupplierQuotationLine.Create(revision, line)).ToList();
        db.SupplierQuotationLines.AddRange(lines);
        return lines;
    }

    /// <summary>The mail an enquiry went out as, for the mails of the quotation. The words are kept on the enquiry when it is sent; one that was sent before that was so has no reference in its subject.</summary>
    public static SupplierQuotationMail? SentMailOf(SupplierQuotationRevision original, RfqEnquiry enquiry) =>
        enquiry is not { Status: RfqEnquiryStatus.Sent, SentAt: { } sentAt }
            ? null
            : SupplierQuotationMail.Create(
                original,
                new QuotationMailContent(
                    SupplierMailDirection.Sent,
                    MessageId: null,
                    sentAt,
                    enquiry.SentByName,
                    SenderAddress: null,
                    enquiry.Subject is { } subject ? MailReferences.Append(subject, enquiry.Id, SupplierQuotationRevision.Original) : original.Subject,
                    enquiry.Body ?? original.Body));
}

internal static class QuotationBranch
{
    /// <summary>
    /// A quotation belongs to the branch its RFQ belongs to, whichever branch the person has selected and if they have selected none: what is written from here on is written there. The RFQ was read within what
    /// the person may see, so its branch is one of theirs.
    /// </summary>
    public static void WorkInBranchOf(this OrgContext org, Rfq rfq)
    {
        if (org.BranchId != rfq.BranchId)
        {
            org.SetScoped(rfq.CompanyId, rfq.BranchId, org.FinancialPeriodId, org.BranchAccess);
        }
    }
}
