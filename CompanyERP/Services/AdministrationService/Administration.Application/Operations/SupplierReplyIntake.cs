using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Takes in one mail of the organization's mailbox (docs/adr/0066). Where it belongs is looked for in every company; what is then written is written in the company and branch of that RFQ, and in no other. It
/// is made anew for every mail, and for every try, so that nothing of one mail reaches the next. While files are fetched from the mailbox, no work of the database is open.
/// </summary>
internal sealed class SupplierReplyIntake(
    IAdministrationDb db,
    OrgContext org,
    IMailboxGateway mailbox,
    IPrivateFileStore store,
    SheetPrices prices,
    ReplyFactsLoader facts,
    SupplierReplyFiling filing,
    ProposalReplyFiling proposals)
{
    /// <summary>The RFQs the mail is about, as far as that has been found out: whoever has to be told that it could not be filed is told by them.</summary>
    public IReadOnlyList<ReplyRfq> About { get; private set; } = [];

    /// <param name="address">The mailbox it was found in.</param>
    /// <param name="last">It is not tried again: what cannot be fetched now is left out and pointed out.</param>
    public async Task<ReplyOutcome> TakeAsync(MailboxMessage message, string address, bool last, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        org.SetSystem(SystemScopeReasons.SupplierReplies);

        // One mail is kept once, whoever's it is, with a quotation or with a proposal; and one that is on a quotation that was deleted since stays there.
        if (await db.SupplierQuotationMails.AnyAsync(mail => mail.MessageId == message.MessageId, cancellationToken)
            || await db.ProposalMails.AnyAsync(mail => mail.MessageId == message.MessageId, cancellationToken))
        {
            return ReplyOutcome.Kept;
        }

        var parcel = new ReplyParcel(message, mailbox, prices, store, last);
        IReadOnlyList<AnsweredSheet> sheets = [];
        if (!message.IsOwn && !message.IsDeliveryFailure)
        {
            var read = await parcel.SheetsAsync(cancellationToken);
            if (read.IsFailure)
            {
                return ReplyOutcome.Failed;
            }

            sheets = read.Value;
        }

        var clues = ReplyClues.Of(message, address, sheets);
        var match = ReplyMatcher.Match(clues, await facts.LoadAsync(clues, cancellationToken));
        if (match.Place == ReplyPlace.Unclear)
        {
            About = match.Between ?? [];
            return ReplyOutcome.Unclear;
        }

        if (match.Rfq is not { } rfq)
        {
            return ReplyOutcome.Ignored;
        }

        About = [rfq];
        org.SetScoped(rfq.CompanyId, rfq.BranchId, financialPeriodId: null, BranchAccess.Only([rfq.BranchId]));
        var isProposal = match.Place == ReplyPlace.Proposal;
        if (message.IsDeliveryFailure)
        {
            return isProposal ? await proposals.MarkUndeliveredAsync(message, match, last, cancellationToken) : await filing.MarkUndeliveredAsync(message, match, last, cancellationToken);
        }

        if (match.IsOurs
            && (isProposal ? await proposals.PlaceOwnAsync(message, match, last, cancellationToken) : await filing.PlaceOwnAsync(message, match, last, cancellationToken)) is { } settled)
        {
            return settled;
        }

        var outcome = ReplyOutcome.Failed;
        try
        {
            var kept = await parcel.KeepAsync(cancellationToken);
            if (kept.IsSuccess)
            {
                outcome = isProposal ? await proposals.KeepAsync(message, match, kept.Value, cancellationToken) : await filing.KeepAsync(message, match, kept.Value, cancellationToken);
            }

            return outcome;
        }
        finally
        {
            if (outcome != ReplyOutcome.Kept)
            {
                await parcel.DiscardAsync();
            }
        }
    }
}
