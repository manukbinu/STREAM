using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts.Mail;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Writes what a customer's mail says into the proposal it answers (docs/adr/0071), as <see cref="SupplierReplyFiling"/> does with a supplier's: the mail with its files, the notice to the person who sent that
/// version, and the entry in the log, all in one save. What the customer wrote is kept and shown, and nothing is concluded from it: whether the proposal is accepted, a person says.
/// </summary>
internal sealed class ProposalReplyFiling(IAdministrationDb db, ProposalLoader loader, Notifier notifier)
{
    /// <summary>A mail of ours: the copy of the one the application sent, which only tells the message id; or one that a person wrote to the customer by hand, which is to be kept.</summary>
    /// <returns>What became of it, or null when it is to be kept (<see cref="KeepAsync"/>).</returns>
    public async Task<ReplyOutcome?> PlaceOwnAsync(MailboxMessage message, ReplyMatch match, bool last, CancellationToken cancellationToken)
    {
        if (await FindAsync(match, cancellationToken) is not { } proposal)
        {
            return ReplyOutcome.Ignored;
        }

        if (match.Version is { } number && await loader.RevisionAsync(proposal, number, track: false, cancellationToken) is { Sending: ProposalSending.Sending })
        {
            return last ? ReplyOutcome.Ignored : ReplyOutcome.Later;
        }

        // The application sends from the mailbox and from nowhere else.
        if (message.IsOwn)
        {
            var unpaired = await db.ProposalMails.Where(mail => mail.ProposalId == proposal.Id && mail.Direction == ProposalMailDirection.Sent && mail.MessageId == null).ToListAsync(cancellationToken);
            if (unpaired.Where(mail => SentMails.IsCopy(message, mail.Subject, mail.At)).MinBy(mail => (mail.At - message.At).Duration()) is { } twin)
            {
                twin.Pair(message.MessageId, message.At);
                await db.SaveChangesAsync(cancellationToken);
                return ReplyOutcome.Kept;
            }
        }

        return match.WentToThem ? null : ReplyOutcome.Ignored;
    }

    /// <summary>Puts a mail on its proposal, with the version it names, or else the one the customer had when it was written.</summary>
    public async Task<ReplyOutcome> KeepAsync(MailboxMessage message, ReplyMatch match, KeptFiles kept, CancellationToken cancellationToken)
    {
        if (await FindAsync(match, cancellationToken) is not { } proposal)
        {
            return ReplyOutcome.Ignored;
        }

        var notes = kept.Notes.Select(note => new ProposalNote(note.Code, note.Message)).ToList();
        var versions = await db.ProposalRevisions.Where(revision => revision.ProposalId == proposal.Id).OrderBy(revision => revision.Number).ToListAsync(cancellationToken);
        var version = match.Version is { } number ? versions.Find(revision => revision.Number == number && revision.WasSent) : KnownAt(versions, message.At);
        if (version is null)
        {
            version = KnownAt(versions, message.At);
            notes.Add(new ProposalNote(
                QuotationNoteCodes.VersionUnknown,
                $"The mail names {SupplierQuotationRevision.NameOf(match.Version!.Value)}, which the customer was not sent, so it was put with {NameOf(version)}."));
        }

        if (message.IsJunk)
        {
            notes.Add(new ProposalNote(QuotationNoteCodes.FromJunk, "The mail service had put this mail among the junk."));
        }

        var isStranger = !match.IsOurs && !match.Rfq!.Customer.HasOnRecord(message.FromAddress);
        var mail = ProposalMail.Create(
            version,
            new ProposalMailContent(
                match.IsOurs ? ProposalMailDirection.Sent : ProposalMailDirection.Received,
                message.MessageId,
                message.At,
                message.FromName,
                message.FromAddress,
                message.Subject,
                message.Text,
                isStranger,
                message.SenderCheckFailed,
                notes));
        db.ProposalMails.Add(mail);
        db.ProposalFiles.AddRange(kept.Files.Select(file => ProposalFile.OfMail(mail, file.FileName, file.ContentType, file.SizeBytes, file.Checksum, file.StorageName)));

        if (match.IsOurs)
        {
            proposal.RecordRelatedChange($"Kept a mail that was written to the customer by hand, with {NameOf(version)} of proposal '{proposal.Number}'");
        }
        else
        {
            proposal.RecordReply(message.At, match.Rfq!.Number, version.Number);
            Tell(proposal, version, await CustomerNameAsync(proposal, cancellationToken), message, kept.Files.Count, isStranger);
        }

        await db.SaveChangesAsync(cancellationToken);
        return ReplyOutcome.Kept;
    }

    /// <summary>
    /// The mail with a proposal came back: its version says so from now on, and the person who sent it is told. A notice about an earlier sending, one that names only others, and one about a version the customer
    /// has answered change nothing.
    /// </summary>
    public async Task<ReplyOutcome> MarkUndeliveredAsync(MailboxMessage message, ReplyMatch match, bool last, CancellationToken cancellationToken)
    {
        if (await FindAsync(match, cancellationToken) is not { } proposal
            || await loader.RevisionAsync(proposal, match.Version ?? SupplierQuotationRevision.Original, track: true, cancellationToken) is not { } version)
        {
            return ReplyOutcome.Ignored;
        }

        if (version.Sending == ProposalSending.Sending)
        {
            return last ? ReplyOutcome.Ignored : ReplyOutcome.Later;
        }

        // The addresses a version was sent to are written down with it, so what the notice names can be told from them.
        var isAnswered = await db.ProposalMails.AnyAsync(mail => mail.RevisionId == version.Id && mail.Direction == ProposalMailDirection.Received, cancellationToken);
        if (isAnswered || match.IsAboutAnother || version.SentAt is not { } sentAt || message.At < sentAt - SentMails.ClocksApart)
        {
            return ReplyOutcome.Ignored;
        }

        if (!version.MarkUndelivered(message.At))
        {
            await db.SaveChangesAsync(cancellationToken);
            return ReplyOutcome.Ignored;
        }

        proposal.RecordRelatedChange($"{NameOf(version, atStart: true)} of proposal '{proposal.Number}' could not be delivered to the customer");
        notifier.ToUserAboutProposal(
            version.SentBy ?? proposal.CreatedBy,
            proposal,
            NotificationKinds.ProposalUndelivered,
            $"{Title(proposal, version)} could not be delivered to {await CustomerNameAsync(proposal, cancellationToken)}",
            ProposalTexts.CameBack);
        await db.SaveChangesAsync(cancellationToken);
        return ReplyOutcome.Kept;
    }

    private Task<Proposal?> FindAsync(ReplyMatch match, CancellationToken cancellationToken)
    {
        var id = match.Rfq?.Proposal?.Id;
        return db.Proposals.FirstOrDefaultAsync(proposal => proposal.Id == id, cancellationToken);
    }

    /// <summary>
    /// The latest version the customer had when it wrote, which is what a mail answers that does not say which it means; a supplier's mail is judged the same way (<see cref="QuotationContext.KnownAt"/>). One that
    /// had to be sent again counts from when it was made: one of its addresses may well have got the first mail.
    /// </summary>
    private static ProposalRevision KnownAt(List<ProposalRevision> versions, DateTimeOffset at) =>
        versions.FindLast(version => version.WasSent && (version.Resends == 0 && version.SentAt is { } sent ? sent : version.CreatedAt) <= at) ?? versions.Find(version => version.WasSent) ?? versions[0];

    private void Tell(Proposal proposal, ProposalRevision version, string customer, MailboxMessage message, int files, bool isStranger)
    {
        var words = new List<string> { files == 0 ? "Open it to read what they wrote." : $"{files} {(files == 1 ? "file" : "files")} came with it." };
        if (isStranger)
        {
            words.Add("It came from an address that is not on record for this customer.");
        }

        if (message.SenderCheckFailed)
        {
            words.Add("The mail service could not confirm who sent it.");
        }

        notifier.ToUserAboutProposal(version.SentBy ?? proposal.CreatedBy, proposal, NotificationKinds.ProposalReplied, $"{customer} replied to {Title(proposal, version)}", string.Join(' ', words));
    }

    private async Task<string> CustomerNameAsync(Proposal proposal, CancellationToken cancellationToken)
    {
        var customerId = await db.RfqsIncludingDeleted().AsNoTracking().Where(rfq => rfq.Id == proposal.RfqId).Select(rfq => rfq.CustomerId).FirstAsync(cancellationToken);
        var name = (await RfqReads.CustomersAsync(db, [customerId], cancellationToken)).GetValueOrDefault(customerId)?.Name ?? "the customer";
        return SentMails.InTitle(name);
    }

    private static string Title(Proposal proposal, ProposalRevision version) =>
        version.Number == SupplierQuotationRevision.Original ? proposal.Number : $"{proposal.Number}, {SupplierQuotationRevision.NameOf(version.Number)}";

    private static string NameOf(ProposalRevision version, bool atStart = false) =>
        version.Number == SupplierQuotationRevision.Original ? atStart ? "The original" : "the original" : SupplierQuotationRevision.NameOf(version.Number);
}

/// <summary>What holds for the mails of a supplier's quotation and of a proposal alike.</summary>
internal static class SentMails
{
    /// <summary>A mail cannot come back before it was sent; the clocks may be this far apart.</summary>
    public static readonly TimeSpan ClocksApart = TimeSpan.FromMinutes(1);

    /// <summary>How far the time a mail was sent at may be from the time its copy says: the clocks are two.</summary>
    private static readonly TimeSpan NearBy = TimeSpan.FromMinutes(15);

    /// <summary>How much of a name fits a notice beside what the notice says.</summary>
    private const int MaxNameInTitle = 110;

    /// <summary>Whether this is the mailbox's own copy of a mail the application sent with this subject, at this time.</summary>
    public static bool IsCopy(MailboxMessage message, string subject, DateTimeOffset at) => SameWords(subject, message.Subject) && (at - message.At).Duration() <= NearBy;

    /// <summary>A name short enough that the notice still says what it is about.</summary>
    public static string InTitle(string name) => name.Length <= MaxNameInTitle ? name : $"{name[..(MaxNameInTitle - 3)].TrimEnd()}...";

    /// <summary>The words of two subjects are the same, whatever stands between them: a long subject is broken into lines on its way.</summary>
    private static bool SameWords(string one, string other)
    {
        static string Words(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var (first, second) = (Words(one), Words(other));
        return string.Equals(first, second.Length > SupplierQuotationMail.MaxSubject ? second[..first.Length] : second, StringComparison.OrdinalIgnoreCase);
    }
}
