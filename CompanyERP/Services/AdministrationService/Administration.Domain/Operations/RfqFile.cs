using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// An uploaded file of an RFQ (the customer's Excel sheet or PDF), kept in the private files folder under a random name. It is uploaded first, belonging to nobody, and becomes an RFQ's
/// when that RFQ is saved naming it. It is never public: it is read only through its RFQ, by someone who may see the RFQ. Changes are logged as changes of the RFQ.
/// </summary>
[NotAudited]
public sealed class RfqFile : CompanyEntity
{
    public const int MaxFileName = DocumentFileNames.MaxLength;
    public const int MaxContentType = 100;
    public const int ChecksumLength = 64;
    public const int StorageNameLength = 32;

    private RfqFile()
    {
    }

    /// <summary>The RFQ the file belongs to; null while it has only been uploaded.</summary>
    public long? RfqId { get; private set; }

    /// <summary>The name to give it when it is downloaded, already made safe.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>What its bytes show it to be, never what the browser said.</summary>
    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the bytes, in hexadecimal.</summary>
    public string Checksum { get; private set; } = string.Empty;

    public string StorageName { get; private set; } = string.Empty;

    public static RfqFile Create(string fileName, string contentType, long sizeBytes, string checksum, string storageName) => new()
    {
        FileName = fileName,
        ContentType = contentType,
        SizeBytes = sizeBytes,
        Checksum = checksum,
        StorageName = storageName,
    };

    public void AttachTo(Rfq rfq) => RfqId = rfq.Id;
}
