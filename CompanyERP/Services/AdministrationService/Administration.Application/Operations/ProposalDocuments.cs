using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Exports;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Puts the document of a proposal together, for whoever looks at it before it goes and for the sending itself, so that the customer gets what was looked at. It takes the items as the customer reads them
/// (<see cref="ProposalResult"/>), which know nothing of a supplier or a cost.
/// </summary>
internal sealed class ProposalDocuments(IAdministrationDb db, EnquiryLetterhead letterhead, IProposalDocumentWriter writer)
{
    public const string Pdf = "pdf";
    public const string Xlsx = "xlsx";

    /// <summary>The format somebody asks for, or null when there is no such one.</summary>
    public static string? FormatOf(string? format) => format?.Trim().ToLowerInvariant() is { } word && word is Pdf or Xlsx ? word : null;

    public static string ContentTypeOf(string format) => format == Pdf ? EnquiryContentTypes.Pdf : EnquiryContentTypes.Xlsx;

    /// <summary>What the file is called: <c>PRP-26-00001.pdf</c>, <c>PRP-26-00001-R1.xlsx</c>.</summary>
    public static string NameOf(string number, int revision, string format) => $"{ExportText.VersionName(number, revision)}.{format}";

    /// <param name="result">What the version comes to, with every price.</param>
    public async Task<ProposalDocument> OfAsync(Proposal proposal, ProposalRevision revision, ProposalState state, ProposalResult result, bool isDraft, CancellationToken cancellationToken)
    {
        if (result.Total is not { } total || result.TotalWithVat is not { } totalWithVat || result.Currency is not { } currency)
        {
            throw new InvalidOperationException("A proposal without prices has no document.");
        }

        var rfq = await db.RfqsIncludingDeleted().AsNoTracking().Where(candidate => candidate.Id == proposal.RfqId).Select(candidate => new { candidate.CustomerId, candidate.CustomerRfqNumber }).FirstAsync(cancellationToken);
        var customer = await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking().FirstAsync(candidate => candidate.Id == rfq.CustomerId, cancellationToken);
        var head = await letterhead.ReadAsync(proposal.CompanyId, cancellationToken);
        var decimals = Currencies.DecimalsOf(currency);
        return new ProposalDocument(
            head.CompanyName,
            head.Lines,
            proposal.Number,
            revision.Number,
            isDraft,
            customer.Name,
            await WhereAsync(customer, cancellationToken),
            state.Content.ContactName,
            string.IsNullOrWhiteSpace(rfq.CustomerRfqNumber) ? null : rfq.CustomerRfqNumber.Trim(),
            result.Day,
            result.ValidUntil,
            currency,
            decimals,
            [.. result.Items.Select(item => new ProposalDocumentItem(
                item.Number,
                item.CustomerLineReference,
                item.MaterialNumber,
                item.Description,
                item.Specification,
                item.Manufacturer,
                item.PartNumber,
                item.Quantity,
                item.UnitCode,
                item.DeliveryDays,
                item.UnitPrice,
                Costing.DecimalsOf(item.UnitPrice ?? 0, decimals),
                item.Amount))],
            total,
            result.VatPercent,
            result.VatAmount,
            totalWithVat,
            state.Content.PaymentTerms,
            state.Content.DeliveryTerms,
            state.Terms);
    }

    public byte[] Make(ProposalDocument document, string format) => format == Pdf ? writer.Pdf(document) : writer.Xlsx(document);

    /// <summary>Where the customer is, as its record says: the address, the P.O. box, the emirate and the country.</summary>
    private async Task<IReadOnlyList<string>> WhereAsync(Customer customer, CancellationToken cancellationToken)
    {
        var emirate = customer.EmirateCode is { } emirateCode ? await db.Emirates.AsNoTracking().Where(candidate => candidate.Code == emirateCode).Select(candidate => candidate.Name).FirstOrDefaultAsync(cancellationToken) : null;
        var country = customer.CountryCode is { } countryCode ? await db.Countries.AsNoTracking().Where(candidate => candidate.Code == countryCode).Select(candidate => candidate.Name).FirstOrDefaultAsync(cancellationToken) : null;
        string?[] lines =
        [
            .. (customer.Address ?? string.Empty).ReplaceLineEndings("\n").Split('\n'),
            string.IsNullOrWhiteSpace(customer.PoBox) ? null : $"P.O. Box {customer.PoBox.Trim()}",
            string.Join(", ", new[] { emirate, country }.Where(part => !string.IsNullOrWhiteSpace(part))),
        ];
        return [.. lines.Where(line => !string.IsNullOrWhiteSpace(line)).Select(line => line!.Trim())];
    }
}

/// <summary>
/// The document of the latest version: made now, and marked as a draft, while it has not gone to the customer; and afterwards the very file that went. Nothing is saved.
/// </summary>
internal sealed class GetProposalDocumentHandler(IAdministrationDb db, ProposalLoader loader, ProposalDocuments documents, IPrivateFileStore store) : IHandler<GetProposalDocumentQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetProposalDocumentQuery query, CancellationToken cancellationToken)
    {
        if (ProposalDocuments.FormatOf(query.Format) is not { } format)
        {
            return ProposalErrorsOf.UnknownFormat;
        }

        // A deleted one can still be looked at, as it is saved.
        var rows = query.Input is null ? db.ProposalsIncludingDeleted() : db.Proposals;
        var proposal = await rows.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (proposal is null)
        {
            return ProposalErrorsOf.NotFound;
        }

        var revision = (await loader.RevisionAsync(proposal, proposal.LatestRevision, track: false, cancellationToken))!;
        var type = ProposalDocuments.ContentTypeOf(format);
        if (revision.WasSent)
        {
            var kept = await db.ProposalFiles.AsNoTracking()
                .Where(file => file.RevisionId == revision.Id && file.Kind == ProposalFileKind.Document && file.ContentType == type)
                .OrderByDescending(file => file.Id)
                .FirstOrDefaultAsync(cancellationToken);
            var opened = kept is null ? null : await store.OpenReadAsync(kept.StorageName, cancellationToken);
            return opened is { IsSuccess: true } ? new RecordFileContent(kept!.FileName, kept.ContentType, opened.Value) : RecordFileRules.Proposals.NotFound;
        }

        var board = await loader.DraftAsync(proposal, revision, track: false, cancellationToken);
        var state = query.Input is null ? board.Saved() : board.With(query.Input);
        if (state.IsFailure)
        {
            return state.Error;
        }

        var result = board.Work(state.Value);
        if (result.Problems.Count > 0)
        {
            return ProposalErrorsOf.NotReady(result.Problems);
        }

        var document = await documents.OfAsync(proposal, revision, state.Value, result, isDraft: true, cancellationToken);
        return new RecordFileContent($"{ExportText.VersionName(proposal.Number, revision.Number)}-draft.{format}", type, new MemoryStream(documents.Make(document, format), writable: false));
    }
}
