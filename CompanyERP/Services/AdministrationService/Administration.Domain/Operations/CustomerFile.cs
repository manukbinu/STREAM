using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What a file of a customer is for.</summary>
public static class CustomerFilePurposes
{
    public const string Picture = "picture";
    public const string Document = "document";

    public static readonly IReadOnlyList<string> All = [Picture, Document];
}

/// <summary>
/// An uploaded file of a customer, kept in the private files folder under a random name. It is uploaded first, belonging to nobody, and
/// becomes a customer's when that customer is saved naming it. Unlike the images of the sign-in page it is never public: it is read only
/// through its customer, by someone who may see the customer.
/// </summary>
[NotAudited]
public sealed class CustomerFile : CompanyEntity
{
    public const int MaxPurpose = 16;
    public const int MaxFileName = 150;
    public const int MaxContentType = 100;
    public const int ChecksumLength = 64;
    public const int StorageNameLength = 32;

    private CustomerFile()
    {
    }

    /// <summary>The customer the file belongs to; null while it has only been uploaded.</summary>
    public long? CustomerId { get; private set; }

    /// <summary>One of <see cref="CustomerFilePurposes"/>.</summary>
    public string Purpose { get; private set; } = CustomerFilePurposes.Document;

    /// <summary>The name to give it when it is downloaded, already made safe.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>What its bytes show it to be, never what the browser said.</summary>
    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the bytes, in hexadecimal.</summary>
    public string Checksum { get; private set; } = string.Empty;

    public string StorageName { get; private set; } = string.Empty;

    public static CustomerFile Create(string purpose, string fileName, string contentType, long sizeBytes, string checksum, string storageName) => new()
    {
        Purpose = purpose,
        FileName = fileName,
        ContentType = contentType,
        SizeBytes = sizeBytes,
        Checksum = checksum,
        StorageName = storageName,
    };

    public void AttachTo(Customer customer) => CustomerId = customer.Id;
}
