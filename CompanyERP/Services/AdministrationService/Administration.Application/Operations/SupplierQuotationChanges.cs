using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Puts what a person says a supplier answered into one version: its own number and validity, the answers item by item, and the files the person attached. The log says which items and which parts changed,
/// never a price, a remark or the name of a file.
/// </summary>
internal sealed class QuotationAnswers(IAdministrationDb db, ICurrentUser currentUser)
{
    /// <param name="wanted">The answers by the number of the item; an item that is not among them stays as it is.</param>
    /// <returns>Whether anything changed: nothing is written, and nobody is named, for a save that says what is already there.</returns>
    public async Task<Result<bool>> ApplyAsync(
        SupplierQuotation quotation,
        SupplierQuotationRevision revision,
        IReadOnlyList<SupplierQuotationLine> lines,
        IReadOnlyDictionary<int, QuotationLineAnswer> wanted,
        QuotationAnswersInput input,
        StatusChange by,
        CancellationToken cancellationToken)
    {
        var parts = new List<string>();
        var had = new QuotationReply(revision.SupplierReference, revision.ValidUntil, revision.Remarks);
        var reply = Tidy(input.ToReply());
        if (had.SupplierReference != reply.SupplierReference)
        {
            parts.Add("the supplier's quotation number");
        }

        if (had.ValidUntil != reply.ValidUntil)
        {
            parts.Add("how long it is valid");
        }

        if (had.Remarks != reply.Remarks)
        {
            parts.Add("the remarks");
        }

        var changed = new List<int>();
        foreach (var line in lines)
        {
            if (wanted.TryGetValue(line.Number, out var answer) && line.Answer(answer))
            {
                changed.Add(line.Number);
            }
        }

        if (changed.Count > 0)
        {
            parts.Add($"the answers for {(changed.Count == 1 ? "item" : "items")} {string.Join(", ", changed.Order())}");
        }

        (int Before, int After)? files = null;
        if (input.FileIds is { } fileIds)
        {
            var attached = await AttachAsync(revision, [.. fileIds.Distinct()], cancellationToken);
            if (attached.IsFailure)
            {
                return attached.Error;
            }

            if (attached.Value is { } counts)
            {
                files = counts;
                parts.Add("the files");
            }
        }

        if (parts.Count == 0)
        {
            return false;
        }

        revision.Answer(reply, by.At, by.ByName);
        var version = SupplierQuotationRevision.NameOf(revision.Number);
        quotation.RecordAnswers(
            $"Changed {Listed(parts)} in the {(revision.Number == SupplierQuotationRevision.Original ? "original" : version)} of supplier quotation '{quotation.Number}'",
            files is { } old ? new { files = old.Before } : null,
            files is { } now ? new { version, changed = parts, files = now.After } : new { version, changed = parts },
            revision.Number == quotation.LatestRevision,
            by.At);
        return true;
    }

    /// <summary>The files a person put in with this version, as the whole list of them. The ones that came by mail, and the sheets that were sent, are not in it and stay.</summary>
    /// <returns>How many there were and are, or null when nothing changed.</returns>
    private async Task<Result<(int Before, int After)?>> AttachAsync(SupplierQuotationRevision revision, List<long> wanted, CancellationToken cancellationToken)
    {
        var id = revision.Id;
        var held = await db.SupplierQuotationFiles.Where(file => file.RevisionId == id && file.Kind == SupplierQuotationFileKind.Person).ToListAsync(cancellationToken);
        var added = wanted.Where(fileId => held.TrueForAll(file => file.Id != fileId)).ToList();
        var removed = held.Where(file => !wanted.Contains(file.Id)).ToList();
        if (added.Count == 0 && removed.Count == 0)
        {
            return ((int Before, int After)?)null;
        }

        // One's own fresh uploads, and nobody else's.
        var user = currentUser.UserId;
        var uploaded = added.Count == 0
            ? []
            : await db.SupplierQuotationFiles
                .Where(file => added.Contains(file.Id) && file.QuotationId == null && file.Kind == SupplierQuotationFileKind.Person && file.CreatedBy == user)
                .ToListAsync(cancellationToken);
        if (uploaded.Count != added.Count)
        {
            return QuotationErrorsOf.FileUnavailable;
        }

        foreach (var file in uploaded)
        {
            file.AttachTo(revision);
        }

        db.SupplierQuotationFiles.RemoveRange(removed);
        return ((int Before, int After)?)(held.Count, held.Count - removed.Count + uploaded.Count);
    }

    /// <summary>The reply as it is kept, to compare it with what is there.</summary>
    private static QuotationReply Tidy(QuotationReply reply) => new(
        Domain.Organization.OrgText.Clean(reply.SupplierReference),
        reply.ValidUntil,
        string.IsNullOrWhiteSpace(reply.Remarks) ? null : reply.Remarks.ReplaceLineEndings("\n").Trim());

    private static string Listed(List<string> parts) => parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts[..^1])} and {parts[^1]}";
}

/// <summary>
/// Puts in a quotation by hand: what a supplier said on the telephone, on paper, or in a mail that was not read. It is for an RFQ that is approved or has been sent, and a supplier has one for each RFQ.
/// </summary>
internal sealed class AddSupplierQuotationHandler(
    IAdministrationDb db,
    OrgContext org,
    BranchReach reach,
    SupplierQuotationMaker maker,
    QuotationAnswers answers,
    SupplierQuotationDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<AddSupplierQuotationCommand, SupplierQuotationDetail>
{
    public async Task<Result<SupplierQuotationDetail>> HandleAsync(AddSupplierQuotationCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var input = command.Input;
        var rfq = await db.Rfqs.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == input.RfqId, cancellationToken);
        if (rfq is not { IsOpenForEnquiries: true })
        {
            return QuotationErrorsOf.RfqUnavailable;
        }

        var supplier = await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
            .Where(candidate => candidate.Id == input.SupplierId && candidate.IsActive)
            .Select(candidate => new { candidate.Id, candidate.Code })
            .FirstOrDefaultAsync(cancellationToken);
        if (supplier is null)
        {
            return QuotationErrorsOf.SupplierUnavailable;
        }

        var held = await db.SupplierQuotations.AsNoTracking()
            .Where(quotation => quotation.RfqId == rfq.Id && quotation.SupplierId == supplier.Id)
            .Select(quotation => quotation.Number)
            .FirstOrDefaultAsync(cancellationToken);
        if (held is not null)
        {
            return QuotationErrorsOf.AlreadyThere(supplier.Code, held);
        }

        org.WorkInBranchOf(rfq);
        var original = await maker.OriginalAsync(rfq, supplier.Id, cancellationToken);

        // The person answered the items they were shown. If the supplier was written to meanwhile, about fewer of them, the form has to be looked at again.
        var numbers = original.Lines.Where(line => line.RfqLineId is not null).ToDictionary(line => line.RfqLineId!.Value, line => line.Number);
        var answered = input.Lines ?? [];
        if (answered.Any(line => line.RfqLineId is not { } id || !numbers.ContainsKey(id)))
        {
            return QuotationErrorsOf.LinesChanged;
        }

        var by = FinancialSupport.ChangeBy(me, time);
        var made = await maker.MakeAsync(number => SupplierQuotation.ByPerson(number, rfq, supplier.Id, by), original, by.ByName, cancellationToken);
        var applied = await answers.ApplyAsync(
            made.Quotation,
            made.Original,
            made.Lines,
            answered.ToDictionary(line => numbers[line.RfqLineId!.Value], line => line.ToAnswer()),
            input,
            by,
            cancellationToken);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return QuotationErrorsOf.AlreadyThere();
        }

        return await details.OfAsync(made.Quotation, cancellationToken);
    }
}

/// <summary>Changes what a supplier answered in one version. It is guarded by the version of that version's own row, so a mail that comes in meanwhile does not refuse what somebody has typed.</summary>
internal sealed class SaveSupplierQuotationHandler(
    IAdministrationDb db,
    QuotationLoader loader,
    QuotationAnswers answers,
    SupplierQuotationDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<SaveSupplierQuotationCommand, SupplierQuotationDetail>
{
    public async Task<Result<SupplierQuotationDetail>> HandleAsync(SaveSupplierQuotationCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var input = command.Input;
        var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (quotation is null)
        {
            return QuotationErrorsOf.NotFound;
        }

        if (quotation.SupplierId is null)
        {
            return SupplierQuotationErrors.SupplierNotChosen(quotation.Number);
        }

        var context = await loader.LoadAsync(quotation, track: true, cancellationToken);
        if (context.Version(input.VersionNumber!.Value) is not { } revision)
        {
            return QuotationErrorsOf.VersionNotFound;
        }

        if (!context.CanAnswer(revision))
        {
            return SupplierQuotationErrors.VersionStays(revision.Number);
        }

        var version = input.RowVersion!.Value;
        if (db.VersionOf(revision) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(revision, version);

        var lines = context.LinesOf(revision);
        var answered = input.Lines ?? [];
        if (answered.Any(line => line.Number is not { } number || lines.All(held => held.Number != number)))
        {
            return QuotationErrorsOf.LineNotFound;
        }

        var applied = await answers.ApplyAsync(
            quotation,
            revision,
            lines,
            answered.ToDictionary(line => line.Number!.Value, line => line.ToAnswer()),
            input,
            FinancialSupport.ChangeBy(me, time),
            cancellationToken);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        if (applied.Value)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return await details.OfAsync(quotation, cancellationToken);
    }
}

internal sealed class DeleteSupplierQuotationHandler(IAdministrationDb db) : IHandler<DeleteSupplierQuotationCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteSupplierQuotationCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var quotation = await db.SupplierQuotationsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (quotation is null)
            {
                return QuotationErrorsOf.NotFound;
            }

            // Its versions, mails and files stay as they are and come back with it. The mails keep their message ids, so a deleted one is not made again from the same mails.
            if (!quotation.IsDeleted)
            {
                if (await db.ComparisonUsingAsync(quotation.Id, cancellationToken) is { } comparison)
                {
                    return QuotationErrorsOf.UsedByComparison(quotation.Number, comparison);
                }

                db.SupplierQuotations.Remove(quotation);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreSupplierQuotationHandler(IAdministrationDb db, SupplierQuotationDetails details) : IHandler<RestoreSupplierQuotationCommand, SupplierQuotationDetail>
{
    public Task<Result<SupplierQuotationDetail>> HandleAsync(RestoreSupplierQuotationCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<SupplierQuotationDetail>(db, async () =>
        {
            var quotation = await db.SupplierQuotationsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (quotation is null)
            {
                return QuotationErrorsOf.NotFound;
            }

            if (quotation.IsDeleted)
            {
                // A supplier has one quotation for an RFQ: if another was made since, this one stays deleted.
                if (quotation.SupplierId is { } supplierId)
                {
                    var other = await db.SupplierQuotations.AsNoTracking()
                        .Where(candidate => candidate.RfqId == quotation.RfqId && candidate.SupplierId == supplierId)
                        .Select(candidate => candidate.Number)
                        .FirstOrDefaultAsync(cancellationToken);
                    if (other is not null)
                    {
                        var supplier = (await RfqReads.SuppliersAsync(db, [supplierId], cancellationToken)).GetValueOrDefault(supplierId);
                        return QuotationErrorsOf.AlreadyThere(supplier?.Code ?? string.Empty, other);
                    }
                }
                else if (!await db.SupplierQuotationMails.AnyAsync(mail => mail.QuotationId == quotation.Id, cancellationToken))
                {
                    // It was made to keep mails whose supplier was not known, and they have moved to that supplier's own quotation.
                    return QuotationErrorsOf.MailsMoved(quotation.Number);
                }

                var restored = quotation.Restore();
                if (restored.IsFailure)
                {
                    return restored.Error;
                }

                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
                {
                    return QuotationErrorsOf.AlreadyThere();
                }
            }

            return await details.OfAsync(quotation, cancellationToken);
        });
}

/// <summary>Somebody says they have looked at what came in.</summary>
internal sealed class CheckSupplierQuotationHandler(
    IAdministrationDb db,
    QuotationLoader loader,
    SupplierQuotationDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<CheckSupplierQuotationCommand, SupplierQuotationDetail>
{
    public Task<Result<SupplierQuotationDetail>> HandleAsync(CheckSupplierQuotationCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<SupplierQuotationDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (quotation is null)
            {
                return QuotationErrorsOf.NotFound;
            }

            var context = await loader.LoadAsync(quotation, track: false, cancellationToken);
            var marked = quotation.Check(FinancialSupport.ChangeBy(me, time), context.IsAnswered(context.Latest));
            if (marked.IsFailure)
            {
                return marked.Error;
            }

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(quotation, cancellationToken);
        });
}

/// <summary>
/// Says which supplier a quotation is from that came by mail and could not be told. If that supplier has a quotation for the RFQ already, the mails and files move there, once the person has agreed, and this
/// one is deleted: it was never more than a place to keep them.
/// </summary>
internal sealed class ChooseQuotationSupplierHandler(
    IAdministrationDb db,
    BranchReach reach,
    QuotationLoader loader,
    SupplierQuotationMaker maker,
    SupplierQuotationDetails details) : IHandler<ChooseQuotationSupplierCommand, SupplierQuotationDetail>
{
    public async Task<Result<SupplierQuotationDetail>> HandleAsync(ChooseQuotationSupplierCommand command, CancellationToken cancellationToken)
    {
        var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (quotation is null)
        {
            return QuotationErrorsOf.NotFound;
        }

        if (quotation.Status != SupplierQuotationStatus.SupplierToChoose)
        {
            return SupplierQuotationErrors.SupplierAlreadyChosen(quotation.Number);
        }

        var supplier = await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
            .Where(candidate => candidate.Id == command.SupplierId && candidate.IsActive)
            .Select(candidate => new { candidate.Id, candidate.Code })
            .FirstOrDefaultAsync(cancellationToken);
        if (supplier is null)
        {
            return QuotationErrorsOf.SupplierUnavailable;
        }

        var context = await loader.LoadAsync(quotation, track: true, cancellationToken);
        var held = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.RfqId == quotation.RfqId && candidate.SupplierId == supplier.Id, cancellationToken);
        if (held is not null)
        {
            return command.Merge ? await MergeAsync(context, held, supplier.Code, cancellationToken) : QuotationErrorsOf.SupplierHasOne(supplier.Code, held.Number);
        }

        var chosen = quotation.ChooseSupplier(supplier.Id, supplier.Code);
        if (chosen.IsFailure)
        {
            return chosen.Error;
        }

        // Now it is known what the supplier was asked, and the version can hold it.
        var original = await maker.OriginalAsync(context.Rfq, supplier.Id, cancellationToken);
        context.Original.BecomeKnown(original.Asked);
        maker.AddLines(context.Original, original.Lines);
        if (original.Enquiry is { } enquiry && SupplierQuotationMaker.SentMailOf(context.Original, enquiry) is { } mail)
        {
            db.SupplierQuotationMails.Add(mail);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return QuotationErrorsOf.AlreadyThere();
        }

        return await details.OfAsync(quotation, cancellationToken);
    }

    private async Task<Result<SupplierQuotationDetail>> MergeAsync(QuotationContext from, SupplierQuotation held, string supplierCode, CancellationToken cancellationToken)
    {
        // Each is put where it would have been filed, had it been known whose it is: a revision that was sent after it came is not what it answers.
        var theirs = await loader.LoadAsync(held, track: true, cancellationToken);
        foreach (var mail in from.Mails)
        {
            mail.MoveTo(theirs.KnownAt(mail.At));
        }

        var last = from.Mails.Where(mail => mail.Direction == SupplierMailDirection.Received).Select(mail => mail.At).DefaultIfEmpty(from.Quotation.ReceivedAt ?? from.Quotation.CreatedAt).Max();
        foreach (var file in from.Files)
        {
            file.AttachTo(theirs.KnownAt(from.Mails.Find(mail => mail.Id == file.MailId)?.At ?? last));
        }

        held.RecordReply(last, supplierCode, from.Rfq.Number, theirs.KnownAt(last).Number, pricesRead: false);
        from.Quotation.RecordRelatedChange($"Moved the mails of supplier quotation '{from.Quotation.Number}' to '{held.Number}', of supplier '{supplierCode}'");
        db.RemoveKeepingRows(from.Quotation);
        await db.SaveChangesAsync(cancellationToken);
        return await details.OfAsync(held, cancellationToken);
    }
}
