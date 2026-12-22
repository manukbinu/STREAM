using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts.Mail;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What became of a mail.</summary>
internal enum ReplyOutcome
{
    /// <summary>It is no business of ours. Nothing of it is kept.</summary>
    Ignored,

    /// <summary>It is on its quotation, or was already; or what it says has been written down (a mail that came back).</summary>
    Kept,

    /// <summary>It names an RFQ, and it cannot be said which.</summary>
    Unclear,

    /// <summary>What it belongs to is being sent at this moment. It is looked at again.</summary>
    Later,

    /// <summary>It could not be filed now. It is tried again.</summary>
    Failed,
}

/// <summary>
/// Writes what a mail says into the quotation it belongs to (docs/adr/0066, 0067): the mail with its files, the prices of our sheet, the notice to the roles and the entry in the log, all in one save. It works
/// in the company and branch of the RFQ, as nobody in particular, and writes nothing about any other.
/// </summary>
internal sealed class SupplierReplyFiling(IAdministrationDb db, QuotationLoader loader, SupplierQuotationMaker maker, Notifier notifier, TimeProvider time)
{
    /// <summary>How far the time a mail was sent at may be from the time its copy says: the clocks are two.</summary>
    private static readonly TimeSpan NearBy = TimeSpan.FromMinutes(15);

    /// <summary>A mail cannot come back before it was sent; the clocks may be this far apart.</summary>
    private static readonly TimeSpan ClocksApart = TimeSpan.FromMinutes(1);

    /// <summary>How much of a supplier's name fits a notice beside what the notice says.</summary>
    private const int MaxNameInTitle = 110;

    /// <summary>
    /// A mail of ours: one that was written from the mailbox itself, or by a colleague to the supplier. The copy of one the application sent is not another mail: it only tells the message id. One that a person
    /// wrote to the supplier is to be kept, and one that went to somebody else is not.
    /// </summary>
    /// <returns>What became of it, or null when it is to be kept (<see cref="KeepAsync"/>).</returns>
    public async Task<ReplyOutcome?> PlaceOwnAsync(MailboxMessage message, ReplyMatch match, bool last, CancellationToken cancellationToken)
    {
        // It is kept only with a quotation there is. When one is made later, it is made with the mail the application sent.
        var (rfqId, supplierId) = (match.Rfq!.Id, match.Supplier!.Id);
        var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.RfqId == rfqId && candidate.SupplierId == supplierId, cancellationToken);
        if (quotation is null)
        {
            return ReplyOutcome.Ignored;
        }

        var context = await loader.LoadAsync(quotation, track: true, cancellationToken);
        if (match.Version is { } number && IsBeingSent(context, number))
        {
            return last ? ReplyOutcome.Ignored : ReplyOutcome.Later;
        }

        // The application sends from the mailbox and from nowhere else.
        var twin = !message.IsOwn ? null : context.Mails
            .Where(mail => mail.Direction == SupplierMailDirection.Sent && mail.MessageId is null && SameWords(mail.Subject, message.Subject) && (mail.At - message.At).Duration() <= NearBy)
            .MinBy(mail => (mail.At - message.At).Duration());
        if (twin is not null)
        {
            twin.Pair(message.MessageId, message.At);
            await db.SaveChangesAsync(cancellationToken);
            return ReplyOutcome.Kept;
        }

        return match.WentToSupplier ? null : ReplyOutcome.Ignored;
    }

    /// <summary>Puts a mail on its quotation: a reply, which makes the quotation if there is none; or one that was written by hand, which never does.</summary>
    public async Task<ReplyOutcome> KeepAsync(MailboxMessage message, ReplyMatch match, KeptFiles kept, CancellationToken cancellationToken)
    {
        // The number of a new quotation is held until it is saved, so all of this is one transaction.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        var rfqId = match.Rfq!.Id;
        var rfq = await db.Rfqs.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == rfqId, cancellationToken);
        if (rfq is not { IsOpenForEnquiries: true })
        {
            return ReplyOutcome.Ignored;
        }

        var quotation = await FindAsync(rfq, match, message, cancellationToken);
        if (quotation is null && match.IsOurs)
        {
            return ReplyOutcome.Ignored;
        }

        var context = quotation is null ? await StartAsync(rfq, match.Supplier?.Id, cancellationToken) : await loader.LoadAsync(quotation, track: true, cancellationToken);
        quotation = context.Quotation;
        var notes = new List<QuotationNote>(kept.Notes);
        var version = match.Version is { } number ? context.Version(number) : context.KnownAt(message.At);
        if (version is null)
        {
            version = context.KnownAt(message.At);
            notes.Add(new QuotationNote(
                QuotationNoteCodes.VersionUnknown,
                $"The mail names {SupplierQuotationRevision.NameOf(match.Version!.Value)}, which this quotation does not have, so it was put with {NameOf(version)}."));
        }

        if (message.IsJunk)
        {
            notes.Add(new QuotationNote(QuotationNoteCodes.FromJunk, "The mail service had put this mail among the junk."));
        }

        var isStranger = !match.IsOurs && !(match.Supplier is { } supplier ? supplier.HasOnRecord(message.FromAddress) : match.Rfq.Suppliers.Any(asked => asked.HasOnRecord(message.FromAddress)));
        var mail = SupplierQuotationMail.Create(
            version,
            new QuotationMailContent(
                match.IsOurs ? SupplierMailDirection.Sent : SupplierMailDirection.Received,
                message.MessageId,
                message.At,
                message.FromName,
                message.FromAddress,
                message.Subject,
                message.Text,
                isStranger,
                message.SenderCheckFailed));
        db.SupplierQuotationMails.Add(mail);
        context.Mails.Add(mail);

        var filled = AddFiles(context, mail, version, kept.Files, notes);
        mail.PointOut(notes);

        if (match.IsOurs)
        {
            quotation.RecordRelatedChange($"Kept a mail that was written to supplier '{context.Supplier?.Code}' by hand, with {NameOf(version)} of supplier quotation '{quotation.Number}'");
        }
        else
        {
            quotation.RecordReply(message.At, context.Supplier?.Code, rfq.Number, version.Number, pricesRead: filled is not null);
            await TellAsync(context, version, message, filled, isStranger, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ReplyOutcome.Kept;
    }

    /// <summary>
    /// A mail of ours came back: the enquiry or the revision says so from now on, and the person who sent it is told. A notice that is older than the last sending is about an earlier one, one that
    /// is not newer than the last that was dealt with is that one again, one that names only others is about a mail that was forwarded to them, and one about a version the supplier has answered changes
    /// nothing: it did arrive.
    /// </summary>
    public async Task<ReplyOutcome> MarkUndeliveredAsync(MailboxMessage message, ReplyMatch match, bool last, CancellationToken cancellationToken)
    {
        var (rfqId, supplierId) = (match.Rfq!.Id, match.Supplier!.Id);
        var number = match.Version ?? SupplierQuotationRevision.Original;
        var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.RfqId == rfqId && candidate.SupplierId == supplierId, cancellationToken);
        var context = quotation is null ? null : await loader.LoadAsync(quotation, track: true, cancellationToken);
        var version = context?.Version(number);
        if (context is not null && version is not null && context.IsAnswered(version))
        {
            return ReplyOutcome.Ignored;
        }

        var label = LabelOf((await RfqReads.SuppliersAsync(db, [supplierId], cancellationToken)).GetValueOrDefault(supplierId)) ?? match.Supplier.Code;
        if (number == SupplierQuotationRevision.Original)
        {
            var enquiry = await db.RfqEnquiries.FirstOrDefaultAsync(candidate => candidate.RfqId == rfqId && candidate.SupplierId == supplierId, cancellationToken);
            if (enquiry?.Status == RfqEnquiryStatus.Sending)
            {
                return last ? ReplyOutcome.Ignored : ReplyOutcome.Later;
            }

            if (enquiry is null || !await IsAboutAsync(enquiry.SentAt, message, match, cancellationToken))
            {
                return ReplyOutcome.Ignored;
            }

            if (!enquiry.MarkUndelivered(message.At))
            {
                await db.SaveChangesAsync(cancellationToken);
                return ReplyOutcome.Ignored;
            }

            var rfq = await db.Rfqs.FirstAsync(candidate => candidate.Id == rfqId, cancellationToken);
            rfq.RecordEnquiryUndelivered(match.Supplier.Code);
            if (enquiry.SentBy is { } sender)
            {
                notifier.ToUser(sender, rfq.CompanyId, rfq.BranchId, NotificationKinds.QuotationUndelivered, $"{rfq.Number} could not be delivered to {label}", EnquiryTexts.CameBack, Notifier.LinkTo(rfq.Id), rfq.Id);
            }
        }
        else
        {
            if (quotation is null || version is null)
            {
                return ReplyOutcome.Ignored;
            }

            if (version.Sending == SupplierQuotationSending.Sending)
            {
                return last ? ReplyOutcome.Ignored : ReplyOutcome.Later;
            }

            if (!await IsAboutAsync(version.SentAt, message, match, cancellationToken))
            {
                return ReplyOutcome.Ignored;
            }

            if (!version.MarkUndelivered(message.At))
            {
                await db.SaveChangesAsync(cancellationToken);
                return ReplyOutcome.Ignored;
            }

            quotation.RecordRelatedChange($"{NameOf(version)} of supplier quotation '{quotation.Number}' could not be delivered to supplier '{match.Supplier.Code}'");
            if (version.SentBy is { } sender)
            {
                notifier.ToUserAboutQuotation(
                    sender,
                    quotation.CompanyId,
                    quotation.BranchId,
                    NotificationKinds.QuotationUndelivered,
                    $"{NameOf(version)} of {context!.Rfq.Number} could not be delivered to {label}",
                    EnquiryTexts.CameBack,
                    quotation.Id);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return ReplyOutcome.Kept;
    }

    /// <summary>The quotation of this supplier for the RFQ. While the supplier is not known: the one that waits for its supplier to be chosen and holds an earlier mail of the same address.</summary>
    private async Task<SupplierQuotation?> FindAsync(Rfq rfq, ReplyMatch match, MailboxMessage message, CancellationToken cancellationToken)
    {
        if (match.Supplier is { Id: var supplierId })
        {
            return await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.RfqId == rfq.Id && candidate.SupplierId == supplierId, cancellationToken);
        }

        var waiting = await db.SupplierQuotations
            .Where(candidate => candidate.RfqId == rfq.Id && candidate.Status == SupplierQuotationStatus.SupplierToChoose)
            .OrderBy(candidate => candidate.Id)
            .ToListAsync(cancellationToken);
        var ids = waiting.ConvertAll(candidate => candidate.Id);
        var writers = await db.SupplierQuotationMails.AsNoTracking()
            .Where(mail => ids.Contains(mail.QuotationId) && mail.Direction == SupplierMailDirection.Received && mail.SenderAddress != null)
            .Select(mail => new { mail.QuotationId, mail.SenderAddress })
            .ToListAsync(cancellationToken);
        return waiting.Find(candidate => writers.Exists(writer => writer.QuotationId == candidate.Id && string.Equals(writer.SenderAddress, message.FromAddress?.Trim(), StringComparison.OrdinalIgnoreCase)));
    }

    private async Task<QuotationContext> StartAsync(Rfq rfq, long? supplierId, CancellationToken cancellationToken)
    {
        var original = supplierId is { } id ? await maker.OriginalAsync(rfq, id, cancellationToken) : null;
        var made = await maker.MakeAsync(number => SupplierQuotation.ByMail(number, rfq, supplierId), original, madeByName: null, cancellationToken);
        var supplier = supplierId is { } wanted ? (await RfqReads.SuppliersAsync(db, [wanted], cancellationToken)).GetValueOrDefault(wanted) : null;
        return new QuotationContext(made.Quotation, rfq, supplier, [made.Original], [.. made.Lines], [], [], original?.Enquiry);
    }

    /// <summary>
    /// The files become the mail's, and the prices of our own sheet go into the version the sheet was made for, if nobody has said anything about its items yet. Nothing is ever written over by itself: what is
    /// not put in is pointed out, and a person can have it put in.
    /// </summary>
    /// <returns>How many items got a price, of how many, and in which version; null when no prices were read.</returns>
    private (int Priced, int Asked, SupplierQuotationRevision Version)? AddFiles(
        QuotationContext context,
        SupplierQuotationMail mail,
        SupplierQuotationRevision version,
        IReadOnlyList<KeptFile> files,
        List<QuotationNote> notes)
    {
        (int Priced, int Asked, SupplierQuotationRevision Version)? filled = null;
        foreach (var file in files)
        {
            // A sheet that went out with a mail of ours, written by hand, answers nothing.
            var sheet = mail.Direction == SupplierMailDirection.Received ? file.Sheet : null;
            var isOurs = sheet is not null && (context.Supplier is { } supplier
                ? ReplyMatcher.IsOf(sheet, context.Rfq.Number, supplier.Code)
                : string.Equals(sheet.RfqNumber, context.Rfq.Number, StringComparison.OrdinalIgnoreCase));
            var row = SupplierQuotationFile.OfMail(mail, file.FileName, file.ContentType, file.SizeBytes, file.Checksum, file.StorageName, isOurs && sheet!.HasPrices ? sheet.Revision : null);
            db.SupplierQuotationFiles.Add(row);
            context.Files.Add(row);
            if (sheet is null)
            {
                continue;
            }

            if (!isOurs)
            {
                notes.Add(new QuotationNote(
                    QuotationNoteCodes.SheetOfAnother,
                    $"'{file.FileName}' is the sheet of {sheet.RfqNumber}{(sheet.SupplierCode is { } code ? $" for supplier {code}" : string.Empty)}, so nothing was taken from it."));
                continue;
            }

            if (!sheet.HasPrices)
            {
                notes.Add(new QuotationNote(QuotationNoteCodes.SheetWithoutPrices, $"No price can be read in '{file.FileName}'. Open it to see what the supplier wrote."));
                continue;
            }

            // Until its supplier is chosen nobody knows what was asked, so the prices wait.
            if (context.Supplier is null)
            {
                notes.Add(new QuotationNote(QuotationNoteCodes.PricesNotTaken, $"The prices of '{file.FileName}' can be put in once the supplier has been chosen."));
                continue;
            }

            if (context.Version(sheet.Revision) is not { } target)
            {
                notes.Add(new QuotationNote(
                    QuotationNoteCodes.SheetOfAnotherVersion,
                    $"'{file.FileName}' says it is the sheet of {SupplierQuotationRevision.NameOf(sheet.Revision)}, which this quotation does not have, so its prices were not put in by themselves."));
                continue;
            }

            if (!context.FillsByItself(target))
            {
                notes.Add(new QuotationNote(
                    QuotationNoteCodes.PricesNotTaken,
                    $"{NameOf(target)} already had answers when this came, so the prices of '{file.FileName}' were not put in by themselves."));
                continue;
            }

            var found = SheetPrices.Fill(context, target, row.Id, sheet, time.GetUtcNow(), byName: null);
            if (found.PricedCount == 0)
            {
                notes.Add(new QuotationNote(QuotationNoteCodes.PricesNotTaken, $"No price of '{file.FileName}' could be taken. Open it and type them in."));
                notes.AddRange(found.Notes);
                continue;
            }

            filled ??= (found.PricedCount, context.LinesOf(target).Count, target);
            if (target.Number != version.Number)
            {
                notes.Add(new QuotationNote(
                    QuotationNoteCodes.SheetOfAnotherVersion,
                    $"'{file.FileName}' is the sheet of {NameOf(target)}, so its prices were put there. Check whether they hold for {NameOf(version)} too."));
            }
        }

        return filled;
    }

    /// <summary>Tells the roles the company chose, on the bell. With none chosen, nobody is told.</summary>
    private async Task TellAsync(
        QuotationContext context,
        SupplierQuotationRevision version,
        MailboxMessage message,
        (int Priced, int Asked, SupplierQuotationRevision Version)? filled,
        bool isStranger,
        CancellationToken cancellationToken)
    {
        var settings = await db.RfqSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var (rfq, quotation) = (context.Rfq, context.Quotation);
        var about = version.Number == SupplierQuotationRevision.Original ? rfq.Number : $"{rfq.Number}, {NameOf(version)}";
        var words = new List<string> { $"{quotation.Number}." };
        if (context.Supplier is null)
        {
            words.Add("Open it and choose the supplier.");
        }
        else
        {
            words.Add(filled is { } prices ? $"Prices were read for {prices.Priced} of {prices.Asked} {(prices.Asked == 1 ? "item" : "items")}." : "No prices were read: open it to see what came.");
            if (isStranger)
            {
                words.Add("It came from an address that is not on record for this supplier.");
            }
        }

        if (message.SenderCheckFailed)
        {
            words.Add("The mail service could not confirm who sent it.");
        }

        notifier.ToRolesAboutQuotation(
            [.. (settings?.QuotationRoles() ?? []).Select(role => role.Id)],
            rfq.CompanyId,
            rfq.BranchId,
            NotificationKinds.QuotationReceived,
            context.Supplier is null ? $"Somebody replied to {about}, and which supplier it is could not be told" : $"{LabelOf(context.Supplier)} replied to {about}",
            string.Join(' ', words),
            quotation.Id);
    }

    private static bool IsBeingSent(QuotationContext context, int number) => number == SupplierQuotationRevision.Original
        ? context.Enquiry is { Status: RfqEnquiryStatus.Sending }
        : context.Version(number) is { Sending: SupplierQuotationSending.Sending };

    /// <summary>
    /// Whether the notice is about what was sent to the supplier at this moment. If the supplier was changed after that, its addresses may have been: what the notice names can be the one it had then, and it is
    /// better said once too often that a mail did not arrive than never.
    /// </summary>
    private async Task<bool> IsAboutAsync(DateTimeOffset? sentAt, MailboxMessage notice, ReplyMatch match, CancellationToken cancellationToken)
    {
        if (sentAt is not { } sent || notice.At < sent - ClocksApart)
        {
            return false;
        }

        var supplierId = match.Supplier!.Id;
        return !match.IsAboutAnother || await db.AcrossBranches<Supplier>(includeDeleted: true).AnyAsync(supplier => supplier.Id == supplierId && supplier.ModifiedAt > sent, cancellationToken);
    }

    /// <summary>The words of two subjects are the same, whatever stands between them: a long subject is broken into lines on its way.</summary>
    private static bool SameWords(string one, string other)
    {
        static string Words(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var (first, second) = (Words(one), Words(other));
        return string.Equals(first, second.Length > SupplierQuotationMail.MaxSubject ? second[..first.Length] : second, StringComparison.OrdinalIgnoreCase);
    }

    private static string NameOf(SupplierQuotationRevision version) => version.Number == SupplierQuotationRevision.Original ? "the original" : SupplierQuotationRevision.NameOf(version.Number);

    /// <summary>The supplier's ID and name, short enough that the notice still says what it is about.</summary>
    private static string? LabelOf(RfqSupplierDetail? supplier) => supplier?.Label is not { } label ? null : label.Length <= MaxNameInTitle ? label : $"{label[..(MaxNameInTitle - 3)].TrimEnd()}...";
}
