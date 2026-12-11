using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// An uploaded file of a supplier, kept in the private files folder under a random name. It is uploaded first, belonging to nobody, and
/// becomes a supplier's when that supplier is saved naming it. Unlike the images of the sign-in page it is never public: it is read only
/// through its supplier, by someone who may see the supplier.
/// </summary>
[NotAudited]
public sealed class SupplierFile : CompanyEntity
{
    public const int MaxPurpose = 16;
    public const int MaxFileName = DocumentFileNames.MaxLength;
    public const int MaxContentType = 100;
    public const int ChecksumLength = 64;
    public const int StorageNameLength = 32;

    private SupplierFile()
    {
    }

    /// <summary>The supplier the file belongs to; null while it has only been uploaded.</summary>
    public long? SupplierId { get; private set; }

    /// <summary>One of <see cref="RecordFilePurposes"/>.</summary>
    public string Purpose { get; private set; } = RecordFilePurposes.Document;

    /// <summary>The name to give it when it is downloaded, already made safe.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>What its bytes show it to be, never what the browser said.</summary>
    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the bytes, in hexadecimal.</summary>
    public string Checksum { get; private set; } = string.Empty;

    public string StorageName { get; private set; } = string.Empty;

    public static SupplierFile Create(string purpose, string fileName, string contentType, long sizeBytes, string checksum, string storageName) => new()
    {
        Purpose = purpose,
        FileName = fileName,
        ContentType = contentType,
        SizeBytes = sizeBytes,
        Checksum = checksum,
        StorageName = storageName,
    };

    public void AttachTo(Supplier supplier) => SupplierId = supplier.Id;
}
