using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>
/// Where the bytes of the uploaded images are kept: a folder outside the web root, one file for each image, under a random name the store makes up. Files are written and
/// read as they are; nothing is re-encoded. Everything that can go wrong with a disk (no folder, no room, no right to write, a file that is gone) comes back as a failed result:
/// a caller never has to catch an exception to answer a person properly.
/// </summary>
public interface IMediaStore
{
    /// <summary>Keeps the bytes under a new random name and answers with the name (and nothing else: no folder).</summary>
    Task<Result<string>> SaveAsync(ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>Opens the file for reading, from its start. The caller disposes the stream. A file that is not there is <c>media.not_found</c>.</summary>
    Task<Result<Stream>> OpenReadAsync(string storageName, CancellationToken cancellationToken);

    /// <summary>Removes the file. A file that is not there is not a failure: it is what was wanted.</summary>
    Task<Result> DeleteAsync(string storageName, CancellationToken cancellationToken);
}

/// <summary>
/// What a store answers when it cannot do what it was asked. Public because the store is implemented in another project, which has to say these things in the words the application
/// uses; a person sees them as they are.
/// </summary>
public static class MediaStoreErrors
{
    public static readonly Error NotFound = Error.NotFound("media.not_found", "The image was not found.");

    /// <summary>The folder for the images cannot be used (not set, not allowed, not writable, full, gone). Nothing the person did, and nothing they can fix: an administrator has to look at the server.</summary>
    public static readonly Error StorageUnavailable = Error.BusinessRule(
        "media.storage_unavailable",
        "The image could not be saved on the server right now. Try again later, or ask an administrator to check where images are stored.");
}

/// <summary>
/// The folder the private files are kept in (the documents and pictures of customers): the same careful store as the images of the sign-in
/// page, in a folder of its own (<c>Files:StoragePath</c>). Nothing in it is ever served without a permission check.
/// </summary>
public interface IPrivateFileStore : IMediaStore;
