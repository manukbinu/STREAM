using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Application.Organization;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// What a new proposal starts from, for a person to look over and change: how long it is valid from the bid of the RFQ, the VAT and the words of the mail from the company's settings, the payment terms and the
/// terms and conditions from the customer, the delivery terms from the RFQ, and whom it goes to from the RFQ's buyer. What nobody has said is left empty, never guessed.
/// </summary>
internal sealed class ProposalStarts(IAdministrationDb db, EnquiryLetterhead letterhead)
{
    public async Task<(ProposalContent Content, IReadOnlyList<ProposalTermText> Terms)> OfAsync(string number, Rfq rfq, CancellationToken cancellationToken)
    {
        var settings = await db.RfqSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var validity = await db.RfqBids.AsNoTracking().Where(bid => bid.RfqId == rfq.Id).Select(bid => bid.BidValidityDays).FirstOrDefaultAsync(cancellationToken);
        var paymentScheduleId = await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking().Where(customer => customer.Id == rfq.CustomerId).Select(customer => customer.PaymentScheduleId).FirstOrDefaultAsync(cancellationToken);
        var payment = paymentScheduleId is { } scheduleId
            ? await db.AcrossBranches<PaymentSchedule>(includeDeleted: true).AsNoTracking().Where(schedule => schedule.Id == scheduleId).Select(schedule => schedule.Name).FirstOrDefaultAsync(cancellationToken)
            : null;

        // The terms the customer has, as they read today. One that has been switched off since is not put into anything new.
        var termIds = await db.CustomerTerms.AsNoTracking().Where(link => link.CustomerId == rfq.CustomerId).Select(link => link.TermsId).ToListAsync(cancellationToken);
        var terms = await db.AcrossBranches<TermsAndConditions>().AsNoTracking()
            .Where(candidate => termIds.Contains(candidate.Id) && candidate.IsActive)
            .OrderBy(candidate => candidate.Title).ThenBy(candidate => candidate.Id)
            .Select(candidate => new ProposalTermText(candidate.Title, candidate.Body))
            .Take(ProposalTerm.MaxTerms)
            .ToListAsync(cancellationToken);

        var names = await NamesAsync(number, rfq, rfq.BuyerName, cancellationToken);
        return (
            new ProposalContent(
                validity is >= 1 and <= ProposalRevision.MaxValidityDays ? validity : null,
                settings is null ? RfqSettings.DefaultProposalVatPercent : settings.ProposalVatPercent,
                payment,
                OrgText.Clean($"{rfq.Incoterm} {rfq.IncotermPlace}"),
                rfq.BuyerName,
                OrgText.IsEmail(rfq.BuyerEmail) ? rfq.BuyerEmail : null,
                [],
                Cut(ProposalTexts.Fill(settings?.ProposalSubject ?? ProposalTexts.DefaultSubject, names), ProposalRevision.MaxSubject),
                Cut(ProposalTexts.Fill(settings?.ProposalBody ?? ProposalTexts.DefaultBody, names), ProposalRevision.MaxBody)),
            terms);
    }

    /// <summary>What the words of a mail are filled in with.</summary>
    /// <param name="contact">Whom the proposal is for.</param>
    public async Task<ProposalMailNames> NamesAsync(string number, Rfq rfq, string? contact, CancellationToken cancellationToken) =>
        new(number, OrgText.Clean(rfq.CustomerRfqNumber), OrgText.Clean(contact), (await letterhead.ReadAsync(rfq.CompanyId, cancellationToken)).CompanyName);

    public static string Cut(string text, int max) => text.Length <= max ? text : text[..max];
}

/// <summary>Puts what a person has set into the rows of a proposal, and says in the log what that changes: which parts, and which items; no price, no address and nothing that was written.</summary>
internal sealed class ProposalWriter(IAdministrationDb db, ProposalLoader loader)
{
    /// <summary>The proposal with this id and its latest version, to be changed by somebody who was looking at this version of the record.</summary>
    public async Task<Result<ProposalBoard>> OpenAsync(long id, uint version, CancellationToken cancellationToken)
    {
        var proposal = await db.Proposals.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (proposal is null)
        {
            return ProposalErrorsOf.NotFound;
        }

        if (proposal.IsClosed)
        {
            return ProposalErrors.Closed(proposal.Number, proposal.Status);
        }

        if (db.VersionOf(proposal) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(proposal, version);
        return await loader.DraftAsync(proposal, track: true, cancellationToken);
    }

    /// <summary>
    /// Whether this version can take what a person has put in. What went to the customer stays; when the mail came back, its address and its words can still be put right, and nothing else.
    /// </summary>
    public static Error? WhyNot(ProposalBoard board, ProposalState state)
    {
        var revision = board.Revision;
        var saved = board.Saved();
        if (!revision.MailCanChange && !state.Content.HasSameMail(saved.Content))
        {
            return revision.Sending == ProposalSending.Sending ? ProposalRevisionErrors.OnItsWay(revision.Number) : ProposalErrors.NotChangeable(board.Proposal.Number);
        }

        var isSameDocument = state.Content.HasSameDocument(saved.Content) && state.Words.SequenceEqual(saved.Words) && state.Terms.SequenceEqual(saved.Terms);
        return revision.WasSent && !isSameDocument ? ProposalErrors.NotChangeable(board.Proposal.Number) : null;
    }

    /// <returns>The terms as they stand now, and whether anything changed: nothing is written for a save that says what is already there.</returns>
    public (IReadOnlyList<ProposalTerm> Terms, bool Changed) Write(ProposalBoard board, ProposalState state)
    {
        var parts = board.Revision.Change(state.Content).ToList();
        var numbers = board.Basis.Items.ToDictionary(item => item.Key, item => item.Number, StringComparer.Ordinal);
        var worded = board.Revision.ChangeWords(state.Words);
        if (worded.Count > 0)
        {
            var which = worded.Where(numbers.ContainsKey).Select(key => numbers[key]).Order().ToList();
            parts.Add(which.Count == 0 ? "the wording of an item that is left out" : $"the wording of {PriceComparing.Items(which)}");
        }

        // The terms there are take what is wanted, in its order; more are made, and those that are left over go.
        var held = board.Terms.OrderBy(term => term.Position).ToList();
        var terms = new List<ProposalTerm>();
        var changed = held.Count != state.Terms.Count;
        foreach (var (place, text) in state.Terms.Index())
        {
            if (place < held.Count)
            {
                changed |= held[place].Change(text);
                terms.Add(held[place]);
                continue;
            }

            var made = ProposalTerm.Create(board.Revision, place + 1, text);
            db.ProposalTerms.Add(made);
            terms.Add(made);
        }

        db.ProposalTerms.RemoveRange(held.Skip(state.Terms.Count));
        if (changed)
        {
            parts.Add("the terms and conditions");
        }

        if (parts.Count == 0)
        {
            return (terms, false);
        }

        board.Proposal.RecordSaved(parts);
        return (terms, true);
    }
}

/// <summary>
/// Makes the proposal of an RFQ whose cost sheet is approved, in the RFQ's own branch: a draft with the approved prices and everything else as far as it is known. An RFQ has one.
/// </summary>
internal sealed class CreateProposalHandler(
    IAdministrationDb db,
    OrgContext org,
    DocumentNumberService numbers,
    ProposalStarts starts,
    ProposalDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<CreateProposalCommand, ProposalDetail>
{
    public async Task<Result<ProposalDetail>> HandleAsync(CreateProposalCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var rfq = await db.Rfqs.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == command.Input.RfqId, cancellationToken);
        if (rfq is null)
        {
            return ProposalErrorsOf.RfqUnavailable;
        }

        // Taken before looking at what there is: whoever is making one in this company at this moment is waited for, and what they made is then seen. A refusal gives the number back.
        var number = await numbers.NextProposalNumberAsync(cancellationToken);
        var held = await db.Proposals.AsNoTracking().Where(proposal => proposal.RfqId == rfq.Id).Select(proposal => proposal.Number).FirstOrDefaultAsync(cancellationToken);
        if (held is not null)
        {
            return ProposalErrorsOf.AlreadyThere(rfq.Number, held);
        }

        var sheet = await db.CostSheets.FirstOrDefaultAsync(candidate => candidate.RfqId == rfq.Id, cancellationToken);
        if (sheet is null)
        {
            return ProposalErrorsOf.RfqUnavailable;
        }

        if (sheet.Status != CostSheetStatus.Approved)
        {
            return ProposalErrorsOf.CostSheetOpen;
        }

        org.WorkInBranchOf(rfq);
        var by = FinancialSupport.ChangeBy(me, time);
        var proposal = Proposal.Create(number, sheet, by);
        db.Proposals.Add(proposal);
        var (content, terms) = await starts.OfAsync(number, rfq, cancellationToken);
        var first = ProposalRevision.FirstOf(proposal, content, by.ByName);
        db.ProposalRevisions.Add(first);
        db.ProposalTerms.AddRange(terms.Select((term, place) => ProposalTerm.Create(first, place + 1, term)));

        // The cost sheet's version moves with this save, so that nobody deletes it at the same moment without seeing the proposal.
        sheet.RecordOffered();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ProposalErrorsOf.AlreadyThere();
        }

        return await details.OfAsync(proposal, cancellationToken);
    }
}

internal sealed class SaveProposalHandler(IAdministrationDb db, ProposalWriter writer, ProposalDetails details) : IHandler<SaveProposalCommand, ProposalDetail>
{
    public async Task<Result<ProposalDetail>> HandleAsync(SaveProposalCommand command, CancellationToken cancellationToken)
    {
        var opened = await writer.OpenAsync(command.Id, command.Input.Version!.Value, cancellationToken);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var board = opened.Value;
        var state = board.With(command.Input);
        if (state.IsFailure)
        {
            return state.Error;
        }

        if (ProposalWriter.WhyNot(board, state.Value) is { } refusal)
        {
            return refusal;
        }

        if (writer.Write(board, state.Value).Changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return await details.OfAsync(board.Proposal, cancellationToken);
    }
}

internal sealed class DeleteProposalHandler(IAdministrationDb db, ProposalLoader loader) : IHandler<DeleteProposalCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteProposalCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var proposal = await db.ProposalsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (proposal is null)
            {
                return ProposalErrorsOf.NotFound;
            }

            // Its versions, terms and files stay as they are and come back with it.
            if (!proposal.IsDeleted)
            {
                var allowed = proposal.CanBeDeleted();
                if (allowed.IsFailure)
                {
                    return allowed.Error;
                }

                // One that may be on its way counts as sent, although nobody can say so yet.
                if (await loader.RevisionAsync(proposal, proposal.LatestRevision, track: false, cancellationToken) is { WasSent: true })
                {
                    return ProposalErrors.WasSent(proposal.Number);
                }

                db.Proposals.Remove(proposal);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreProposalHandler(IAdministrationDb db, ProposalDetails details) : IHandler<RestoreProposalCommand, ProposalDetail>
{
    public Task<Result<ProposalDetail>> HandleAsync(RestoreProposalCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            var proposal = await db.ProposalsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (proposal is null)
            {
                return ProposalErrorsOf.NotFound;
            }

            if (proposal.IsDeleted)
            {
                // An RFQ has one proposal: if another was made since, this one stays deleted. And its prices are the cost sheet's, so that one has to be there.
                var other = await db.Proposals.AsNoTracking().Where(candidate => candidate.RfqId == proposal.RfqId).Select(candidate => candidate.Number).FirstOrDefaultAsync(cancellationToken);
                if (other is not null)
                {
                    var rfq = await db.Rfqs.AsNoTracking().Where(candidate => candidate.Id == proposal.RfqId).Select(candidate => candidate.Number).FirstOrDefaultAsync(cancellationToken);
                    return ProposalErrorsOf.AlreadyThere(rfq ?? "The RFQ", other);
                }

                var sheet = await db.CostSheetsIncludingDeleted().FirstAsync(candidate => candidate.Id == proposal.CostSheetId, cancellationToken);
                if (sheet.IsDeleted)
                {
                    return ProposalErrorsOf.CostSheetDeleted;
                }

                var restored = proposal.Restore();
                if (restored.IsFailure)
                {
                    return restored.Error;
                }

                sheet.RecordOffered();
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
                {
                    return ProposalErrorsOf.AlreadyThere();
                }
            }

            return await details.OfAsync(proposal, cancellationToken);
        });
}

// ---- Files ------------------------------------------------------------------------------------------------------------------------

/// <summary>Keeps a file a person puts in with a proposal. What it is, is decided by reading its bytes; it belongs to nobody until somebody puts it in, and is thrown away if nobody does within a day.</summary>
internal sealed class UploadProposalFileHandler(IAdministrationDb db, IPrivateFileStore store, ICallerSecurity caller, TimeProvider time) : IHandler<UploadProposalFileCommand, ProposalFileDetail>
{
    private static readonly TimeSpan UnusedFor = TimeSpan.FromHours(24);
    private const int ClearedAtOnce = 50;

    public async Task<Result<ProposalFileDetail>> HandleAsync(UploadProposalFileCommand command, CancellationToken cancellationToken)
    {
        var rules = RecordFileRules.Proposals;

        // Whoever may change a proposal may give it a file, and whoever may say how it ended may give the customer's order. The endpoint can ask for only one permission, so the choice is made here.
        if (!caller.Allows(PermissionCodes.Operations.Activity.Proposals.Proposal.Edit) && !caller.Allows(PermissionCodes.Operations.Activity.Proposals.Proposal.Finalise))
        {
            return rules.NotAllowed;
        }

        var content = command.Content;
        var judged = rules.Judge(command.Purpose, command.FileName, content);
        if (judged.IsFailure)
        {
            return judged.Error;
        }

        var cutoff = time.GetUtcNow() - UnusedFor;
        var unused = await db.ProposalFiles.Where(file => file.ProposalId == null && file.CreatedAt < cutoff).OrderBy(file => file.Id).Take(ClearedAtOnce).ToListAsync(cancellationToken);
        db.ProposalFiles.RemoveRange(unused);

        var stored = await store.SaveAsync(content, cancellationToken);
        if (stored.IsFailure)
        {
            return rules.StorageUnavailable;
        }

        var accepted = judged.Value;
        var file = ProposalFile.Upload(accepted.FileName, accepted.ContentType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), stored.Value);
        db.ProposalFiles.Add(file);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await store.DeleteAsync(stored.Value, CancellationToken.None);
            throw;
        }

        foreach (var old in unused)
        {
            await store.DeleteAsync(old.StorageName, cancellationToken);
        }

        return ProposalDetails.FileOf(file, revision: null, canRemove: true);
    }
}

internal static class ProposalUploads
{
    /// <summary>The files with these ids that this person has uploaded and that belong to nothing yet.</summary>
    public static async Task<IReadOnlyList<ProposalFile>?> OwnUploadsAsync(this IAdministrationDb db, IReadOnlyList<long> ids, long userId, CancellationToken cancellationToken)
    {
        var uploaded = await db.ProposalFiles
            .Where(file => ids.Contains(file.Id) && file.ProposalId == null && file.Kind == ProposalFileKind.Person && file.CreatedBy == userId)
            .OrderBy(file => file.Id)
            .ToListAsync(cancellationToken);
        return uploaded.Count == ids.Count ? uploaded : null;
    }

    public static string Files(int count) => count == 1 ? "a file" : $"{count} files";
}

/// <summary>Puts files in with the latest version. They are for the company's own people: the customer is sent the proposal itself and nothing else.</summary>
internal sealed class AddProposalFilesHandler(IAdministrationDb db, ProposalLoader loader, ProposalDetails details, ICallerSecurity caller) : IHandler<AddProposalFilesCommand, ProposalDetail>
{
    public Task<Result<ProposalDetail>> HandleAsync(AddProposalFilesCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var proposal = await db.Proposals.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (proposal is null)
            {
                return ProposalErrorsOf.NotFound;
            }

            if (proposal.IsClosed)
            {
                return ProposalErrors.Closed(proposal.Number, proposal.Status);
            }

            var ids = (command.FileIds ?? []).Distinct().ToList();
            if (await db.OwnUploadsAsync(ids, me.UserId, cancellationToken) is not { } files)
            {
                return ProposalErrorsOf.FileNotFound;
            }

            var revision = (await loader.RevisionAsync(proposal, proposal.LatestRevision, track: false, cancellationToken))!;
            var held = await db.ProposalFiles.CountAsync(file => file.RevisionId == revision.Id && file.Kind == ProposalFileKind.Person, cancellationToken);
            if (held + files.Count > ProposalFile.MaxFilesOfAPerson)
            {
                return ProposalErrorsOf.TooManyFiles;
            }

            foreach (var file in files)
            {
                file.AttachTo(revision);
            }

            proposal.RecordRelatedChange($"Added {ProposalUploads.Files(files.Count)} to proposal '{proposal.Number}'", new { files = held }, new { files = held + files.Count });
            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(proposal, cancellationToken);
        });
}

/// <summary>Takes a file away that a person put in. What came with a mail, what was sent and the customer's order stay.</summary>
internal sealed class RemoveProposalFileHandler(IAdministrationDb db, IPrivateFileStore store, ProposalDetails details) : IHandler<RemoveProposalFileCommand, ProposalDetail>
{
    public async Task<Result<ProposalDetail>> HandleAsync(RemoveProposalFileCommand command, CancellationToken cancellationToken)
    {
        string? discarded = null;
        var removed = await Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            discarded = null;
            var proposal = await db.Proposals.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (proposal is null)
            {
                return ProposalErrorsOf.NotFound;
            }

            var file = await db.ProposalFiles.FirstOrDefaultAsync(candidate => candidate.Id == command.FileId && candidate.ProposalId == proposal.Id, cancellationToken);
            if (file is null)
            {
                return RecordFileRules.Proposals.NotFound;
            }

            if (proposal.IsClosed)
            {
                return ProposalErrors.Closed(proposal.Number, proposal.Status);
            }

            if (file.Kind != ProposalFileKind.Person)
            {
                return ProposalErrorsOf.FileStays;
            }

            db.ProposalFiles.Remove(file);
            proposal.RecordRelatedChange($"Removed a file from proposal '{proposal.Number}'");
            await db.SaveChangesAsync(cancellationToken);
            discarded = file.StorageName;
            return await details.OfAsync(proposal, cancellationToken);
        });

        if (discarded is not null)
        {
            await store.DeleteAsync(discarded, CancellationToken.None);
        }

        return removed;
    }
}

/// <summary>A file is read only through its proposal, by someone who may see that proposal.</summary>
internal sealed class GetProposalFileHandler(IAdministrationDb db, IPrivateFileStore store) : IHandler<GetProposalFileQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetProposalFileQuery query, CancellationToken cancellationToken)
    {
        // A deleted proposal can still be looked at (from the list of deleted records), so its files can be read as well.
        if (!await db.ProposalsIncludingDeleted().AnyAsync(proposal => proposal.Id == query.Id, cancellationToken))
        {
            return ProposalErrorsOf.NotFound;
        }

        var file = await db.ProposalFiles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.FileId && candidate.ProposalId == query.Id, cancellationToken);
        if (file is null)
        {
            return RecordFileRules.Proposals.NotFound;
        }

        var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
        return opened.IsFailure ? RecordFileRules.Proposals.NotFound : new RecordFileContent(file.FileName, file.ContentType, opened.Value);
    }
}
