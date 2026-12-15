using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>Reading the bid of an RFQ and the principal's part of it. A principal's document is told of by its type, kind of file and size, never by a file name.</summary>
internal static class RfqBidReads
{
    /// <summary>The bid as it is kept: what the detail of an RFQ carries, and what a save of it answers. A bid that has never been saved is empty, at version 0.</summary>
    public static async Task<RfqBidDetail> BidAsync(IAdministrationDb db, long rfqId, bool rfqIsDeleted, CancellationToken cancellationToken)
    {
        var row = await db.RfqBids.AsNoTracking()
            .Where(bid => bid.RfqId == rfqId)
            .Select(bid => new { Bid = bid, Version = EF.Property<uint>(bid, OperationsReads.VersionColumn) })
            .FirstOrDefaultAsync(cancellationToken);

        // In the order of the customer's sheet, which is the order of the kinds (the column holds their names, so the database would put them in the order of the alphabet).
        var fixedKinds = RfqBidDocumentKinds.Fixed.ToList();
        var documents = (await db.RfqBidDocuments.AsNoTracking()
                .Where(document => document.RfqId == rfqId && fixedKinds.Contains(document.Kind))
                .ToListAsync(cancellationToken))
            .OrderBy(document => document.Kind)
            .ThenBy(document => document.Id)
            .Select(document => new RfqBidDocumentDetail(document.Id, RfqBidDocumentKinds.Word(document.Kind), document.FileName, document.ContentType, document.SizeBytes))
            .ToList();

        // The additional documents of both tabs, in the order they were put in, each told of by its document type's name.
        var additionalKinds = RfqBidDocumentKinds.Additional.ToList();
        var additional = await db.RfqBidDocuments.AsNoTracking()
            .Where(document => document.RfqId == rfqId && additionalKinds.Contains(document.Kind))
            .OrderBy(document => document.SortOrder)
            .ThenBy(document => document.Id)
            .ToListAsync(cancellationToken);
        var typeIds = additional.Select(document => document.DocumentTypeId).OfType<long>().Distinct().ToList();
        var types = typeIds.Count == 0
            ? []
            : await db.AcrossBranches<DocumentType>(includeDeleted: true).AsNoTracking()
                .Where(type => typeIds.Contains(type.Id))
                .ToDictionaryAsync(type => type.Id, type => type.Name, cancellationToken);

        var answers = row?.Bid.Answers() ?? new RfqBidAnswers();
        return new RfqBidDetail(
            row?.Version ?? 0,
            !rfqIsDeleted,
            BidWords.Word(answers.BiddingAs),
            answers.SpecialInstructions,
            answers.HasTechnicalDeviation,
            answers.BidValidityDays,
            BidWords.Word(answers.BidderIcvType),
            answers.BidderIcvScore,
            answers.IcvCertificateExpiry,
            answers.IsLocalManufacturer,
            BidWords.Word(answers.Prequalification),
            BidWords.Word(answers.LocalSourcing),
            documents,
            [.. additional.Select(document => new RfqBidAdditionalDocumentDetail(
                document.Id,
                RfqBidDocumentKinds.Word(document.Kind),
                document.DocumentTypeId ?? 0,
                document.DocumentTypeId is { } typeId ? types.GetValueOrDefault(typeId, string.Empty) : string.Empty,
                document.FileName,
                document.ContentType,
                document.SizeBytes))]);
    }

    public static async Task<RfqPrincipalDetail> PrincipalAsync(IAdministrationDb db, long rfqId, CancellationToken cancellationToken)
    {
        var row = await db.RfqPrincipals.AsNoTracking()
            .Where(principal => principal.RfqId == rfqId)
            .Select(principal => new { Principal = principal, Version = EF.Property<uint>(principal, OperationsReads.VersionColumn) })
            .FirstOrDefaultAsync(cancellationToken);

        var documents = await db.RfqBidDocuments.AsNoTracking()
            .Where(document => document.RfqId == rfqId && document.Kind == RfqBidDocumentKind.Principal)
            .OrderBy(document => document.SortOrder)
            .ThenBy(document => document.Id)
            .ToListAsync(cancellationToken);

        var typeIds = documents.Select(document => document.DocumentTypeId).OfType<long>().Distinct().ToList();
        var types = typeIds.Count == 0
            ? []
            : await db.AcrossBranches<DocumentType>(includeDeleted: true).AsNoTracking()
                .Where(type => typeIds.Contains(type.Id))
                .ToDictionaryAsync(type => type.Id, type => type.Name, cancellationToken);

        var answers = row?.Principal.Answers() ?? new RfqPrincipalAnswers();
        return new RfqPrincipalDetail(
            row?.Version ?? 0,
            BidWords.Word(answers.IcvType),
            BidWords.Word(answers.Structure),
            answers.IcvScore,
            [.. documents.Select(document => new RfqPrincipalDocumentDetail(
                document.Id,
                document.DocumentTypeId ?? 0,
                document.DocumentTypeId is { } typeId ? types.GetValueOrDefault(typeId, string.Empty) : string.Empty,
                document.ContentType,
                document.SizeBytes))]);
    }
}

/// <summary>
/// Saves the answers and the documents (the eight fixed ones and the additional ones) of an RFQ's bid. It works in every status of a live RFQ, and it compares the version the person looked at with the bid's own row, never with the RFQ's: so it
/// is not refused because an enquiry was sent meanwhile, and saving it never makes the Suppliers tab out of date. The change is said in the log of the RFQ.
/// </summary>
internal sealed class SaveRfqBidHandler(IAdministrationDb db, RfqBidRows rows) : IHandler<SaveRfqBidCommand, RfqBidDetail>
{
    public Task<Result<RfqBidDetail>> HandleAsync(SaveRfqBidCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqBidDetail>(db, async () =>
        {
            var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == command.RfqId, cancellationToken);
            if (rfq is null)
            {
                return RfqErrorsOf.NotFound;
            }

            var saved = await rows.SaveBidAsync(rfq, command, cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error;
            }

            if (saved.Value.Any)
            {
                rfq.RecordBidChange(saved.Value.Describe(rfq), saved.Value.Before, saved.Value.After);
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (DbFailures.IsIndex(exception, "ux_rfq_bids_rfq"))
                {
                    // Somebody saved the first bid of this RFQ between the look and the save: what the person looked at is out of date.
                    return CommonErrors.StaleRecord;
                }
            }

            return await RfqBidReads.BidAsync(db, rfq.Id, rfq.IsDeleted, cancellationToken);
        });
}

/// <summary>The principal's part of an RFQ's bid, for a person who holds the right to see it (the endpoint asks for it) and may see the RFQ.</summary>
internal sealed class GetRfqPrincipalHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<GetRfqPrincipalQuery, RfqPrincipalDetail>
{
    public async Task<Result<RfqPrincipalDetail>> HandleAsync(GetRfqPrincipalQuery query, CancellationToken cancellationToken)
    {
        if (!caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.View))
        {
            return RfqBidErrors.NotAllowed;
        }

        // A deleted RFQ can still be looked at (from the list of deleted records), so its principal's part can be read as well.
        if (!await db.RfqsIncludingDeleted().AnyAsync(rfq => rfq.Id == query.RfqId, cancellationToken))
        {
            return RfqErrorsOf.NotFound;
        }

        return await RfqBidReads.PrincipalAsync(db, query.RfqId, cancellationToken);
    }
}

/// <summary>Saves the principal's part and documents of an RFQ's bid, as <see cref="SaveRfqBidHandler"/> saves the rest: in every status, against the part's own version.</summary>
internal sealed class SaveRfqPrincipalHandler(IAdministrationDb db, RfqBidRows rows, ICallerSecurity caller) : IHandler<SaveRfqPrincipalCommand, RfqPrincipalDetail>
{
    public Task<Result<RfqPrincipalDetail>> HandleAsync(SaveRfqPrincipalCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqPrincipalDetail>(db, async () =>
        {
            // The endpoint asks for the right to change the principal's documents. A save answers with the whole part, so whoever changes it must also be allowed to see it, and to see RFQs.
            if (!caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.View))
            {
                return RfqBidErrors.NotAllowed;
            }

            if (!caller.Allows(PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.View))
            {
                return RfqBidErrors.PrincipalNotAllowed;
            }

            var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == command.RfqId, cancellationToken);
            if (rfq is null)
            {
                return RfqErrorsOf.NotFound;
            }

            var saved = await rows.SavePrincipalAsync(rfq, command, cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error;
            }

            if (saved.Value.Any)
            {
                rfq.RecordBidChange(saved.Value.Describe(rfq), saved.Value.Before, saved.Value.After);
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (DbFailures.IsIndex(exception, "ux_rfq_principals_rfq"))
                {
                    return CommonErrors.StaleRecord;
                }
            }

            return await RfqBidReads.PrincipalAsync(db, rfq.Id, cancellationToken);
        });
}

/// <summary>
/// Takes a document for a bid, before the bid is saved: it belongs to nobody until a save names it, and is thrown away if none does within a day. What it is, is decided by reading its bytes; what it is
/// for (<see cref="UploadRfqBidFileCommand.Kind"/>) is fixed now and never changes. Whoever may add an RFQ or change one may give it a fixed document; a principal's document needs the right to those.
/// </summary>
internal sealed class UploadRfqBidFileHandler(IAdministrationDb db, IPrivateFileStore store, ICallerSecurity caller, TimeProvider time)
    : IHandler<UploadRfqBidFileCommand, RfqBidDocumentDetail>
{
    private static readonly TimeSpan UnusedFor = TimeSpan.FromHours(24);
    private const int ClearedAtOnce = 50;

    public async Task<Result<RfqBidDocumentDetail>> HandleAsync(UploadRfqBidFileCommand command, CancellationToken cancellationToken)
    {
        var rules = RecordFileRules.RfqBidDocuments;
        if (!RfqBidDocumentKinds.TryParse(command.Kind, out var kind))
        {
            const string Message = "Say which document it is.";
            return Error.Validation("rfq_bid_file.unknown_kind", Message, new Dictionary<string, string[]> { ["kind"] = [Message] });
        }

        var allowed = kind == RfqBidDocumentKind.Principal
            ? caller.Allows(PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.Edit) && caller.Allows(PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.View)
            : caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Create) || caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Edit);
        if (!allowed)
        {
            return rules.NotAllowed;
        }

        var content = command.Content;
        var judged = rules.Judge(null, command.FileName, content);
        if (judged.IsFailure)
        {
            return judged.Error;
        }

        var cutoff = time.GetUtcNow() - UnusedFor;
        var unused = await db.RfqBidDocuments.Where(document => document.RfqId == null && document.CreatedAt < cutoff).Take(ClearedAtOnce).ToListAsync(cancellationToken);
        db.RfqBidDocuments.RemoveRange(unused);

        var stored = await store.SaveAsync(content, cancellationToken);
        if (stored.IsFailure)
        {
            return rules.StorageUnavailable;
        }

        var accepted = judged.Value;
        var document = RfqBidDocument.Create(kind, accepted.FileName, accepted.ContentType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), stored.Value);
        db.RfqBidDocuments.Add(document);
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

        return new RfqBidDocumentDetail(document.Id, RfqBidDocumentKinds.Word(document.Kind), document.FileName, document.ContentType, document.SizeBytes);
    }
}

/// <summary>One of the eight fixed documents of a bid, or an additional one, read through its RFQ by someone who may see that RFQ. A principal's document is never found here.</summary>
internal sealed class GetRfqBidDocumentFileHandler(IAdministrationDb db, IPrivateFileStore store) : IHandler<GetRfqBidDocumentFileQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetRfqBidDocumentFileQuery query, CancellationToken cancellationToken)
    {
        if (!await db.RfqsIncludingDeleted().AnyAsync(rfq => rfq.Id == query.RfqId, cancellationToken))
        {
            return RfqErrorsOf.NotFound;
        }

        var document = await db.RfqBidDocuments.AsNoTracking().FirstOrDefaultAsync(
            candidate => candidate.Id == query.DocumentId && candidate.RfqId == query.RfqId && candidate.Kind != RfqBidDocumentKind.Principal,
            cancellationToken);
        if (document is null)
        {
            return RecordFileRules.RfqBidDocuments.NotFound;
        }

        var opened = await store.OpenReadAsync(document.StorageName, cancellationToken);
        return opened.IsFailure ? RecordFileRules.RfqBidDocuments.NotFound : new RecordFileContent(document.FileName, document.ContentType, opened.Value);
    }
}

/// <summary>
/// One of the principal's documents, for a person who holds the right to them (the endpoint asks for it) and may see the RFQ. It is sent under a name made of the RFQ's number and the document's type, never
/// the name it was uploaded with.
/// </summary>
internal sealed class GetRfqPrincipalDocumentFileHandler(IAdministrationDb db, IPrivateFileStore store, ICallerSecurity caller)
    : IHandler<GetRfqPrincipalDocumentFileQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetRfqPrincipalDocumentFileQuery query, CancellationToken cancellationToken)
    {
        if (!caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.View))
        {
            return RfqBidErrors.NotAllowed;
        }

        var rfq = await db.RfqsIncludingDeleted().AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.RfqId, cancellationToken);
        if (rfq is null)
        {
            return RfqErrorsOf.NotFound;
        }

        var document = await db.RfqBidDocuments.AsNoTracking().FirstOrDefaultAsync(
            candidate => candidate.Id == query.DocumentId && candidate.RfqId == query.RfqId && candidate.Kind == RfqBidDocumentKind.Principal,
            cancellationToken);
        if (document is null)
        {
            return RecordFileRules.RfqBidDocuments.NotFound;
        }

        var typeName = document.DocumentTypeId is { } typeId
            ? await db.AcrossBranches<DocumentType>(includeDeleted: true).AsNoTracking().Where(type => type.Id == typeId).Select(type => type.Name).FirstOrDefaultAsync(cancellationToken)
            : null;
        var extension = document.Extension();
        var name = DocumentFileNames.Clean($"{rfq.Number} {typeName}{extension}", $"{rfq.Number}{extension}");

        var opened = await store.OpenReadAsync(document.StorageName, cancellationToken);
        return opened.IsFailure ? RecordFileRules.RfqBidDocuments.NotFound : new RecordFileContent(name, document.ContentType, opened.Value);
    }
}

internal sealed class SaveRfqBidCommandValidator : AbstractValidator<SaveRfqBidCommand>
{
    /// <summary>The customer's sheet has eight entries that ask for a file, one each.</summary>
    private const int MaxDocuments = 8;

    /// <summary>The additional documents of both tabs together.</summary>
    private const int MaxAdditionalDocuments = 100;

    public SaveRfqBidCommandValidator()
    {
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version of the bid you are changing.");

        RuleFor(command => command.BiddingAs).Must(word => BidWords.TryParse(word, out BiddingAs? _)).WithMessage("Choose Agent or Direct.");
        RuleFor(command => command.SpecialInstructions)
            .Must(text => (OrgText.Clean(text)?.Length ?? 0) <= RfqBid.MaxSpecialInstructions)
            .WithMessage($"The special instructions can have at most {RfqBid.MaxSpecialInstructions} characters.")
            .Must(text => !RfqBid.HasNul(text))
            .WithMessage(RfqBid.NulMessage);
        RuleFor(command => command.BidValidityDays)
            .Must(days => days is null || (days >= RfqBid.MinBidValidityDays && days <= RfqBid.MaxBidValidityDays))
            .WithMessage($"The bid validity is a whole number of days from {RfqBid.MinBidValidityDays} to {RfqBid.MaxBidValidityDays}.");
        RuleFor(command => command.BidderIcvType).Must(word => BidWords.TryParse(word, out IcvSupplierType? _)).WithMessage("Choose Service Provider or Goods Manufacturer.");
        RuleFor(command => command.BidderIcvScore)
            .Must(score => score is null || RfqBid.IsScore(score.Value))
            .WithMessage("The ICV score is a percentage from 0 to 100, with at most two decimals.");
        RuleFor(command => command.Prequalification).Must(word => BidWords.TryParse(word, out BidConfirmation? _)).WithMessage("Choose one of the answers.");
        RuleFor(command => command.LocalSourcing).Must(word => BidWords.TryParse(word, out BidConfirmation? _)).WithMessage("Choose one of the answers.");

        RuleFor(command => command.DocumentIds)
            .Must(ids => ids is null || ids.Count <= MaxDocuments)
            .WithMessage($"A bid can have at most {MaxDocuments} documents here, one for each entry.");
        RuleForEach(command => command.DocumentIds).GreaterThan(0).WithMessage("One of the documents is not valid. Attach it again.");

        RuleFor(command => command.AdditionalDocuments)
            .Must(documents => documents is null || documents.Count <= MaxAdditionalDocuments)
            .WithMessage($"There can be at most {MaxAdditionalDocuments} additional documents.");
        // A rule for each child skips an element that is null, so the element is judged first.
        RuleForEach(command => command.AdditionalDocuments).NotNull().WithMessage("One of the documents is not valid. Attach it again.");
        RuleForEach(command => command.AdditionalDocuments).ChildRules(document =>
        {
            document.RuleFor(row => row.Id).NotNull().GreaterThan(0).WithMessage("One of the documents is not valid. Attach it again.");
            document.RuleFor(row => row.DocumentTypeId).NotNull().GreaterThan(0).WithMessage("Choose the document type.");
        });
    }
}

internal sealed class SaveRfqPrincipalCommandValidator : AbstractValidator<SaveRfqPrincipalCommand>
{
    private const int MaxDocuments = 100;

    public SaveRfqPrincipalCommandValidator()
    {
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version of the principal's part you are changing.");

        RuleFor(command => command.IcvType).Must(word => BidWords.TryParse(word, out IcvSupplierType? _)).WithMessage("Choose Service Provider or Goods Manufacturer.");
        RuleFor(command => command.Structure).Must(word => BidWords.TryParse(word, out PrincipalStructure? _)).WithMessage("Choose Not Applicable, Consortium or Joint Venture.");
        RuleFor(command => command.IcvScore)
            .Must(score => score is null || RfqBid.IsScore(score.Value))
            .WithMessage("The ICV percentage is a number from 0 to 100, with at most two decimals.");

        RuleFor(command => command.Documents)
            .Must(documents => documents is null || documents.Count <= MaxDocuments)
            .WithMessage($"There can be at most {MaxDocuments} principal documents.");
        // A rule for each child skips an element that is null, so the element is judged first: one that is null is a mistake of the caller's, not a failure of ours.
        RuleForEach(command => command.Documents).NotNull().WithMessage("One of the documents is not valid. Attach it again.");
        RuleForEach(command => command.Documents).ChildRules(document =>
        {
            document.RuleFor(row => row.Id).NotNull().GreaterThan(0).WithMessage("One of the documents is not valid. Attach it again.");
            document.RuleFor(row => row.DocumentTypeId).NotNull().GreaterThan(0).WithMessage("Choose the document type.");
        });
    }
}
