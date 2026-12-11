using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Media;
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

/// <summary>A file of a customer, ready to be sent.</summary>
public sealed record CustomerFileContent(string FileName, string ContentType, Stream Content);

public sealed record GetCustomerPictureQuery(long CustomerId) : IQuery<CustomerFileContent>;

public sealed record GetCustomerDocumentFileQuery(long CustomerId, long DocumentId) : IQuery<CustomerFileContent>;

public static class CustomerFileLimits
{
    public const int MaxPictureBytes = 5 * 1024 * 1024;
    public const int MaxDocumentBytes = 10 * 1024 * 1024;
    public const int MaxPictureSide = 8192;
}

public static class CustomerFileErrors
{
    public static readonly Error NotFound = Error.NotFound("customer_file.not_found", "The file was not found.");

    public static readonly Error NotAllowed = Error.Forbidden("auth.permission_denied", "You may not add files to customers.");

    public static readonly Error StorageUnavailable = Error.BusinessRule(
        "customer_file.storage_unavailable",
        "The file could not be saved on the server right now. Try again later, or ask an administrator to check where files are stored.");

    public static Error Refused(string code, string message) => Error.Validation(code, message, new Dictionary<string, string[]> { ["file"] = [message] });
}

internal sealed class UploadCustomerFileHandler(IAdministrationDb db, IPrivateFileStore store, ICallerSecurity caller, TimeProvider time)
    : IHandler<UploadCustomerFileCommand, CustomerFileDetail>
{
    private static readonly TimeSpan UnusedFor = TimeSpan.FromHours(24);
    private const int ClearedAtOnce = 50;

    public async Task<Result<CustomerFileDetail>> HandleAsync(UploadCustomerFileCommand command, CancellationToken cancellationToken)
    {
        // Whoever may add a customer or change one may give it a file. The endpoint can ask for only one permission, so the choice is made here.
        if (!caller.Allows(PermissionCodes.Operations.Basic.Customers.Customer.Create) && !caller.Allows(PermissionCodes.Operations.Basic.Customers.Customer.Edit))
        {
            return CustomerFileErrors.NotAllowed;
        }

        var purpose = command.Purpose?.Trim().ToLowerInvariant();
        if (purpose is not (CustomerFilePurposes.Picture or CustomerFilePurposes.Document))
        {
            return CustomerFileErrors.Refused("customer_file.unknown_purpose", "Say whether the file is a picture or a document.");
        }

        var content = command.Content;
        var picture = purpose == CustomerFilePurposes.Picture;
        if (content.Length == 0)
        {
            return CustomerFileErrors.Refused("customer_file.empty", "The file is empty.");
        }

        if (content.Length > (picture ? CustomerFileLimits.MaxPictureBytes : CustomerFileLimits.MaxDocumentBytes))
        {
            return CustomerFileErrors.Refused("customer_file.too_large", picture ? "The picture can be at most 5 MB." : "The file can be at most 10 MB.");
        }

        var fileName = DocumentFileNames.Clean(command.FileName, picture ? "picture" : "document");
        var contentType = picture ? PictureTypeOf(content) : DocumentInspector.ContentTypeOf(content, fileName);
        if (contentType is null)
        {
            return CustomerFileErrors.Refused(
                "customer_file.unsupported_type",
                picture ? "Choose a PNG, JPG or WebP picture." : "Attach a PDF, an image, or a Word, Excel or PowerPoint file without macros.");
        }

        var cutoff = time.GetUtcNow() - UnusedFor;
        var unused = await db.CustomerFiles.Where(file => file.CustomerId == null && file.CreatedAt < cutoff).Take(ClearedAtOnce).ToListAsync(cancellationToken);
        db.CustomerFiles.RemoveRange(unused);

        var stored = await store.SaveAsync(content, cancellationToken);
        if (stored.IsFailure)
        {
            return CustomerFileErrors.StorageUnavailable;
        }

        var file = CustomerFile.Create(purpose, fileName, contentType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), stored.Value);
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

    private static string? PictureTypeOf(byte[] content) =>
        ImageInspector.Inspect(content).Info is { } image && image.Width <= CustomerFileLimits.MaxPictureSide && image.Height <= CustomerFileLimits.MaxPictureSide
            ? image.ContentType
            : null;
}

/// <summary>A file is read only through its customer, by someone who may see that customer.</summary>
internal static class CustomerFileReads
{
    public static async Task<Result<CustomerFileContent>> OpenAsync(IAdministrationDb db, IPrivateFileStore store, long fileId, CancellationToken cancellationToken)
    {
        var file = await db.CustomerFiles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == fileId, cancellationToken);
        if (file is null)
        {
            return CustomerFileErrors.NotFound;
        }

        var opened = await store.OpenReadAsync(file.StorageName, cancellationToken);
        return opened.IsFailure ? CustomerFileErrors.NotFound : new CustomerFileContent(file.FileName, file.ContentType, opened.Value);
    }
}

internal sealed class GetCustomerPictureHandler(IAdministrationDb db, IPrivateFileStore store, BranchReach reach) : IHandler<GetCustomerPictureQuery, CustomerFileContent>
{
    public async Task<Result<CustomerFileContent>> HandleAsync(GetCustomerPictureQuery query, CancellationToken cancellationToken)
    {
        var customer = await (await reach.VisibleAsync<Customer>(false, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == query.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        return customer.PictureFileId is { } picture
            ? await CustomerFileReads.OpenAsync(db, store, picture, cancellationToken)
            : CustomerFileErrors.NotFound;
    }
}

internal sealed class GetCustomerDocumentFileHandler(IAdministrationDb db, IPrivateFileStore store, BranchReach reach)
    : IHandler<GetCustomerDocumentFileQuery, CustomerFileContent>
{
    public async Task<Result<CustomerFileContent>> HandleAsync(GetCustomerDocumentFileQuery query, CancellationToken cancellationToken)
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

        return fileId is { } id ? await CustomerFileReads.OpenAsync(db, store, id, cancellationToken) : CustomerFileErrors.NotFound;
    }
}
