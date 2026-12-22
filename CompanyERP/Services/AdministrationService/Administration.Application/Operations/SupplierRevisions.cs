using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>Looks for the customer in what a revision would tell a supplier, as <see cref="EnquiryPlanner.Warnings"/> does for an enquiry.</summary>
internal sealed class RevisionScreen
{
    private readonly IReadOnlyList<string> needles;
    private readonly IReadOnlyDictionary<long, IReadOnlyList<EnquirySheetCertificate>> certificates;

    private RevisionScreen(IReadOnlyList<string> needles, IReadOnlyDictionary<long, IReadOnlyList<EnquirySheetCertificate>> certificates)
    {
        this.needles = needles;
        this.certificates = certificates;
    }

    public static async Task<RevisionScreen> ForAsync(IAdministrationDb db, EnquiryPlanner planner, Rfq rfq, List<long> rfqLineIds, CancellationToken cancellationToken) =>
        new(await NeedlesAsync(db, rfq, cancellationToken), await planner.CertificatesAsync(rfqLineIds, cancellationToken));

    /// <summary>What the customer of an RFQ is looked for by (<see cref="EnquiryScreening.Needles"/>).</summary>
    public static async Task<IReadOnlyList<string>> NeedlesAsync(IAdministrationDb db, Rfq rfq, CancellationToken cancellationToken)
    {
        var customer = (await RfqReads.CustomersAsync(db, [rfq.CustomerId], cancellationToken)).GetValueOrDefault(rfq.CustomerId);
        return EnquiryScreening.Needles(customer?.Name, customer?.Code, rfq.CustomerRfqNumber, rfq.BuyerName);
    }

    public IReadOnlyList<EnquiryWarning> WarningsOf(QuotationAsked asked, IReadOnlyList<QuotationLineAsked> lines)
    {
        if (needles.Count == 0)
        {
            return [];
        }

        var texts = new List<(string Where, string? Text)> { ("The subject", asked.Subject), ("The message", asked.Body), (EnquiryWarning.DeliveryTerms, asked.DeliveryTerms) };
        foreach (var line in lines)
        {
            var item = string.Create(CultureInfo.InvariantCulture, $"Item {line.Number}");
            texts.Add(($"{item}, description", line.Description));
            texts.Add(($"{item}, specification", line.Specification));
            texts.Add(($"{item}, manufacturer", line.ManufacturerName));
            texts.Add(($"{item}, part number", line.PartNumber));
            foreach (var certificate in line.RfqLineId is { } id ? certificates.GetValueOrDefault(id, []) : [])
            {
                texts.Add(($"{item}, certificate {certificate.Code}", $"{certificate.Name}\n{certificate.Description}"));
            }
        }

        return [.. EnquiryScreening.Find(needles, texts).Select(mention => EnquiryWarning.CustomerNamed(mention.Where))];
    }
}

/// <summary>Makes the sheet of one version of a quotation: the same sheet an enquiry has, which on a revision says which one it is and marks what is asked differently.</summary>
internal sealed class QuotationSheets(IAdministrationDb db, EnquiryLetterhead letterhead, EnquiryPlanner planner)
{
    public async Task<EnquirySheet> SheetAsync(QuotationContext context, SupplierQuotationRevision revision, CancellationToken cancellationToken)
    {
        var head = await letterhead.ReadAsync(context.Rfq.CompanyId, cancellationToken);
        var asked = context.AskedOf(revision);
        var certificates = await planner.CertificatesAsync([.. asked.Select(line => line.RfqLineId).OfType<long>()], cancellationToken);
        var before = context.Version(revision.Number - 1);
        var askedBefore = before is null ? [] : context.AskedOf(before);

        // What was asked before can be the very words a revision was made to take out: the ones that named the customer. They are not brought back by saying what they were.
        var needles = before is null ? [] : await RevisionScreen.NeedlesAsync(db, context.Rfq, cancellationToken);
        bool NamesCustomer(string words) => EnquiryScreening.Names(needles, words);
        var changes = before is null ? new Dictionary<int, QuotationLineChange>() : QuotationChanges.Between(askedBefore, asked, NamesCustomer);
        var leftOut = before is null ? [] : QuotationChanges.LeftOut(askedBefore, asked);

        return new EnquirySheet(
            head.CompanyName,
            head.Lines,
            context.Rfq.Number,
            head.Today,
            context.Supplier?.Code ?? string.Empty,
            context.Supplier?.Name ?? string.Empty,
            revision.ReplyBy,
            revision.Currency,
            revision.DeliveryTerms,
            [.. asked.Select(line => new EnquirySheetLine(
                line.Number,
                line.ItemCode,
                line.Description,
                line.Specification,
                line.ManufacturerName,
                line.PartNumber,
                line.Quantity,
                line.UnitCode,
                line.RequiredDate,
                line.RfqLineId is { } id ? certificates.GetValueOrDefault(id, []) : [],
                changes.TryGetValue(line.Number, out var change) ? string.Join('\n', change.Words) : null))],
            revision.Number,
            [
                .. before is null ? [] : QuotationChanges.Terms(before.Asked(), revision.Asked(), NamesCustomer),
                .. leftOut.Count == 0 ? Array.Empty<string>() : [$"No longer asked for: {(leftOut.Count == 1 ? "item" : "items")} {string.Join(", ", leftOut)}"],
            ]);
    }

    /// <summary>The name a sheet is given: the RFQ's number, which version it is of, and the supplier's ID; never a name.</summary>
    public static string FileName(string rfqNumber, string supplierCode, int revision, string extension) =>
        revision == SupplierQuotationRevision.Original
            ? EnquiryPlanner.FileName(rfqNumber, supplierCode, extension)
            : string.Create(CultureInfo.InvariantCulture, $"{rfqNumber} revision {revision} {supplierCode}.{extension}");
}

/// <summary>What the window for a new revision starts from: the latest version as it was asked, words to start with, and the other suppliers that could be sent the same changes.</summary>
internal sealed class GetQuotationRevisionDraftHandler(
    IAdministrationDb db,
    QuotationLoader loader,
    EnquiryPlanner planner,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<GetQuotationRevisionDraftQuery, QuotationRevisionDraft>
{
    public async Task<Result<QuotationRevisionDraft>> HandleAsync(GetQuotationRevisionDraftQuery query, CancellationToken cancellationToken)
    {
        var quotation = await db.SupplierQuotations.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (quotation is null)
        {
            return QuotationErrorsOf.NotFound;
        }

        if (quotation.SupplierId is not { } supplierId)
        {
            return SupplierQuotationErrors.SupplierNotChosen(quotation.Number);
        }

        var context = await loader.LoadAsync(quotation, track: false, cancellationToken);
        var now = time.GetUtcNow();
        if (RevisionRules.WhyNoNext(context, now) is { } refusal)
        {
            return refusal;
        }

        var latest = context.Latest;
        var number = quotation.LatestRevision + 1;
        var certificates = await RfqReads.LineCertificatesAsync(db, [.. context.LinesOf(latest).Select(line => line.RfqLineId).OfType<long>()], cancellationToken);

        // A day that has passed is not asked for again.
        var today = await WorkingContextSupport.TodayAsync(db, context.Rfq.CompanyId, time, cancellationToken);
        var replyBy = latest.ReplyBy is { } day && day >= today ? latest.ReplyBy : null;

        var others = await OtherSuppliers.OfAsync(db, context.Rfq.Id, supplierId, now, cancellationToken);
        var facts = await planner.SuppliersAsync([supplierId, .. others.Select(other => other.SupplierId)], cancellationToken);
        var maySend = caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Send);
        var cannot = EnquiryPlanner.WhyItCannotBeAsked(facts.GetValueOrDefault(supplierId));

        return new QuotationRevisionDraft(
            quotation.Id,
            number,
            EnquiryTexts.RevisionSubject(context.Rfq.Number, number),
            EnquiryTexts.RevisionBody(context.Rfq.Number, number, replyBy),
            replyBy,
            latest.Currency,
            latest.DeliveryTerms,
            [.. context.LinesOf(latest).Select(line => QuotationLines.DetailOf(
                line.Asked(),
                line.Answered(),
                line.RfqLineId is { } rfqLine ? certificates.GetValueOrDefault(rfqLine, []) : [],
                [],
                QuotationLines.LastPrice(context, line.Number, before: number)))],
            maySend && cannot is null,
            cannot,
            [.. others
                .Where(other => facts.ContainsKey(other.SupplierId))
                .Select(other => (Other: other, Supplier: facts[other.SupplierId]))
                .OrderBy(pair => pair.Supplier.Code, StringComparer.OrdinalIgnoreCase)
                .Select(pair => new QuotationRevisionOther(
                    pair.Supplier.Id,
                    pair.Supplier.Code,
                    pair.Supplier.Name,
                    pair.Other.Quotation?.Id,
                    pair.Other.Quotation?.Number,
                    (pair.Other.Quotation?.LatestRevision ?? SupplierQuotationRevision.Original) + 1,
                    pair.Other.Refusal?.Message ?? EnquiryPlanner.WhyItCannotBeAsked(pair.Supplier)))]);
    }
}

internal static class RevisionRules
{
    /// <summary>
    /// Why this quotation cannot have a next revision now; null when it can. One that is on its way is waited for, and one that waits to be sent goes first or is taken away: two would ask the supplier two things
    /// at once. One that was answered without having been sent is in nobody's way: the supplier knew of it, however it was told, and it cannot be taken away any more.
    /// </summary>
    /// <param name="isAnswered">Whether the supplier has said anything about the latest version (<see cref="QuotationContext.IsAnswered"/>).</param>
    public static Error? WhyNoNext(SupplierQuotation quotation, SupplierQuotationRevision latest, bool isAnswered, DateTimeOffset now) =>
        quotation.LatestRevision >= SupplierQuotationRevision.MaxRevisions ? QuotationErrorsOf.TooManyRevisions
        : RevisionSending.IsOnItsWay(latest, now) ? QuotationErrorsOf.BeingSent
        : latest.IsWaiting && !isAnswered ? QuotationErrorsOf.NotSentYet(latest.Number)
        : null;

    public static Error? WhyNoNext(QuotationContext context, DateTimeOffset now) => WhyNoNext(context.Quotation, context.Latest, context.IsAnswered(context.Latest), now);
}

/// <summary>A supplier, beside the one whose quotation is looked at, that was asked for the same RFQ.</summary>
/// <param name="Quotation">The quotation it has for the RFQ, if it has one.</param>
/// <param name="Refusal">Why it cannot have a next revision now; null when it can.</param>
internal sealed record OtherSupplier(long SupplierId, SupplierQuotation? Quotation, Error? Refusal);

internal static class OtherSuppliers
{
    /// <summary>The suppliers this RFQ's enquiry went to, and the ones that have a quotation for it, without the one the person is looking at.</summary>
    public static async Task<IReadOnlyList<OtherSupplier>> OfAsync(IAdministrationDb db, long rfqId, long exceptSupplierId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var asked = await db.RfqEnquiries.AsNoTracking()
            .Where(RfqEnquiry.HasLeft)
            .Where(enquiry => enquiry.RfqId == rfqId && enquiry.SupplierId != exceptSupplierId)
            .Select(enquiry => enquiry.SupplierId)
            .ToListAsync(cancellationToken);
        var quotations = await db.SupplierQuotations
            .Where(quotation => quotation.RfqId == rfqId && quotation.SupplierId != null && quotation.SupplierId != exceptSupplierId)
            .ToListAsync(cancellationToken);
        var ids = quotations.ConvertAll(quotation => quotation.Id);
        var revisions = await db.SupplierQuotationRevisions.AsNoTracking().Where(revision => ids.Contains(revision.QuotationId)).ToListAsync(cancellationToken);
        var written = await db.SupplierQuotationMails.AsNoTracking()
            .Where(mail => ids.Contains(mail.QuotationId) && mail.Direction == SupplierMailDirection.Received)
            .Select(mail => mail.RevisionId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return
        [
            .. asked.Concat(quotations.Select(quotation => quotation.SupplierId!.Value)).Distinct().Select(supplierId =>
            {
                var quotation = quotations.Find(candidate => candidate.SupplierId == supplierId);
                var latest = quotation is null ? null : revisions.Find(revision => revision.QuotationId == quotation.Id && revision.Number == quotation.LatestRevision);
                return new OtherSupplier(
                    supplierId,
                    quotation,
                    quotation is not null && latest is not null ? RevisionRules.WhyNoNext(quotation, latest, latest.AnsweredAt is not null || written.Contains(latest.Id), now) : null);
            }),
        ];
    }
}

/// <summary>
/// Makes the next revision of a quotation, and the same one for each of the other suppliers that is ticked (docs/adr/0067). It says what is asked now; nothing is sent here: a revision that is to be sent
/// waits for that, supplier by supplier. The other suppliers get what this revision changes and nothing else of the first supplier's: their own items, numbers and earlier changes stay theirs. The RFQ is not
/// touched: it keeps what was approved.
/// </summary>
internal sealed class AddQuotationRevisionHandler(
    IAdministrationDb db,
    OrgContext org,
    QuotationLoader loader,
    SupplierQuotationMaker maker,
    EnquiryPlanner planner,
    SupplierQuotationDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<AddQuotationRevisionCommand, AddedQuotationRevisions>
{
    private sealed record Made(SupplierQuotation Quotation, long SupplierId, SupplierQuotationRevision Revision, IReadOnlyList<QuotationLineAsked> Asked);

    public async Task<Result<AddedQuotationRevisions>> HandleAsync(AddQuotationRevisionCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        // Sending to suppliers is its own right, whichever window it is done from; keeping a note of what was agreed is a change of the quotation.
        var input = command.Input;
        if (!caller.Allows(input.Send ? PermissionCodes.Operations.Activity.Rfqs.Rfq.Send : PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Edit))
        {
            return input.Send ? QuotationErrorsOf.MayNotSend : QuotationErrorsOf.NotAllowed;
        }

        var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (quotation is null)
        {
            return QuotationErrorsOf.NotFound;
        }

        if (quotation.SupplierId is not { } supplierId)
        {
            return SupplierQuotationErrors.SupplierNotChosen(quotation.Number);
        }

        if (input.After != quotation.LatestRevision)
        {
            return QuotationErrorsOf.NewerVersion;
        }

        var context = await loader.LoadAsync(quotation, track: false, cancellationToken);
        var by = FinancialSupport.ChangeBy(me, time);
        if (RevisionRules.WhyNoNext(context, by.At) is { } refusal)
        {
            return refusal;
        }

        var rfq = context.Rfq;
        if (input.Send && !(input.Subject ?? string.Empty).Contains(rfq.Number, StringComparison.OrdinalIgnoreCase))
        {
            return QuotationErrorsOf.SubjectLacksNumber(rfq.Number);
        }

        var lines = await LinesAsync(context, input.Lines!, cancellationToken);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        // The other suppliers are judged before anything is written: all of it is made, or none.
        var ticked = (input.AlsoSupplierIds ?? []).Distinct().ToList();
        var offered = ticked.Count == 0 ? [] : await OtherSuppliers.OfAsync(db, rfq.Id, supplierId, by.At, cancellationToken);
        var facts = await planner.SuppliersAsync([supplierId, .. ticked], cancellationToken);
        if (input.Send && EnquiryPlanner.WhyItCannotBeAsked(facts.GetValueOrDefault(supplierId)) is not null)
        {
            return facts.GetValueOrDefault(supplierId) is { IsActive: true } ? QuotationErrorsOf.NoRecipient : QuotationErrorsOf.SupplierSwitchedOff;
        }

        foreach (var id in ticked)
        {
            if (offered.FirstOrDefault(other => other.SupplierId == id) is not { } other || !facts.TryGetValue(id, out var supplier))
            {
                return QuotationErrorsOf.SupplierNotAsked(id);
            }

            if ((other.Refusal?.Message ?? (input.Send ? EnquiryPlanner.WhyItCannotBeAsked(supplier) : null)) is { } why)
            {
                return QuotationErrorsOf.OtherSupplier(supplier.Code, why);
            }
        }

        org.WorkInBranchOf(rfq);
        var asked = new QuotationAsked(input.Subject, input.Body, input.ReplyBy, input.Currency, input.DeliveryTerms);
        var made = new List<Made>();
        var own = Make(context, asked, lines.Value, input.Send, by);
        if (own.IsFailure)
        {
            return own.Error;
        }

        made.Add(own.Value);
        foreach (var other in offered.Where(candidate => ticked.Contains(candidate.SupplierId)))
        {
            var theirs = other.Quotation is { } held
                ? await loader.LoadAsync(held, track: false, cancellationToken)
                : await StartAsync(rfq, other.SupplierId, by, cancellationToken);
            var carried = QuotationChanges.CarryOver(context.AskedOf(context.Latest), own.Value.Asked, theirs.AskedOf(theirs.Latest), theirs.NextLineNumber);
            if (carried.Count == 0)
            {
                return QuotationErrorsOf.NothingLeftFor(facts[other.SupplierId].Code);
            }

            var next = Make(theirs, For(theirs, context, asked), carried, input.Send, by);
            if (next.IsFailure)
            {
                return next.Error;
            }

            made.Add(next.Value);
        }

        // Where it names the customer is said before anything is kept: the person can still change the words, and nothing has to be taken away again.
        var screen = input.Send
            ? await RevisionScreen.ForAsync(db, planner, rfq, [.. made.SelectMany(one => one.Asked).Select(line => line.RfqLineId).OfType<long>().Distinct()], cancellationToken)
            : null;
        var warnings = made.ToDictionary(one => one.SupplierId, one => screen?.WarningsOf(one.Revision.Asked(), one.Asked) ?? []);
        if (!input.AcknowledgeWarnings && warnings.Values.Any(found => found.Count > 0))
        {
            return QuotationErrorsOf.RevisionNamesCustomer([.. made.Where(one => warnings[one.SupplierId].Count > 0).Select(one => (facts[one.SupplierId].Code, warnings[one.SupplierId]))]);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            // Somebody else made the same revision, or the first quotation of one of the suppliers, at the same moment.
            return QuotationErrorsOf.NewerVersion;
        }

        return new AddedQuotationRevisions(
            [.. made.Select(one => new AddedQuotationRevision(
                one.Quotation.Id,
                one.Quotation.Number,
                one.SupplierId,
                facts[one.SupplierId].Code,
                facts[one.SupplierId].Name,
                one.Revision.Number,
                input.Send,
                warnings[one.SupplierId].Count))],
            await details.OfAsync(quotation, cancellationToken));
    }

    /// <summary>What another supplier is told: the same words with its own revision's number in them, the same day to reply by, and of the terms only what this revision changes.</summary>
    private static QuotationAsked For(QuotationContext theirs, QuotationContext first, QuotationAsked asked)
    {
        var written = first.Quotation.LatestRevision;
        var number = theirs.Quotation.LatestRevision + 1;
        var before = first.Latest.Asked();
        var had = theirs.Latest.Asked();
        var now = asked with { Currency = Currencies.Clean(asked.Currency) };
        return new QuotationAsked(
            asked.Subject is { } subject ? EnquiryTexts.ForRevision(subject, written, number) : null,
            asked.Body is { } body ? EnquiryTexts.ForRevision(body, written, number) : null,
            asked.ReplyBy,
            string.Equals(before.Currency, now.Currency, StringComparison.Ordinal) ? had.Currency : now.Currency,
            string.Equals(before.DeliveryTerms ?? string.Empty, asked.DeliveryTerms?.Trim() ?? string.Empty, StringComparison.Ordinal) ? had.DeliveryTerms : asked.DeliveryTerms);
    }

    private Result<Made> Make(QuotationContext context, QuotationAsked asked, IReadOnlyList<QuotationLineAsked> wanted, bool toBeSent, StatusChange by)
    {
        var quotation = context.Quotation;
        var latest = context.Latest;
        var number = quotation.LatestRevision + 1;
        var revision = SupplierQuotationRevision.NextOf(quotation, number, asked, by.ByName, toBeSent);
        db.SupplierQuotationRevisions.Add(revision);

        // Compared as they are kept, so that a space more or less is not a change.
        IReadOnlyList<QuotationLineAsked> now = [.. maker.AddLines(revision, wanted).Select(line => line.Asked())];
        var before = context.AskedOf(latest);
        var changes = QuotationChanges.Summary(QuotationChanges.Between(before, now), QuotationChanges.LeftOut(before, now), QuotationChanges.Terms(latest.Asked(), revision.Asked()));
        var added = quotation.AddRevision(number, context.Supplier?.Code ?? string.Empty, changes);
        return added.IsFailure ? added.Error : new Made(quotation, quotation.SupplierId!.Value, revision, now);
    }

    /// <summary>The first quotation of a supplier that was asked and has not answered: it is made to hold the revision.</summary>
    private async Task<QuotationContext> StartAsync(Rfq rfq, long supplierId, StatusChange by, CancellationToken cancellationToken)
    {
        var original = await maker.OriginalAsync(rfq, supplierId, cancellationToken);
        var made = await maker.MakeAsync(number => SupplierQuotation.ToAskAgain(number, rfq, supplierId, by), original, by.ByName, cancellationToken);
        var supplier = (await RfqReads.SuppliersAsync(db, [supplierId], cancellationToken)).GetValueOrDefault(supplierId);
        return new QuotationContext(made.Quotation, rfq, supplier, [made.Original], [.. made.Lines], [], [], original.Enquiry);
    }

    /// <summary>What is asked for now, item by item. An item that goes on keeps its number, the RFQ line it is and the company's item it is; one that is added gets the next number of this supplier's sheet.</summary>
    private async Task<Result<IReadOnlyList<QuotationLineAsked>>> LinesAsync(QuotationContext context, IReadOnlyList<QuotationRevisionLineInput> wanted, CancellationToken cancellationToken)
    {
        var before = context.AskedOf(context.Latest).ToDictionary(line => line.Number);
        if (wanted.Any(line => line.Number is { } number && !before.ContainsKey(number)))
        {
            return QuotationErrorsOf.LineNotFound;
        }

        // A unit an item already has may stay, even if it has been switched off since; one that is new on it must be offered. The same goes for the item of an added line.
        var unitIds = wanted.Where(line => line.Number is not { } number || before[number].UnitId != line.UnitId).Select(line => line.UnitId).OfType<long>().Distinct().ToList();
        var units = unitIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.UnitsOfMeasure.AsNoTracking().Where(unit => unitIds.Contains(unit.Id) && unit.IsActive).ToDictionaryAsync(unit => unit.Id, unit => unit.Code, cancellationToken);
        if (units.Count != unitIds.Count)
        {
            return QuotationErrorsOf.UnitUnavailable;
        }

        var itemIds = wanted.Where(line => line.Number is null).Select(line => line.ItemId).OfType<long>().Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.Items.AsNoTracking().Where(item => itemIds.Contains(item.Id) && item.IsActive).ToDictionaryAsync(item => item.Id, item => item.Code, cancellationToken);
        if (items.Count != itemIds.Count)
        {
            return QuotationErrorsOf.ItemUnavailable;
        }

        var next = context.NextLineNumber;
        var lines = new List<QuotationLineAsked>();
        foreach (var line in wanted)
        {
            var had = line.Number is { } number ? before[number] : null;
            lines.Add(new QuotationLineAsked(
                had?.Number ?? next++,
                had?.RfqLineId,
                had is null ? line.ItemId : had.ItemId,
                had is null ? (line.ItemId is { } itemId ? items[itemId] : null) : had.ItemCode,
                line.Description ?? string.Empty,
                line.Specification,
                line.ManufacturerName,
                line.PartNumber,
                line.Quantity!.Value,
                line.UnitId,
                had is not null && had.UnitId == line.UnitId ? had.UnitCode : line.UnitId is { } unitId ? units[unitId] : null,
                line.RequiredDate));
        }

        return Result.Success<IReadOnlyList<QuotationLineAsked>>([.. lines.OrderBy(line => line.Number)]);
    }
}

/// <summary>
/// Takes the latest revision away again, while it has not been sent and nothing hangs on it. A quotation that was made only to hold it, for a supplier that has never said anything, goes with it.
/// </summary>
internal sealed class RemoveQuotationRevisionHandler(
    IAdministrationDb db,
    QuotationLoader loader,
    SupplierQuotationDetails details,
    IPrivateFileStore store,
    ICallerSecurity caller) : IHandler<RemoveQuotationRevisionCommand, RemovedQuotationRevision>
{
    public async Task<Result<RemovedQuotationRevision>> HandleAsync(RemoveQuotationRevisionCommand command, CancellationToken cancellationToken)
    {
        // Whoever may make a revision, to be sent or only recorded, may take back one that went nowhere.
        if (!caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Send) && !caller.Allows(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Edit))
        {
            return QuotationErrorsOf.NotAllowed;
        }

        var discarded = new List<string>();
        var removed = await Attempts.OfAsync<RemovedQuotationRevision>(db, async () =>
        {
            discarded.Clear();
            var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (quotation is null)
            {
                return QuotationErrorsOf.NotFound;
            }

            var context = await loader.LoadAsync(quotation, track: true, cancellationToken);
            if (context.Version(command.Number) is not { } revision)
            {
                return QuotationErrorsOf.VersionNotFound;
            }

            if (!context.CanRemove(revision) || context.Version(revision.Number - 1) is not { } before)
            {
                return SupplierQuotationErrors.RevisionStays;
            }

            var taken = quotation.RemoveLatestRevision(revision.Number, context.IsAnswered(before));
            if (taken.IsFailure)
            {
                return taken.Error;
            }

            var sheets = context.Files.FindAll(file => file.RevisionId == revision.Id);
            discarded.AddRange(sheets.Select(file => file.StorageName));
            db.SupplierQuotationFiles.RemoveRange(sheets);
            db.SupplierQuotationLines.RemoveRange(context.Lines.Where(line => line.RevisionId == revision.Id));
            db.SupplierQuotationRevisions.Remove(revision);

            var madeForIt = quotation.LatestRevision == SupplierQuotationRevision.Original
                && quotation is { Source: SupplierQuotationSource.Person, ReceivedAt: null }
                && !context.IsAnswered(before)
                && !context.Files.Exists(file => file.RevisionId == before.Id);
            if (madeForIt)
            {
                db.RemoveKeepingRows(quotation);
            }

            await db.SaveChangesAsync(cancellationToken);
            return new RemovedQuotationRevision(madeForIt, madeForIt ? null : await details.OfAsync(quotation, cancellationToken));
        });

        if (removed.IsSuccess)
        {
            foreach (var name in discarded)
            {
                await store.DeleteAsync(name, CancellationToken.None);
            }
        }

        return removed;
    }
}

/// <summary>
/// The sheet of one version, as a download. Once it has been sent it is the very file that was sent; before, or when the supplier was asked in some other way, it is made from what the version says.
/// </summary>
internal sealed class GetQuotationSheetHandler(IAdministrationDb db, QuotationLoader loader, QuotationSheets sheets, IEnquirySheetWriter writer, IPrivateFileStore store)
    : IHandler<GetQuotationSheetQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetQuotationSheetQuery query, CancellationToken cancellationToken)
    {
        var format = query.Format?.Trim().ToLowerInvariant();
        if (format is not ("xlsx" or "pdf"))
        {
            return QuotationErrorsOf.UnknownFormat;
        }

        var quotation = await db.SupplierQuotationsIncludingDeleted().AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (quotation is null)
        {
            return QuotationErrorsOf.NotFound;
        }

        if (quotation.SupplierId is null)
        {
            return SupplierQuotationErrors.SupplierNotChosen(quotation.Number);
        }

        var context = await loader.LoadAsync(quotation, track: false, cancellationToken);
        if (context.Version(query.Number) is not { } revision)
        {
            return QuotationErrorsOf.VersionNotFound;
        }

        var type = format == "xlsx" ? EnquiryContentTypes.Xlsx : EnquiryContentTypes.Pdf;
        if (await SentAsync(context, revision, type, cancellationToken) is { } sent)
        {
            return sent;
        }

        var sheet = await sheets.SheetAsync(context, revision, cancellationToken);
        var bytes = format == "xlsx" ? writer.Xlsx(sheet) : writer.Pdf(sheet);
        return new RecordFileContent(QuotationSheets.FileName(context.Rfq.Number, context.Supplier?.Code ?? string.Empty, revision.Number, format), type, new MemoryStream(bytes, writable: false));
    }

    private async Task<RecordFileContent?> SentAsync(QuotationContext context, SupplierQuotationRevision revision, string type, CancellationToken cancellationToken)
    {
        (string Name, string Storage)? kept = null;
        if (revision.Number == SupplierQuotationRevision.Original)
        {
            if (context.Enquiry is { IsLocked: true } enquiry)
            {
                var file = await db.RfqEnquiryFiles.AsNoTracking().Where(candidate => candidate.EnquiryId == enquiry.Id && candidate.ContentType == type).OrderByDescending(candidate => candidate.Id).FirstOrDefaultAsync(cancellationToken);
                kept = file is null ? null : (file.FileName, file.StorageName);
            }
        }
        else if (revision.WasSent)
        {
            var file = context.Files.FindLast(candidate => candidate.RevisionId == revision.Id && candidate.Kind == SupplierQuotationFileKind.Sheet && candidate.ContentType == type);
            kept = file is null ? null : (file.FileName, file.StorageName);
        }

        if (kept is not { } found)
        {
            return null;
        }

        var opened = await store.OpenReadAsync(found.Storage, cancellationToken);
        return opened.IsFailure ? null : new RecordFileContent(found.Name, type, opened.Value);
    }
}
