using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where a file of a quotation came from.</summary>
public enum SupplierQuotationFileKind
{
    /// <summary>It came with a mail.</summary>
    Mail = 0,

    /// <summary>A person put it in.</summary>
    Person = 1,

    /// <summary>The sheet a revision was sent with, as the application made it.</summary>
    Sheet = 2,
}

/// <summary>
/// A file of a supplier's quotation, kept in the private files folder under a random name. One that a person puts in is uploaded first, belonging to nobody, and becomes a version's when that version is
/// saved naming it. It is never public: it is read only through its quotation, by someone who holds the right to supplier quotations. What it is was decided by its bytes. Changes are logged as changes of
/// the quotation, without the name of the file.
/// </summary>
[NotAudited]
public sealed class SupplierQuotationFile : CompanyEntity
{
    public const int MaxFileName = DocumentFileNames.MaxLength;
    public const int MaxContentType = 100;
    public const int ChecksumLength = 64;
    public const int StorageNameLength = 32;

    /// <summary>The most files a person can put in with one version.</summary>
    public const int MaxFilesOfAPerson = 20;

    private SupplierQuotationFile()
    {
    }

    /// <summary>The quotation it belongs to; null while it has only been uploaded.</summary>
    public long? QuotationId { get; private set; }

    /// <summary>The version it belongs to; null while it has only been uploaded.</summary>
    public long? RevisionId { get; private set; }

    /// <summary>The mail it came with, if it came with one.</summary>
    public long? MailId { get; private set; }

    public SupplierQuotationFileKind Kind { get; private set; }

    /// <summary>The name to give it when it is downloaded, already made safe.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>What its bytes show it to be, never what a mail or a browser said.</summary>
    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the bytes, in hexadecimal.</summary>
    public string Checksum { get; private set; } = string.Empty;

    public string StorageName { get; private set; } = string.Empty;

    /// <summary>When it is our own sheet, filled in by the supplier and holding at least one price: the version the sheet was made for. Its prices can be used. Null for any other file.</summary>
    public int? AnswersRevision { get; private set; }

    /// <summary>A file a person uploads; it belongs to nobody yet.</summary>
    public static SupplierQuotationFile Upload(string fileName, string contentType, long sizeBytes, string checksum, string storageName) =>
        Make(SupplierQuotationFileKind.Person, fileName, contentType, sizeBytes, checksum, storageName);

    /// <summary>A file that came with a mail.</summary>
    public static SupplierQuotationFile OfMail(SupplierQuotationMail mail, string fileName, string contentType, long sizeBytes, string checksum, string storageName, int? answersRevision)
    {
        ArgumentNullException.ThrowIfNull(mail);
        var file = Make(SupplierQuotationFileKind.Mail, fileName, contentType, sizeBytes, checksum, storageName);
        file.QuotationId = mail.QuotationId;
        file.RevisionId = mail.RevisionId;
        file.MailId = mail.Id;
        file.AnswersRevision = answersRevision;
        return file;
    }

    /// <summary>The sheet a revision goes out with.</summary>
    public static SupplierQuotationFile SheetOf(SupplierQuotationRevision revision, string fileName, string contentType, long sizeBytes, string checksum, string storageName)
    {
        ArgumentNullException.ThrowIfNull(revision);
        var file = Make(SupplierQuotationFileKind.Sheet, fileName, contentType, sizeBytes, checksum, storageName);
        file.QuotationId = revision.QuotationId;
        file.RevisionId = revision.Id;
        return file;
    }

    /// <summary>The file belongs to this version from now on: it was uploaded for it, or its mail has moved there.</summary>
    public void AttachTo(SupplierQuotationRevision revision)
    {
        ArgumentNullException.ThrowIfNull(revision);
        QuotationId = revision.QuotationId;
        RevisionId = revision.Id;
    }

    private static SupplierQuotationFile Make(SupplierQuotationFileKind kind, string fileName, string contentType, long sizeBytes, string checksum, string storageName) => new()
    {
        Kind = kind,
        FileName = fileName,
        ContentType = contentType,
        SizeBytes = sizeBytes,
        Checksum = checksum,
        StorageName = storageName,
    };
}
