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
/// Takes a file for a customer, before the customer is saved: it belongs to nobody until a save of a customer names it, and is thrown away
/// if none does within a day. What the file is, is decided by reading its bytes.
/// </summary>
public sealed record UploadCustomerFileCommand(string? Purpose, string? FileName, byte[] Content) : ICommand<CustomerFileDetail>;

public sealed record GetCustomerPictureQuery(long CustomerId) : IQuery<RecordFileContent>;

public sealed record GetCustomerDocumentFileQuery(long CustomerId, long DocumentId) : IQuery<RecordFileContent>;

internal sealed class UploadCustomerFileHandler(IAdministrationDb db, IPrivateFileStore store, ICallerSecurity caller, TimeProvider time)
    : IHandler<UploadCustomerFileCommand, CustomerFileDetail>
{
    private static readonly TimeSpan UnusedFor = TimeSpan.FromHours(24);
    private const int ClearedAtOnce = 50;

    public async Task<Result<CustomerFileDetail>> HandleAsync(UploadCustomerFileCommand command, CancellationToken cancellationToken)
    {
        var rules = RecordFileRules.Customers;

        // Whoever may add a customer or change one may give it a file. The endpoint can ask for only one permission, so the choice is made here.
        if (!caller.Allows(PermissionCodes.Operations.Basic.Customers.Customer.Create) && !caller.Allows(PermissionCodes.Operations.Basic.Customers.Customer.Edit))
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
        var unused = await db.CustomerFiles.Where(file => file.CustomerId == null && file.CreatedAt < cutoff).Take(ClearedAtOnce).ToListAsync(cancellationToken);
        db.CustomerFiles.RemoveRange(unused);

        var stored = await store.SaveAsync(content, cancellationToken);
        if (stored.IsFailure)
        {
            return rules.StorageUnavailable;
        }

        var accepted = judged.Value;
        var file = CustomerFile.Create(accepted.Purpose, accepted.FileName, accepted.ContentType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), stored.Value);
        db.CustomerFiles.Add(file);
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

        return new CustomerFileDetail(file.Id, file.FileName, file.ContentType, file.SizeBytes);
    }
}

/// <summary>A file is read only through its customer, by someone who may see that customer.</summary>
internal static class CustomerFileReads
{
    public static async Task<Result<RecordFileContent>> OpenAsync(IAdministrationDb db, IPrivateFileStore store, long fileId, CancellationToken cancellationToken)
    {
        var file = await db.CustomerFiles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == fileId, cancellationToken);
        if (file is null)
        {
            return RecordFileRules.Customers.NotFound;
        }

        var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
        return opened.IsFailure ? RecordFileRules.Customers.NotFound : new RecordFileContent(file.FileName, file.ContentType, opened.Value);
    }
}

internal sealed class GetCustomerPictureHandler(IAdministrationDb db, IPrivateFileStore store, BranchReach reach) : IHandler<GetCustomerPictureQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetCustomerPictureQuery query, CancellationToken cancellationToken)
    {
        var customer = await (await reach.VisibleAsync<Customer>(false, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == query.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        return customer.PictureFileId is { } picture
            ? await CustomerFileReads.OpenAsync(db, store, picture, cancellationToken)
            : RecordFileRules.Customers.NotFound;
    }
}

internal sealed class GetCustomerDocumentFileHandler(IAdministrationDb db, IPrivateFileStore store, BranchReach reach)
    : IHandler<GetCustomerDocumentFileQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetCustomerDocumentFileQuery query, CancellationToken cancellationToken)
    {
        var visible = await (await reach.VisibleAsync<Customer>(false, cancellationToken)).AnyAsync(customer => customer.Id == query.CustomerId, cancellationToken);
        if (!visible)
        {
            return CustomerErrors.NotFound;
        }

        var fileId = await db.CustomerDocuments
            .Where(document => document.Id == query.DocumentId && document.CustomerId == query.CustomerId)
            .Select(document => (long?)document.FileId)
            .FirstOrDefaultAsync(cancellationToken);

        return fileId is { } id ? await CustomerFileReads.OpenAsync(db, store, id, cancellationToken) : RecordFileRules.Customers.NotFound;
    }
}
