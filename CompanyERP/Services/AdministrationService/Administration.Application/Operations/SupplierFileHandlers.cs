using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Takes a file for a supplier, before the supplier is saved: it belongs to nobody until a save of a supplier names it, and is thrown away
/// if none does within a day. What the file is, is decided by reading its bytes.
/// </summary>
public sealed record UploadSupplierFileCommand(string? Purpose, string? FileName, byte[] Content) : ICommand<SupplierFileDetail>;

public sealed record GetSupplierPictureQuery(long SupplierId) : IQuery<RecordFileContent>;

public sealed record GetSupplierDocumentFileQuery(long SupplierId, long DocumentId) : IQuery<RecordFileContent>;

internal sealed class UploadSupplierFileHandler(IAdministrationDb db, IPrivateFileStore store, ICallerSecurity caller, TimeProvider time)
    : IHandler<UploadSupplierFileCommand, SupplierFileDetail>
{
    private static readonly TimeSpan UnusedFor = TimeSpan.FromHours(24);
    private const int ClearedAtOnce = 50;

    public async Task<Result<SupplierFileDetail>> HandleAsync(UploadSupplierFileCommand command, CancellationToken cancellationToken)
    {
        var rules = RecordFileRules.Suppliers;

        // Whoever may add a supplier or change one may give it a file. The endpoint can ask for only one permission, so the choice is made here.
        if (!caller.Allows(PermissionCodes.Operations.Basic.Suppliers.Supplier.Create) && !caller.Allows(PermissionCodes.Operations.Basic.Suppliers.Supplier.Edit))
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
        var unused = await db.SupplierFiles.Where(file => file.SupplierId == null && file.CreatedAt < cutoff).Take(ClearedAtOnce).ToListAsync(cancellationToken);
        db.SupplierFiles.RemoveRange(unused);

        var stored = await store.SaveAsync(content, cancellationToken);
        if (stored.IsFailure)
        {
            return rules.StorageUnavailable;
        }

        var accepted = judged.Value;
        var file = SupplierFile.Create(accepted.Purpose, accepted.FileName, accepted.ContentType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), stored.Value);
        db.SupplierFiles.Add(file);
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

        return new SupplierFileDetail(file.Id, file.FileName, file.ContentType, file.SizeBytes);
    }
}

/// <summary>A file is read only through its supplier, by someone who may see that supplier.</summary>
internal static class SupplierFileReads
{
    public static async Task<Result<RecordFileContent>> OpenAsync(IAdministrationDb db, IPrivateFileStore store, long fileId, CancellationToken cancellationToken)
    {
        var file = await db.SupplierFiles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == fileId, cancellationToken);
        if (file is null)
        {
            return RecordFileRules.Suppliers.NotFound;
        }

        var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
        return opened.IsFailure ? RecordFileRules.Suppliers.NotFound : new RecordFileContent(file.FileName, file.ContentType, opened.Value);
    }
}

internal sealed class GetSupplierPictureHandler(IAdministrationDb db, IPrivateFileStore store, BranchReach reach) : IHandler<GetSupplierPictureQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetSupplierPictureQuery query, CancellationToken cancellationToken)
    {
        var supplier = await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == query.SupplierId, cancellationToken);
        if (supplier is null)
        {
            return SupplierErrors.NotFound;
        }

        return supplier.PictureFileId is { } picture
            ? await SupplierFileReads.OpenAsync(db, store, picture, cancellationToken)
            : RecordFileRules.Suppliers.NotFound;
    }
}

internal sealed class GetSupplierDocumentFileHandler(IAdministrationDb db, IPrivateFileStore store, BranchReach reach)
    : IHandler<GetSupplierDocumentFileQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetSupplierDocumentFileQuery query, CancellationToken cancellationToken)
    {
        var visible = await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AnyAsync(supplier => supplier.Id == query.SupplierId, cancellationToken);
        if (!visible)
        {
            return SupplierErrors.NotFound;
        }

        var fileId = await db.SupplierDocuments
            .Where(document => document.Id == query.DocumentId && document.SupplierId == query.SupplierId)
            .Select(document => (long?)document.FileId)
            .FirstOrDefaultAsync(cancellationToken);

        return fileId is { } id ? await SupplierFileReads.OpenAsync(db, store, id, cancellationToken) : RecordFileRules.Suppliers.NotFound;
    }
}
