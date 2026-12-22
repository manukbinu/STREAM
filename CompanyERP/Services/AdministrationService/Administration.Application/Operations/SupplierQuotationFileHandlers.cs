using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>Keeps a file a person puts in with a quotation. What it is, is decided by reading its bytes; it belongs to nobody until a save names it, and is thrown away if none does within a day.</summary>
internal sealed class UploadSupplierQuotationFileHandler(IAdministrationDb db, IPrivateFileStore store, ICallerSecurity caller, TimeProvider time)
    : IHandler<UploadSupplierQuotationFileCommand, QuotationFileDetail>
{
    private static readonly TimeSpan UnusedFor = TimeSpan.FromHours(24);
    private const int ClearedAtOnce = 50;

    public async Task<Result<QuotationFileDetail>> HandleAsync(UploadSupplierQuotationFileCommand command, CancellationToken cancellationToken)
    {
        var rules = RecordFileRules.SupplierQuotations;

        // Whoever may add a quotation or change one may give it a file. The endpoint can ask for only one permission, so the choice is made here.
        if (!caller.Allows(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Create) && !caller.Allows(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Edit))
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
        var unused = await db.SupplierQuotationFiles.Where(file => file.QuotationId == null && file.CreatedAt < cutoff).OrderBy(file => file.Id).Take(ClearedAtOnce).ToListAsync(cancellationToken);
        db.SupplierQuotationFiles.RemoveRange(unused);

        var stored = await store.SaveAsync(content, cancellationToken);
        if (stored.IsFailure)
        {
            return rules.StorageUnavailable;
        }

        var accepted = judged.Value;
        var file = SupplierQuotationFile.Upload(accepted.FileName, accepted.ContentType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), stored.Value);
        db.SupplierQuotationFiles.Add(file);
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

        return new QuotationFileDetail(file.Id, file.FileName, file.ContentType, file.SizeBytes, QuotationWire.Of(file.Kind), VersionNumber: null, MailId: null, AnswersRevision: null);
    }
}

/// <summary>A file is read only through its quotation, by someone who may see that quotation.</summary>
internal sealed class GetSupplierQuotationFileHandler(IAdministrationDb db, IPrivateFileStore store) : IHandler<GetSupplierQuotationFileQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetSupplierQuotationFileQuery query, CancellationToken cancellationToken)
    {
        // A deleted quotation can still be looked at (from the list of deleted records), so its files can be read as well.
        if (!await db.SupplierQuotationsIncludingDeleted().AnyAsync(quotation => quotation.Id == query.Id, cancellationToken))
        {
            return QuotationErrorsOf.NotFound;
        }

        var file = await db.SupplierQuotationFiles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.FileId && candidate.QuotationId == query.Id, cancellationToken);
        if (file is null)
        {
            return RecordFileRules.SupplierQuotations.NotFound;
        }

        var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
        return opened.IsFailure ? RecordFileRules.SupplierQuotations.NotFound : new RecordFileContent(file.FileName, file.ContentType, opened.Value);
    }
}
