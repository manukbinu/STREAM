using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Reads a customer's files into a draft RFQ. The files were uploaded first (<c>rfq-files</c>); each is opened, turned into the neutral form, and handed to the reader that knows its
/// layout (never to one chosen by whose file it is). A PDF and an Excel sheet of one RFQ are merged. What was read is matched to the company's own units and items, and an RFQ is made
/// in the person's branch with the files attached, the lines filled in, and a list of everything the person should look at. A file no reader knows still makes an RFQ, with the file
/// and no lines, so that nothing a person uploaded is lost. All of it is one transaction.
/// </summary>
internal sealed class ImportRfqHandler(
    IAdministrationDb db,
    BranchReach reach,
    RfqRows rows,
    RfqCreator creator,
    RfqLineMatcher matcher,
    ISourceDocumentLoader loader,
    IPrivateFileStore store,
    IAiRfqReader ai) : IHandler<ImportRfqCommand, RfqImportDetail>
{
    public async Task<Result<RfqImportDetail>> HandleAsync(ImportRfqCommand command, CancellationToken cancellationToken)
    {
        if (reach.SelectedBranch is null)
        {
            return OperationsErrors.BranchRequired;
        }

        var customerId = command.CustomerId!.Value;
        var fileIds = command.FileIds!.Distinct().ToList();

        // The same refusals as a save: a customer the person is offered, and files that are theirs and nobody's yet.
        if (await rows.RefusalAsync(new RfqInput { CustomerId = customerId, FileIds = fileIds }, null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var found = await db.RfqFiles.AsNoTracking().Where(file => fileIds.Contains(file.Id)).ToListAsync(cancellationToken);
        var files = fileIds.Select(id => found.First(file => file.Id == id)).ToList();

        var warnings = new List<ReadWarning>();
        RfqReading? form = null;
        RfqReading? sheet = null;

        foreach (var file in files)
        {
            var bytes = await ReadAsync(file, cancellationToken);
            if (bytes.IsFailure)
            {
                return bytes.Error;
            }

            var loaded = await loader.LoadAsync(file.FileName, file.ContentType, bytes.Value, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.Error;
            }

            var reader = RfqLayoutReaders.For(loaded.Value);
            if (reader is null)
            {
                warnings.Add(new ReadWarning(
                    "rfq_import.layout_unknown",
                    $"The layout of '{file.FileName}' is not one that can be read yet. The file is kept with the RFQ; enter its lines by hand."));
                continue;
            }

            var reading = reader.Read(loaded.Value);
            if (reader.Kind == SourceKind.Pdf && form is null)
            {
                form = reading;
            }
            else if (reader.Kind == SourceKind.Workbook && sheet is null)
            {
                sheet = reading;
            }
            else
            {
                warnings.Add(new ReadWarning("rfq_import.file_not_read", $"'{file.FileName}' was not read: one PDF and one Excel sheet are read for an RFQ. It is kept with the RFQ."));
            }
        }

        var combined = form is not null && sheet is not null ? RfqReadingMerger.Merge(form, sheet) : form ?? sheet;
        RfqInput input;
        RfqImportStatus status;

        if (combined is null && ai.IsConfigured)
        {
            // No built-in reader knows these files, and an AI reader is set up: the reading is asked for and the person's window waits for it (docs/adr/0051). The RFQ is made when it is done.
            var waiting = RfqImport.Start(customerId, fileIds);
            db.RfqImports.Add(waiting);
            await db.SaveChangesAsync(cancellationToken);
            return RfqImportErrors.Detail(waiting);
        }

        if (combined is null)
        {
            // Nothing could be read: the RFQ is still made, with what the first file's name says, and the files, to be entered by hand.
            var (number, title) = RfqFileNames.Parse(files[0].FileName);
            if (number is not null || title is not null)
            {
                warnings.Add(new ReadWarning(
                    "rfq_read.number_from_name",
                    "The RFQ's number and title were taken from the name of the file. Check them.",
                    Severity: ReadSeverity.Check));
            }

            input = new RfqInput
            {
                CustomerId = customerId,
                CustomerRfqNumber = RfqReadingInput.Fit(number, Rfq.MaxCustomerRfqNumber),
                Title = RfqReadingInput.Fit(title, Rfq.MaxTitle),
                FileIds = fileIds,
            };
            status = RfqImportStatus.Unreadable;
        }
        else
        {
            var (matches, matchWarnings) = await matcher.MatchAsync(customerId, combined.Lines, cancellationToken);
            warnings.InsertRange(0, combined.Warnings);
            warnings.AddRange(matchWarnings);
            input = RfqReadingInput.Build(customerId, combined, matches, fileIds, warnings);
            status = RfqImportStatus.Ready;
        }

        var made = await creator.CreateAsync(input, cancellationToken);
        if (made.IsFailure)
        {
            return made.Error;
        }

        var import = RfqImport.Start(customerId, fileIds);
        import.Finish(made.Value.Id, status, combined?.Reader, warnings);
        db.RfqImports.Add(import);
        await db.SaveChangesAsync(cancellationToken);

        return RfqImportErrors.Detail(import);
    }

    private async Task<Result<byte[]>> ReadAsync(RfqFile file, CancellationToken cancellationToken)
    {
        var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
        if (opened.IsFailure)
        {
            return SourceDocumentErrors.Unreadable(file.FileName);
        }

        await using var stream = opened.Value;
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}

/// <summary>The form of an RFQ from what a reader read: the same for every reader, whichever it was.</summary>
internal static class RfqReadingInput
{
    /// <summary>
    /// The form of an RFQ from what was read. Everything is cut to what the columns hold, and each cut is said: this goes straight into the entities, past the checks a typed form meets, so it
    /// must not ask for what they would refuse.
    /// </summary>
    public static RfqInput Build(long customerId, RfqReading reading, IReadOnlyList<LineMatch> matches, List<long> fileIds, List<ReadWarning> warnings)
    {
        const int MostLines = 500;
        var header = reading.Header;

        if (reading.Lines.Count > MostLines)
        {
            warnings.Add(new ReadWarning("rfq_import.too_many_lines", $"The files have {reading.Lines.Count} lines; the first {MostLines} were read. Enter the rest by hand."));
        }

        var lines = new List<RfqLineInput>();
        foreach (var (line, index) in reading.Lines.Take(MostLines).Select((line, index) => (line, index)))
        {
            var position = index + 1;
            var quantity = decimal.Round(line.Quantity, 3);
            if (quantity <= 0 || quantity > RfqLine.MaxQuantity)
            {
                quantity = 1;
                warnings.Add(new ReadWarning(
                    "rfq_import.quantity_unreadable",
                    $"Line {position}: the quantity could not be read, so it is set to 1. Enter the right one.",
                    position,
                    ReadSeverity.Check));
            }

            lines.Add(new RfqLineInput
            {
                CustomerLineReference = Fit(line.LineReference, RfqLine.MaxCustomerLineReference, warnings, position, "customer's line number"),
                ItemId = matches[index].ItemId,
                CustomerMaterialNumber = Fit(line.MaterialNumber, RfqLine.MaxMaterialNumber, warnings, position, "customer's material number"),
                Description = Fit(line.Description, RfqLine.MaxDescription, warnings, position, "description"),
                Quantity = quantity,
                UnitId = matches[index].UnitId,
                RequiredDate = line.RequiredDate,
                Specification = Fit(line.Specification, RfqLine.MaxSpecification, warnings, position, "specification"),
                ManufacturerName = Fit(line.ManufacturerName, RfqLine.MaxManufacturerName, warnings, position, "manufacturer"),
                PartNumber = Fit(line.PartNumber, RfqLine.MaxPartNumber, warnings, position, "part number"),
                Details = [.. (line.Extras ?? [])
                    .Select(extra => new RfqLineExtra(Fit(extra.Label, RfqLine.MaxDetailLabel) ?? string.Empty, Fit(extra.Value, RfqLine.MaxDetailValue) ?? string.Empty))
                    .Take(RfqLine.MaxDetails)],
            });
        }

        var email = OrgText.Clean(header.BuyerEmail);
        if (email is not null && (email.Length > Rfq.MaxBuyerEmail || !OrgText.IsEmail(email)))
        {
            warnings.Add(new ReadWarning("rfq_import.buyer_email", $"The buyer's e-mail address '{email}' does not look right, so it was left out.", Severity: ReadSeverity.Check));
            email = null;
        }

        return new RfqInput
        {
            CustomerId = customerId,
            CustomerRfqNumber = Fit(header.CustomerRfqNumber, Rfq.MaxCustomerRfqNumber),
            RfqDate = header.RfqDate,
            Title = Fit(header.Title, Rfq.MaxTitle),
            BuyerName = Fit(header.BuyerName, Rfq.MaxBuyerName),
            BuyerEmail = email,
            Currency = header.Currency,
            Incoterm = Fit(header.Incoterm, Rfq.MaxIncoterm),
            IncotermPlace = Fit(header.IncotermPlace, Rfq.MaxIncotermPlace),
            ShipTo = Fit(header.ShipTo, Rfq.MaxShipTo),
            Lines = lines,
            FileIds = fileIds,
        };
    }

    internal static string? Fit(string? text, int max)
    {
        var tidy = OrgText.Clean(text);
        return tidy is null || tidy.Length <= max ? tidy : tidy[..max];
    }

    /// <summary>The text as far as the column holds it; what is left out is said, once for the line.</summary>
    private static string? Fit(string? text, int max, List<ReadWarning> warnings, int position, string what)
    {
        var tidy = OrgText.Clean(text);
        if (tidy is null || tidy.Length <= max)
        {
            return tidy;
        }

        warnings.Add(new ReadWarning("rfq_import.cut", $"Line {position}: the {what} is longer than {max} characters, so it was cut. Check it.", position, ReadSeverity.Check));
        return tidy[..max];
    }
}

/// <summary>
/// The state of a reading. When the AI reader has finished (<see cref="RfqImportStatus.Read"/>), the person who asked is the one who makes the RFQ from what it said, by asking: it is made here, in
/// their own request, with their own rights and branch, exactly as a reading made at once is, so no background work ever acts for a person. Anybody else just sees that it is still being read.
/// </summary>
internal sealed class GetRfqImportHandler(IAdministrationDb db, ICallerSecurity caller, BranchReach reach, RfqLineMatcher matcher, RfqCreator creator) : IHandler<GetRfqImportQuery, RfqImportDetail>
{
    public Task<Result<RfqImportDetail>> HandleAsync(GetRfqImportQuery query, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqImportDetail>(db, async () =>
        {
            var import = await db.RfqImports.FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
            if (import is null)
            {
                return RfqImportErrors.NotFound;
            }

            if (import.Status != RfqImportStatus.Read || import.RfqId is not null
                || caller.Snapshot is not { } me || import.CreatedBy != me.UserId
                || !caller.Allows(CompanyERP.Contracts.Authorization.PermissionCodes.Operations.Activity.Rfqs.Rfq.Create)
                || reach.SelectedBranch is null)
            {
                return RfqImportErrors.Detail(import);
            }

            var reading = import.StoredReading();
            if (reading is null)
            {
                import.Fail("rfq_import.reading_lost", "What the AI reader said could not be found. Import the files again, or enter the RFQ by hand.");
                await db.SaveChangesAsync(cancellationToken);
                return RfqImportErrors.Detail(import);
            }

            var fileIds = import.FileIds().ToList();
            var warnings = new List<ReadWarning>();
            var (matches, matchWarnings) = await matcher.MatchAsync(import.CustomerId, reading.Lines, cancellationToken);
            warnings.AddRange(reading.Warnings);
            warnings.AddRange(matchWarnings);
            var input = RfqReadingInput.Build(import.CustomerId, reading, matches, fileIds, warnings);

            var made = await creator.CreateAsync(input, cancellationToken);
            if (made.IsFailure)
            {
                import.Fail(made.Error.Code, made.Error.Message);
                await db.SaveChangesAsync(cancellationToken);
                return RfqImportErrors.Detail(import);
            }

            import.Finish(made.Value.Id, RfqImportStatus.Ready, reading.Reader, warnings);
            await db.SaveChangesAsync(cancellationToken);
            return RfqImportErrors.Detail(import);
        });
}

/// <summary>What the import window needs to know before it starts: whether the files of a layout nobody knows would be sent to an AI service, so that it can say so.</summary>
public sealed record RfqImportOptions(bool AiReading);

public sealed record GetRfqImportOptionsQuery : IRequest<RfqImportOptions>;

internal sealed class GetRfqImportOptionsHandler(IAiRfqReader ai) : IHandler<GetRfqImportOptionsQuery, RfqImportOptions>
{
    public Task<Result<RfqImportOptions>> HandleAsync(GetRfqImportOptionsQuery query, CancellationToken cancellationToken) => Task.FromResult<Result<RfqImportOptions>>(new RfqImportOptions(ai.IsConfigured));
}

/// <summary>A person says they have looked at what the reading asked them to look at.</summary>
internal sealed class MarkRfqImportCheckedHandler(IAdministrationDb db, ICallerSecurity caller, TimeProvider time) : IHandler<MarkRfqImportCheckedCommand, RfqImportDetail>
{
    public Task<Result<RfqImportDetail>> HandleAsync(MarkRfqImportCheckedCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqImportDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } snapshot)
            {
                return CommonErrors.NotSignedIn;
            }

            var import = await db.RfqImports.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (import is null)
            {
                return RfqImportErrors.NotFound;
            }

            if (import.CheckedAt is null)
            {
                import.MarkChecked(time.GetUtcNow(), FinancialSupport.ChangeBy(snapshot, time).ByName);
                await db.SaveChangesAsync(cancellationToken);
            }

            return RfqImportErrors.Detail(import);
        });
}
