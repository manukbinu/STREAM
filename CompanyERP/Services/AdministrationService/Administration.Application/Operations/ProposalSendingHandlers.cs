using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Mail;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// What happens to a version on the day it goes to the customer, whether by mail or some other way: it is judged once more, against the cost sheet as it is now; and everything it says is written down, with the
/// two files exactly as they go out. From then on the version is read from there, and the cost sheet cannot be taken back.
/// </summary>
internal sealed class ProposalRelease(IAdministrationDb db, ProposalWriter writer, ProposalLoader loader, ProposalDetails details, ProposalScreening screening, ProposalDocuments documents, IPrivateFileStore store)
{
    /// <summary>Why this version cannot go out with this input; null when it can.</summary>
    public async Task<Error?> WhyNotAsync(ProposalBoard board, ProposalState state, SendProposalInput input, bool byMail, CancellationToken cancellationToken)
    {
        if (ProposalWriter.WhyNot(board, state) is { } stays)
        {
            return stays;
        }

        IReadOnlyList<ProposalNote> warnings = [];
        if (!board.Revision.WasSent)
        {
            var result = board.Work(state);
            if (result.Problems.Count > 0)
            {
                return ProposalErrorsOf.NotReady(result.Problems);
            }

            if (!string.Equals(input.Stamp, result.Stamp, StringComparison.Ordinal))
            {
                return ProposalErrorsOf.PricesChanged;
            }

            warnings = await details.WarningsAsync(board, state, result, cancellationToken);
        }
        else if (byMail && !state.Content.HasSameMail(board.Saved().Content))
        {
            // The document was looked at when it went out first. Only the mail has new words.
            var sent = await loader.SentAsync(board.Revision, cancellationToken);
            warnings = await screening.FindAsync(board.Proposal, state, sent.Result, board.OwnItems, mailOnly: true, cancellationToken);
        }

        if (byMail && MailProblem(board.Proposal, state.Content) is { } missing)
        {
            return missing;
        }

        return warnings.Count > 0 && !input.AcknowledgeWarnings ? ProposalErrorsOf.NeedsAcknowledgement(warnings) : null;
    }

    /// <summary>
    /// Saves the input and, for a version that goes out for the first time, everything it says; and the files, kept exactly as they go out. All of it is one save with what <paramref name="move"/> does to the
    /// rows, and no file is left behind when that fails.
    /// </summary>
    /// <returns>The files that were made; none for a version that went out before, whose files stay.</returns>
    public async Task<IReadOnlyList<OutgoingAttachment>> KeepAsync(ProposalBoard board, ProposalState state, Action move, CancellationToken cancellationToken)
    {
        var (proposal, revision) = (board.Proposal, board.Revision);
        var isFirst = !revision.WasSent;
        writer.Write(board, state);

        var files = new List<OutgoingAttachment>();
        var stored = new List<string>();
        try
        {
            if (isFirst)
            {
                var result = board.Work(state);
                revision.Keep(result);
                db.ProposalLines.AddRange(result.Items.Select(item => ProposalLine.Create(revision, item)));

                var document = await documents.OfAsync(proposal, revision, state, result, isDraft: false, cancellationToken);
                foreach (var format in new[] { ProposalDocuments.Pdf, ProposalDocuments.Xlsx })
                {
                    var file = new OutgoingAttachment(ProposalDocuments.NameOf(proposal.Number, revision.Number, format), ProposalDocuments.ContentTypeOf(format), documents.Make(document, format));
                    var saved = await store.SaveAsync(file.Content, cancellationToken);
                    if (saved.IsFailure)
                    {
                        throw new IOException("The proposal could not be kept.");
                    }

                    stored.Add(saved.Value);
                    files.Add(file);
                    db.ProposalFiles.Add(ProposalFile.DocumentOf(revision, file.FileName, file.ContentType, file.Content.Length, Convert.ToHexStringLower(SHA256.HashData(file.Content)), saved.Value));
                }

                // Its version moves with this save, so that nobody takes the cost sheet back at the same moment without seeing that its prices are with the customer. It is the one that was read before those prices:
                // when somebody has taken it back since, this save is refused and everything is judged again.
                board.Sheet.RecordOffered();
            }

            move();
            await db.SaveChangesAsync(cancellationToken);
            return files;
        }
        catch
        {
            foreach (var name in stored)
            {
                await store.DeleteAsync(name, CancellationToken.None);
            }

            throw;
        }
    }

    /// <summary>The files a version went out with, to send them again.</summary>
    public async Task<Result<IReadOnlyList<OutgoingAttachment>>> KeptAsync(ProposalRevision revision, CancellationToken cancellationToken)
    {
        var kept = await DocumentsOf(revision.Id).AsNoTracking().OrderBy(file => file.Id).ToListAsync(cancellationToken);
        var files = new List<OutgoingAttachment>();
        foreach (var file in kept)
        {
            var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
            if (opened.IsFailure)
            {
                return ProposalErrorsOf.DocumentGone;
            }

            await using var content = opened.Value;
            using var bytes = new MemoryStream();
            await content.CopyToAsync(bytes, cancellationToken);
            files.Add(new OutgoingAttachment(file.FileName, file.ContentType, bytes.ToArray()));
        }

        return files.Count == 0 ? ProposalErrorsOf.DocumentGone : Result.Success<IReadOnlyList<OutgoingAttachment>>(files);
    }

    /// <summary>The first attempt failed for certain, so nothing went to the customer: what was written down for it goes, and the version is a draft again.</summary>
    /// <returns>The names of the files to throw away once that is saved.</returns>
    public async Task<IReadOnlyList<string>> DropAsync(ProposalRevision revision, CancellationToken cancellationToken)
    {
        revision.Drop();
        db.ProposalLines.RemoveRange(await db.ProposalLines.Where(line => line.RevisionId == revision.Id).ToListAsync(cancellationToken));
        var files = await DocumentsOf(revision.Id).ToListAsync(cancellationToken);
        db.ProposalFiles.RemoveRange(files);
        return files.ConvertAll(file => file.StorageName);
    }

    private IQueryable<ProposalFile> DocumentsOf(long revisionId) => db.ProposalFiles.Where(file => file.RevisionId == revisionId && file.Kind == ProposalFileKind.Document);

    private static Error? MailProblem(Proposal proposal, ProposalContent content) =>
        content.Recipient is null ? ProposalErrorsOf.NoRecipient
        : content.Subject?.Contains(proposal.Number, StringComparison.OrdinalIgnoreCase) != true ? ProposalErrorsOf.SubjectLacksNumber(proposal.Number)
        : content.Body is null ? ProposalErrorsOf.NoMessage
        : null;
}

/// <summary>
/// Sends the latest version to the customer from the organization's mailbox, as <see cref="SendQuotationRevisionHandler"/> sends a revision to a supplier: judged first, written down and marked as on its way;
/// then the mail, with nothing of the database open; and last what came of it. The subject ends with a reference to the proposal and its version, so that the customer's answer is put with the right one. Asking
/// twice sends once.
/// </summary>
internal sealed class SendProposalHandler(
    IAdministrationDb db,
    ProposalWriter writer,
    ProposalRelease release,
    ProposalLoader loader,
    ProposalDetails details,
    IPrivateFileStore store,
    IMailGateway mail,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<SendProposalCommand, ProposalDetail>
{
    /// <summary>How long a mail that is on its way keeps another try waiting: what the mail service is given to answer, and more.</summary>
    private static readonly TimeSpan OnItsWay = RevisionSending.OnItsWay;

    private sealed record Prepared(OutgoingMail Mail, int Revision, string RfqNumber);

    public async Task<Result<ProposalDetail>> HandleAsync(SendProposalCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var prepared = await Attempts.OfAsync<Prepared>(db, () => PrepareAsync(command, me, cancellationToken));
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        // Nothing of the database is open while the mail service is asked. From here on it is finished whether or not the person stays to see it: the mail is on its way.
        var (outgoing, number, rfqNumber) = prepared.Value;
        var sent = await mail.SendAsync(outgoing, CancellationToken.None);

        // What came of it is kept even if the person has gone away: the mail either left or it did not.
        IReadOnlyList<string> discarded = [];
        var recorded = await Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            discarded = [];
            var proposal = await db.Proposals.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, CancellationToken.None);
            var revision = proposal is null ? null : await loader.RevisionAsync(proposal, number, track: true, CancellationToken.None);
            if (proposal is null || revision is null)
            {
                return ProposalErrorsOf.NotFound;
            }

            if (sent.IsSuccess)
            {
                var by = FinancialSupport.ChangeBy(me, time);
                revision.MarkSent(by);
                proposal.RecordSent(rfqNumber, by, byMail: true);
                db.ProposalMails.Add(ProposalMail.Create(
                    revision,
                    new ProposalMailContent(ProposalMailDirection.Sent, MessageId: null, by.At, by.ByName, SenderAddress: null, outgoing.Subject, outgoing.Body)));
            }
            else if (!sent.Error.MayHaveGone())
            {
                revision.MarkFailed(sent.Error.Message);
                proposal.RecordSending();
                discarded = revision.WasSent ? [] : await release.DropAsync(revision, CancellationToken.None);
            }

            await db.SaveChangesAsync(CancellationToken.None);
            return await details.OfAsync(proposal, CancellationToken.None);
        });

        foreach (var name in discarded)
        {
            await store.DeleteAsync(name, CancellationToken.None);
        }

        return sent.IsFailure ? sent.Error : recorded;
    }

    private async Task<Result<Prepared>> PrepareAsync(SendProposalCommand command, SecuritySnapshot me, CancellationToken cancellationToken)
    {
        var opened = await writer.OpenAsync(command.Id, command.Input.Version!.Value, cancellationToken);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var board = opened.Value;
        var (proposal, revision) = (board.Proposal, board.Revision);
        if (!revision.CanBeSent)
        {
            return ProposalRevisionErrors.AlreadySent(revision.Number);
        }

        // Somebody has only just asked for it to be sent, and the answer is still out.
        if (revision.Sending == ProposalSending.Sending && revision.ModifiedAt is { } touched && time.GetUtcNow() - touched < OnItsWay)
        {
            return ProposalErrorsOf.BeingSent;
        }

        var state = board.With(command.Input);
        if (state.IsFailure)
        {
            return state.Error;
        }

        if (await release.WhyNotAsync(board, state.Value, command.Input, byMail: true, cancellationToken) is { } why)
        {
            return why;
        }

        IReadOnlyList<OutgoingAttachment> files = [];
        if (revision.WasSent)
        {
            var kept = await release.KeptAsync(revision, cancellationToken);
            if (kept.IsFailure)
            {
                return kept.Error;
            }

            files = kept.Value;
        }

        var made = await release.KeepAsync(
            board,
            state.Value,
            () =>
            {
                var begun = revision.BeginSend();
                if (begun.IsFailure)
                {
                    throw new InvalidOperationException(begun.Error.Message);
                }

                proposal.RecordSending();
            },
            cancellationToken);

        var content = revision.Content();
        var rfqNumber = await db.RfqsIncludingDeleted().AsNoTracking().Where(rfq => rfq.Id == proposal.RfqId).Select(rfq => rfq.Number).FirstAsync(cancellationToken);
        var outgoing = new OutgoingMail(
            me.UserId,
            revision.RequestId,
            content.Recipient!,
            [.. content.Cc.Where(address => !string.Equals(address, content.Recipient, StringComparison.OrdinalIgnoreCase)).Take(MailLimits.MaxRecipients - 1)],
            MailReferences.Append(content.Subject!, proposal.Id, revision.Number),
            content.Body!,
            files.Count > 0 ? files : made);
        return new Prepared(outgoing, revision.Number, rfqNumber);
    }
}

/// <summary>
/// The latest version goes to the customer some other way: a person puts it into the customer's portal, or hands it over. Everything is written down as if it had been mailed, and its files are there to be
/// taken along. No mail is written, so none is needed.
/// </summary>
internal sealed class MarkProposalSentHandler(IAdministrationDb db, ProposalWriter writer, ProposalRelease release, ProposalDetails details, ICallerSecurity caller, TimeProvider time)
    : IHandler<MarkProposalSentCommand, ProposalDetail>
{
    public Task<Result<ProposalDetail>> HandleAsync(MarkProposalSentCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var opened = await writer.OpenAsync(command.Id, command.Input.Version!.Value, cancellationToken);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            var board = opened.Value;
            var (proposal, revision) = (board.Proposal, board.Revision);
            if (!revision.MailCanChange)
            {
                return revision.Sending == ProposalSending.Sending ? ProposalRevisionErrors.OnItsWay(revision.Number) : ProposalRevisionErrors.AlreadySent(revision.Number);
            }

            var state = board.With(command.Input);
            if (state.IsFailure)
            {
                return state.Error;
            }

            if (await release.WhyNotAsync(board, state.Value, command.Input, byMail: false, cancellationToken) is { } why)
            {
                return why;
            }

            var rfqNumber = await db.RfqsIncludingDeleted().AsNoTracking().Where(rfq => rfq.Id == proposal.RfqId).Select(rfq => rfq.Number).FirstAsync(cancellationToken);
            var by = FinancialSupport.ChangeBy(me, time);
            await release.KeepAsync(
                board,
                state.Value,
                () =>
                {
                    var marked = revision.MarkSentAnotherWay(command.Input.Way, by);
                    if (marked.IsFailure)
                    {
                        throw new InvalidOperationException(marked.Error.Message);
                    }

                    proposal.RecordSent(rfqNumber, by, byMail: false);
                },
                cancellationToken);
            return await details.OfAsync(proposal, cancellationToken);
        });
}
