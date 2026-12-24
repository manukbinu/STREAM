using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>A proposal with the two records it stands on. Their versions have the same numbers: what begins, ends or is taken back in one does so in all three, in one save.</summary>
internal sealed record ProposalRound(Proposal Proposal, CostSheet Sheet, PriceComparison Comparison);

/// <summary>
/// The rounds a proposal goes through with its customer (docs/adr/0071). Whoever may do this with the proposal needs no right to the other two for it: they are taken along, and are not shown.
/// </summary>
internal sealed class ProposalRounds(IAdministrationDb db, ProposalStarts starts, Notifier notifier)
{
    public async Task<Result<ProposalRound>> OpenAsync(long id, CancellationToken cancellationToken)
    {
        var proposal = await db.Proposals.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (proposal is null)
        {
            return ProposalErrorsOf.NotFound;
        }

        var sheet = await db.CostSheets.FirstAsync(candidate => candidate.Id == proposal.CostSheetId, cancellationToken);
        var comparison = await db.PriceComparisons.FirstAsync(candidate => candidate.Id == sheet.ComparisonId, cancellationToken);
        return new ProposalRound(proposal, sheet, comparison);
    }

    /// <summary>
    /// Why what somebody asked for does not happen; null when it does. If somebody else was first, the second one is told what became of the proposal, and not only that they are too late.
    /// </summary>
    public Error? Refusal(ProposalRound round, uint version, Result outcome)
    {
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        if (db.VersionOf(round.Proposal) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(round.Proposal, version);
        return null;
    }

    /// <summary>
    /// Gives all three their next version: the comparison a completed copy, which stays as it is unless somebody takes it back; the cost sheet a draft with everything people had set, which has to be approved
    /// again; and the proposal a draft with the same terms, whose mail says that it is a revision.
    /// </summary>
    public async Task StartNextAsync(ProposalRound round, ProposalRevision before, string? changeNote, StatusChange by, CancellationToken cancellationToken)
    {
        var (proposal, sheet, comparison) = round;
        var compared = await db.PriceComparisonRevisions.AsNoTracking().FirstAsync(revision => revision.ComparisonId == comparison.Id && revision.Number == before.Number, cancellationToken);
        var costed = await db.CostSheetRevisions.AsNoTracking().FirstAsync(revision => revision.CostSheetId == sheet.Id && revision.Number == before.Number, cancellationToken);

        comparison.AddRevision(proposal.Number);
        var comparisonNext = PriceComparisonRevision.NextOf(comparison, compared);
        db.PriceComparisonRevisions.Add(comparisonNext);
        var lines = await db.PriceComparisonLines.AsNoTracking().Where(line => line.RevisionId == compared.Id).OrderBy(line => line.Number).ToListAsync(cancellationToken);
        var lineIds = lines.ConvertAll(line => line.Id);
        var offers = (await db.PriceComparisonOffers.AsNoTracking().Where(offer => lineIds.Contains(offer.LineId)).OrderBy(offer => offer.Id).ToListAsync(cancellationToken)).ToLookup(offer => offer.LineId);
        foreach (var line in lines)
        {
            var copy = line.CopyTo(comparisonNext);
            db.PriceComparisonLines.Add(copy);
            db.PriceComparisonOffers.AddRange(offers[line.Id].Select(offer => offer.CopyTo(copy)));
        }

        sheet.AddRevision(proposal.Number, by);
        var sheetNext = CostSheetRevision.NextOf(sheet, costed);
        db.CostSheetRevisions.Add(sheetNext);
        var charges = await db.CostSheetCharges.AsNoTracking().Where(charge => charge.RevisionId == costed.Id).OrderBy(charge => charge.Id).ToListAsync(cancellationToken);
        db.CostSheetCharges.AddRange(charges.Select(charge => charge.CopyTo(sheetNext)));

        var rfq = await db.RfqsIncludingDeleted().AsNoTracking().FirstAsync(candidate => candidate.Id == proposal.RfqId, cancellationToken);
        var names = await starts.NamesAsync(proposal.Number, rfq, before.ContactName, cancellationToken);
        var next = ProposalRevision.NextOf(
            proposal,
            before,
            changeNote,
            ProposalStarts.Cut(ProposalTexts.RevisionSubject(proposal.LatestRevision, names), ProposalRevision.MaxSubject),
            ProposalStarts.Cut(ProposalTexts.RevisionBody(proposal.LatestRevision, names), ProposalRevision.MaxBody),
            by.ByName);
        db.ProposalRevisions.Add(next);
        var terms = await db.ProposalTerms.AsNoTracking().Where(term => term.RevisionId == before.Id).OrderBy(term => term.Position).ToListAsync(cancellationToken);
        db.ProposalTerms.AddRange(terms.Select(term => ProposalTerm.Create(next, term.Position, term.Text())));
    }

    /// <summary>
    /// Takes the latest version, which never went to the customer, away from all three. The one before it counts again as it was: completed, approved and sent. A file somebody put in is not lost with it: it goes
    /// to the version before.
    /// </summary>
    public async Task RemoveLatestAsync(ProposalRound round, ProposalRevision unsent, ProposalRevision before, CancellationToken cancellationToken)
    {
        var (proposal, sheet, comparison) = round;
        foreach (var file in await db.ProposalFiles.Where(file => file.RevisionId == unsent.Id).ToListAsync(cancellationToken))
        {
            file.AttachTo(before);
        }

        db.ProposalTerms.RemoveRange(await db.ProposalTerms.Where(term => term.RevisionId == unsent.Id).ToListAsync(cancellationToken));
        db.ProposalRevisions.Remove(unsent);

        var costed = await db.CostSheetRevisions.Where(revision => revision.CostSheetId == sheet.Id && revision.Number >= before.Number).ToDictionaryAsync(revision => revision.Number, cancellationToken);
        var sheetGoes = costed[unsent.Number];
        if (sheet.Status == CostSheetStatus.Submitted)
        {
            await notifier.ResolveCostSheetRequestsAsync(sheet.Id, cancellationToken);
        }

        sheet.RemoveLatestRevision(proposal.Number, costed[before.Number]);
        db.CostSheetLines.RemoveRange(await db.CostSheetLines.Where(line => line.RevisionId == sheetGoes.Id).ToListAsync(cancellationToken));
        db.CostSheetCharges.RemoveRange(await db.CostSheetCharges.Where(charge => charge.RevisionId == sheetGoes.Id).ToListAsync(cancellationToken));
        db.CostSheetRevisions.Remove(sheetGoes);

        comparison.RemoveLatestRevision(proposal.Number);
        var comparisonGoes = await db.PriceComparisonRevisions.FirstAsync(revision => revision.ComparisonId == comparison.Id && revision.Number == unsent.Number, cancellationToken);
        var lines = await db.PriceComparisonLines.Where(line => line.RevisionId == comparisonGoes.Id).ToListAsync(cancellationToken);
        var lineIds = lines.ConvertAll(line => line.Id);
        db.PriceComparisonOffers.RemoveRange(await db.PriceComparisonOffers.Where(offer => lineIds.Contains(offer.LineId)).ToListAsync(cancellationToken));
        db.PriceComparisonLines.RemoveRange(lines);
        db.PriceComparisonRevisions.Remove(comparisonGoes);
    }

    /// <summary>The work on the RFQ has ended: nothing in the other two can be changed any more either.</summary>
    public static void Close(ProposalRound round, ProposalOutcome outcome)
    {
        round.Sheet.Close(outcome, round.Proposal.Number);
        round.Comparison.Close(outcome, round.Proposal.Number);
    }
}

/// <summary>
/// The customer has the proposal and asked for something else: the next version of all three begins, with a note of what was asked. Nothing goes to the customer yet, and what they have stays readable.
/// </summary>
internal sealed class AddProposalRevisionHandler(IAdministrationDb db, ProposalRounds rounds, ProposalLoader loader, ProposalDetails details, ICallerSecurity caller, TimeProvider time)
    : IHandler<AddProposalRevisionCommand, ProposalDetail>
{
    public Task<Result<ProposalDetail>> HandleAsync(AddProposalRevisionCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var opened = await rounds.OpenAsync(command.Id, cancellationToken);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            // While nobody can say whether the latest version left, it is neither sent nor to be replaced.
            var round = opened.Value;
            var proposal = round.Proposal;
            var before = (await loader.RevisionAsync(proposal, proposal.LatestRevision, track: false, cancellationToken))!;
            if (before.Sending == ProposalSending.Sending)
            {
                return ProposalRevisionErrors.OnItsWay(before.Number);
            }

            if (rounds.Refusal(round, command.Version!.Value, proposal.AddRevision()) is { } refusal)
            {
                return refusal;
            }

            await rounds.StartNextAsync(round, before, command.ChangeNote, FinancialSupport.ChangeBy(me, time), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(proposal, cancellationToken);
        });
}

internal sealed class RemoveProposalRevisionHandler(IAdministrationDb db, ProposalRounds rounds, ProposalLoader loader, ProposalDetails details)
    : IHandler<RemoveProposalRevisionCommand, ProposalDetail>
{
    public Task<Result<ProposalDetail>> HandleAsync(RemoveProposalRevisionCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            var opened = await rounds.OpenAsync(command.Id, cancellationToken);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            var round = opened.Value;
            var proposal = round.Proposal;
            if (await loader.RevisionAsync(proposal, command.Number, track: true, cancellationToken) is not { } unsent)
            {
                return ProposalErrorsOf.VersionNotFound;
            }

            // One that may be on its way counts as sent, although nobody can say so yet.
            if (unsent.Number != proposal.LatestRevision || unsent.WasSent || await loader.RevisionAsync(proposal, command.Number - 1, track: false, cancellationToken) is not { } before)
            {
                return ProposalErrors.RevisionStays;
            }

            if (rounds.Refusal(round, command.Version!.Value, proposal.RemoveLatestRevision()) is { } refusal)
            {
                return refusal;
            }

            await rounds.RemoveLatestAsync(round, unsent, before, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(proposal, cancellationToken);
        });
}

/// <summary>The customer accepted what it was sent last. Its order can be named, with a file that was uploaded for it. All three are locked from then on.</summary>
internal sealed class FinaliseProposalHandler(IAdministrationDb db, ProposalRounds rounds, ProposalLoader loader, ProposalDetails details, ICallerSecurity caller, TimeProvider time)
    : IHandler<FinaliseProposalCommand, ProposalDetail>
{
    public Task<Result<ProposalDetail>> HandleAsync(FinaliseProposalCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var opened = await rounds.OpenAsync(command.Id, cancellationToken);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            var (round, input) = (opened.Value, command.Input);
            var finalised = round.Proposal.Finalise(input.CustomerOrderNumber, input.CustomerOrderDate, FinancialSupport.ChangeBy(me, time));
            if (rounds.Refusal(round, input.Version!.Value, finalised) is { } refusal)
            {
                return refusal;
            }

            if (input.FileId is { } fileId)
            {
                if (await db.OwnUploadsAsync([fileId], me.UserId, cancellationToken) is not [var order])
                {
                    return ProposalErrorsOf.OrderFileNotFound;
                }

                order.BecomeOrderOf((await loader.RevisionAsync(round.Proposal, round.Proposal.LatestRevision, track: false, cancellationToken))!);
            }

            ProposalRounds.Close(round, ProposalOutcome.Finalised);
            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(round.Proposal, cancellationToken);
        });
}

/// <summary>The customer did not accept it, for a reason that is kept. All three are locked from then on.</summary>
internal sealed class NotAcceptProposalHandler(IAdministrationDb db, ProposalRounds rounds, ProposalDetails details, ICallerSecurity caller, TimeProvider time)
    : IHandler<NotAcceptProposalCommand, ProposalDetail>
{
    public Task<Result<ProposalDetail>> HandleAsync(NotAcceptProposalCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var opened = await rounds.OpenAsync(command.Id, cancellationToken);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            var round = opened.Value;
            var ended = round.Proposal.NotAccept(command.Input.Reason, FinancialSupport.ChangeBy(me, time));
            if (rounds.Refusal(round, command.Input.Version!.Value, ended) is { } refusal)
            {
                return refusal;
            }

            ProposalRounds.Close(round, ProposalOutcome.NotAccepted);
            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(round.Proposal, cancellationToken);
        });
}

/// <summary>
/// It was ended too soon: it is with the customer again, and all three are unlocked. That takes a right of its own, and a reason. What was taken for the customer's order stays, as a file like any other.
/// </summary>
internal sealed class ReopenProposalHandler(IAdministrationDb db, ProposalRounds rounds, ProposalDetails details, ICallerSecurity caller, TimeProvider time)
    : IHandler<ReopenProposalCommand, ProposalDetail>
{
    public Task<Result<ProposalDetail>> HandleAsync(ReopenProposalCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProposalDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var opened = await rounds.OpenAsync(command.Id, cancellationToken);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            var round = opened.Value;
            var reopened = round.Proposal.Reopen(command.Input.Reason, FinancialSupport.ChangeBy(me, time));
            if (rounds.Refusal(round, command.Input.Version!.Value, reopened) is { } refusal)
            {
                return refusal;
            }

            foreach (var file in await db.ProposalFiles.Where(file => file.ProposalId == round.Proposal.Id && file.Kind == ProposalFileKind.Order).ToListAsync(cancellationToken))
            {
                file.BecomeOrdinary();
            }

            round.Sheet.Unlock(round.Proposal.Number);
            round.Comparison.Unlock(round.Proposal.Number);
            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(round.Proposal, cancellationToken);
        });
}
