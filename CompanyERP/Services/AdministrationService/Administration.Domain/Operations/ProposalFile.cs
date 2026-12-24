using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where a file of a proposal came from, and what it is for.</summary>
public enum ProposalFileKind
{
    /// <summary>It came with a mail.</summary>
    Mail = 0,

    /// <summary>A person put it in.</summary>
    Person = 1,

    /// <summary>The proposal as it was sent, as the application made it.</summary>
    Document = 2,

    /// <summary>The customer's order, which a person put in when the proposal was finalised.</summary>
    Order = 3,
}

/// <summary>
/// A file of a proposal, kept in the private files folder under a random name. One that a person puts in is uploaded first, belonging to nobody, and becomes a version's when that person says so. It is never
/// public: it is read only through its proposal, by someone who holds the right to proposals. What it is was decided by its bytes. Changes are logged as changes of the proposal, without the name of the file.
/// </summary>
[NotAudited]
public sealed class ProposalFile : CompanyEntity
{
    public const int MaxFileName = DocumentFileNames.MaxLength;
    public const int MaxContentType = 100;
    public const int ChecksumLength = 64;
    public const int StorageNameLength = 32;

    /// <summary>The most files a person can put in with one version.</summary>
    public const int MaxFilesOfAPerson = 20;

    private ProposalFile()
    {
    }

    /// <summary>The proposal it belongs to; null while it has only been uploaded.</summary>
    public long? ProposalId { get; private set; }

    /// <summary>The version it belongs to; null while it has only been uploaded.</summary>
    public long? RevisionId { get; private set; }

    /// <summary>The mail it came with, if it came with one.</summary>
    public long? MailId { get; private set; }

    public ProposalFileKind Kind { get; private set; }

    /// <summary>The name to give it when it is downloaded, already made safe.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>What its bytes show it to be, never what a mail or a browser said.</summary>
    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the bytes, in hexadecimal.</summary>
    public string Checksum { get; private set; } = string.Empty;

    public string StorageName { get; private set; } = string.Empty;

    /// <summary>A file a person uploads; it belongs to nobody yet.</summary>
    public static ProposalFile Upload(string fileName, string contentType, long sizeBytes, string checksum, string storageName) =>
        Make(ProposalFileKind.Person, fileName, contentType, sizeBytes, checksum, storageName);

    /// <summary>A file that came with a mail.</summary>
    public static ProposalFile OfMail(ProposalMail mail, string fileName, string contentType, long sizeBytes, string checksum, string storageName)
    {
        ArgumentNullException.ThrowIfNull(mail);
        var file = Make(ProposalFileKind.Mail, fileName, contentType, sizeBytes, checksum, storageName);
        file.ProposalId = mail.ProposalId;
        file.RevisionId = mail.RevisionId;
        file.MailId = mail.Id;
        return file;
    }

    /// <summary>The document a version goes out with.</summary>
    public static ProposalFile DocumentOf(ProposalRevision revision, string fileName, string contentType, long sizeBytes, string checksum, string storageName)
    {
        ArgumentNullException.ThrowIfNull(revision);
        var file = Make(ProposalFileKind.Document, fileName, contentType, sizeBytes, checksum, storageName);
        file.AttachTo(revision);
        return file;
    }

    /// <summary>The file belongs to this version from now on.</summary>
    public void AttachTo(ProposalRevision revision)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ProposalId = revision.ProposalId;
        RevisionId = revision.Id;
    }

    /// <summary>The file is the customer's order.</summary>
    public void BecomeOrderOf(ProposalRevision revision)
    {
        AttachTo(revision);
        Kind = ProposalFileKind.Order;
    }

    /// <summary>The proposal was reopened, so what was taken for its order is a file like any other. It stays: somebody put it in.</summary>
    public void BecomeOrdinary() => Kind = ProposalFileKind.Person;

    private static ProposalFile Make(ProposalFileKind kind, string fileName, string contentType, long sizeBytes, string checksum, string storageName) => new()
    {
        Kind = kind,
        FileName = fileName,
        ContentType = contentType,
        SizeBytes = sizeBytes,
        Checksum = checksum,
        StorageName = storageName,
    };
}
