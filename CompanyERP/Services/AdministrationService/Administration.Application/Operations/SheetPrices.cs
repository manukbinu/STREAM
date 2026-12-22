using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>Finds our own sheet in a file a supplier sent, and puts what it answers into a version (docs/adr/0067). Prices are read from nothing else.</summary>
internal sealed class SheetPrices(ISourceDocumentLoader loader, IPrivateFileStore store)
{
    private static readonly HashSet<string> Workbooks = new(StringComparer.Ordinal)
    {
        "application/vnd.ms-excel",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    };

    /// <summary>Our sheet, or null when the file is anything else, or cannot be opened (damaged, protected, too large): it is then a file like any other.</summary>
    /// <param name="contentType">What the bytes were found to be.</param>
    public async Task<AnsweredSheet?> ReadAsync(string fileName, string contentType, byte[] content, CancellationToken cancellationToken)
    {
        if (!Workbooks.Contains(contentType))
        {
            return null;
        }

        var loaded = await loader.LoadAsync(fileName, contentType, content, cancellationToken);
        return loaded.IsSuccess && EnquiryAnswerReader.Read(loaded.Value) is { } sheet ? ReplyMatcher.Numbered(sheet) : null;
    }

    public async Task<AnsweredSheet?> ReadAsync(SupplierQuotationFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
        if (opened.IsFailure)
        {
            return null;
        }

        await using var stream = opened.Value;
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return await ReadAsync(file.FileName, file.ContentType, buffer.ToArray(), cancellationToken);
    }

    /// <summary>
    /// Puts what the sheet answers into a version, item by item. An item it says nothing about keeps what it had, and that is pointed out. When not one price of it can be taken, nothing is.
    /// </summary>
    /// <param name="context">Read to be changed, with the version among its own.</param>
    /// <param name="byName">The person who asked for it; null when it is done by itself as the mail comes.</param>
    /// <returns>What was found, and everything that has to be pointed out about it.</returns>
    public static SheetAnswers Fill(QuotationContext context, SupplierQuotationRevision version, long fileId, AnsweredSheet sheet, DateTimeOffset at, string? byName)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(version);
        var lines = context.LinesOf(version);
        var found = EnquiryAnswerReader.Fit(sheet, [.. lines.Select(line => line.Asked())], version.Currency);
        if (found.PricedCount == 0)
        {
            return found;
        }

        var kept = new List<int>();
        foreach (var line in lines)
        {
            if (found.ByNumber.TryGetValue(line.Number, out var answer))
            {
                line.Answer(answer);
            }
            else if (line.Answered().SaysSomething)
            {
                kept.Add(line.Number);
            }
        }

        var notes = found.Notes;
        if (kept.Count > 0)
        {
            notes =
            [
                .. notes,
                new QuotationNote(
                    QuotationNoteCodes.KeptFromBefore,
                    $"The sheet says nothing about {(kept.Count == 1 ? "item" : "items")} {EnquiryAnswerReader.Listed([.. kept.Select(number => number.ToString(System.Globalization.CultureInfo.InvariantCulture))])}, which {(kept.Count == 1 ? "keeps what it" : "keep what they")} had."),
            ];
        }

        version.AnswerFromSheet(fileId, notes, at, byName);
        return found with { Notes = notes };
    }
}

/// <summary>
/// A person has the prices of a sheet that came by mail put in, because that was not done by itself: into the version the sheet answers, over what is there; or as a new revision, when the supplier sent new
/// prices unasked and the ones it gave before are to stay as they were.
/// </summary>
internal sealed class UseQuotationPricesHandler(
    IAdministrationDb db,
    QuotationLoader loader,
    SupplierQuotationMaker maker,
    SheetPrices prices,
    SupplierQuotationDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<UseQuotationPricesCommand, SupplierQuotationDetail>
{
    public async Task<Result<SupplierQuotationDetail>> HandleAsync(UseQuotationPricesCommand command, CancellationToken cancellationToken)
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

        if (quotation.SupplierId is null)
        {
            return SupplierQuotationErrors.SupplierNotChosen(quotation.Number);
        }

        var context = await loader.LoadAsync(quotation, track: true, cancellationToken);
        if (context.Files.Find(candidate => candidate.Id == command.FileId) is not { } file)
        {
            return RecordFileRules.SupplierQuotations.NotFound;
        }

        if (context.FilledBy(file) is not { } version || context.IsUsed(file))
        {
            return QuotationErrorsOf.NoPrices;
        }

        // What the window offers is what is taken: a later revision, or prices somebody else put in meanwhile, can have changed it.
        var asNewRevision = command.Input.AsNewRevision;
        if (asNewRevision ? !context.CanRecordAsRevision(file) : !context.CanUsePrices(file))
        {
            return asNewRevision ? RevisionRules.WhyNoNext(context, time.GetUtcNow()) ?? QuotationErrorsOf.NewerVersion : SupplierQuotationErrors.VersionStays(version.Number);
        }

        // The person said yes to what they were shown, so what is written over is that and nothing newer.
        var seen = command.Input.RowVersion!.Value;
        if (db.VersionOf(version) != seen)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(version, seen);

        if (await prices.ReadAsync(file, cancellationToken) is not { } sheet)
        {
            return QuotationErrorsOf.NoPrices;
        }

        if (!ReplyMatcher.IsOf(sheet, context.Rfq.Number, context.Supplier?.Code ?? string.Empty))
        {
            return QuotationErrorsOf.SheetOfAnother;
        }

        var by = FinancialSupport.ChangeBy(me, time);
        if (asNewRevision)
        {
            if (RevisionRules.WhyNoNext(context, by.At) is { } refusal)
            {
                return refusal;
            }

            version = Record(context, by.ByName);
            Move(context, file, version);
        }

        var found = SheetPrices.Fill(context, version, file.Id, sheet, by.At, by.ByName);
        if (found.PricedCount == 0)
        {
            return QuotationErrorsOf.NoPricesFit;
        }

        var name = SupplierQuotationRevision.NameOf(version.Number);
        quotation.RecordAnswers(
            $"Took the prices of the supplier's sheet into the {(version.Number == SupplierQuotationRevision.Original ? "original" : name)} of supplier quotation '{quotation.Number}'",
            oldValues: null,
            newValues: new { version = name, items = found.PricedCount },
            version.Number == quotation.LatestRevision,
            by.At);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return QuotationErrorsOf.NewerVersion;
        }

        return await details.OfAsync(quotation, cancellationToken);
    }

    /// <summary>The next version, asking for what the latest asks: nothing was asked anew, the supplier has other prices for it.</summary>
    private SupplierQuotationRevision Record(QuotationContext context, string byName)
    {
        var number = context.Quotation.LatestRevision + 1;
        var asked = context.Latest.Asked() with { Subject = null, Body = "New prices the supplier sent by mail." };
        var revision = SupplierQuotationRevision.NextOf(context.Quotation, number, asked, byName, toBeSent: false);
        db.SupplierQuotationRevisions.Add(revision);
        var lines = maker.AddLines(revision, context.AskedOf(context.Latest));
        var added = context.Quotation.AddRevision(number, context.Supplier?.Code ?? string.Empty, []);
        if (added.IsFailure)
        {
            throw new InvalidOperationException(added.Error.Message);
        }

        context.Revisions.Add(revision);
        context.Lines.AddRange(lines);
        return revision;
    }

    /// <summary>The mail that brought the prices is the answer to the new version, with everything that came with it.</summary>
    private static void Move(QuotationContext context, SupplierQuotationFile file, SupplierQuotationRevision version)
    {
        if (context.Mails.Find(mail => mail.Id == file.MailId) is not { } mail)
        {
            file.AttachTo(version);
            return;
        }

        mail.MoveTo(version);
        foreach (var with in context.Files.Where(candidate => candidate.MailId == mail.Id))
        {
            with.AttachTo(version);
        }
    }
}
