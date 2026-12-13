using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where one supplier's enquiry stands.</summary>
public enum RfqEnquiryStatus
{
    /// <summary>Planned, and not sent. It can still be changed.</summary>
    NotSent = 0,

    /// <summary>On its way: the mail service has been asked and has not answered. It cannot be changed, and cannot be sent a second time while it is on its way.</summary>
    Sending = 1,

    /// <summary>The mail service accepted it. It is what it is: it cannot be changed or sent again.</summary>
    Sent = 2,

    /// <summary>The mail service refused it, or could not be reached; <see cref="RfqEnquiry.LastError"/> says why. It can be changed and sent again.</summary>
    Failed = 3,
}

/// <summary>
/// The request for quotation that goes to one supplier: which of the RFQ's lines the supplier is asked about, the words of its email if they differ from the ones the RFQ gives every supplier, and
/// what became of it. An RFQ has at most one for each supplier. A supplier is known here only by its id and its code: the supplier's name, email address and telephone number are read when the
/// mail is made and are never kept, shown or logged here (docs/adr/0049). Changes are logged as changes of the RFQ, and the sending is a named activity of it.
/// </summary>
[NotAudited]
public sealed class RfqEnquiry : CompanyEntity
{
    public const int MaxSubject = Rfq.MaxEnquirySubject;
    public const int MaxBody = Rfq.MaxEnquiryBody;
    public const int MaxError = 300;

    private RfqEnquiry()
    {
    }

    public long RfqId { get; private set; }

    public long SupplierId { get; private set; }

    /// <summary>This supplier's own subject, or null to use the RFQ's.</summary>
    public string? Subject { get; private set; }

    /// <summary>This supplier's own message, or null to use the RFQ's.</summary>
    public string? Body { get; private set; }

    public RfqEnquiryStatus Status { get; private set; } = RfqEnquiryStatus.NotSent;

    public DateTimeOffset? SentAt { get; private set; }

    public long? SentBy { get; private set; }

    /// <summary>Who sent it, by name, as they were called then.</summary>
    public string? SentByName { get; private set; }

    /// <summary>How many times the mail service has been asked.</summary>
    public int Attempts { get; private set; }

    /// <summary>Why the last attempt failed, in words that hold no address.</summary>
    public string? LastError { get; private set; }

    /// <summary>On its way or sent: no longer the person's to change.</summary>
    public bool IsLocked => Status is RfqEnquiryStatus.Sending or RfqEnquiryStatus.Sent;

    /// <summary>The id the mail is sent under, so that asking twice sends once (Identity remembers it). It never changes, so it cannot be mistaken for another mail.</summary>
    public string RequestId => $"rfq-enquiry-{Id}";

    public static RfqEnquiry Create(Rfq rfq, long supplierId) => new() { RfqId = rfq.Id, SupplierId = supplierId };

    /// <summary>Gives this supplier its own words, or (null) takes them back. Only while the enquiry is not on its way or sent.</summary>
    public Result SetText(string? subject, string? body)
    {
        if (IsLocked)
        {
            return Result.Failure(RfqEnquiryErrors.Locked);
        }

        Subject = OrgText.Clean(subject);
        Body = string.IsNullOrWhiteSpace(body) ? null : body.ReplaceLineEndings("\n").Trim();
        return Result.Success();
    }

    /// <summary>The mail service is about to be asked. A sent enquiry is never asked again; one that was on its way is asked again (the request id keeps it from being sent twice).</summary>
    public Result BeginSend()
    {
        if (Status == RfqEnquiryStatus.Sent)
        {
            return Result.Failure(RfqEnquiryErrors.AlreadySent);
        }

        Status = RfqEnquiryStatus.Sending;
        Attempts++;
        LastError = null;
        return Result.Success();
    }

    public void MarkSent(StatusChange by)
    {
        Status = RfqEnquiryStatus.Sent;
        SentAt = by.At;
        SentBy = by.By;
        SentByName = by.ByName;
        LastError = null;
    }

    public void MarkFailed(string reason)
    {
        Status = RfqEnquiryStatus.Failed;
        var words = OrgText.CleanRequired(reason);
        LastError = words.Length <= MaxError ? words : words[..MaxError];
    }
}

/// <summary>One of the RFQ's lines that a supplier is asked about.</summary>
[NotAudited]
public sealed class RfqEnquiryLine : CompanyEntity
{
    private RfqEnquiryLine()
    {
    }

    public long EnquiryId { get; private set; }

    public long RfqLineId { get; private set; }

    public static RfqEnquiryLine Create(RfqEnquiry enquiry, long rfqLineId) => new() { EnquiryId = enquiry.Id, RfqLineId = rfqLineId };
}

/// <summary>
/// One of the files that went with an enquiry (its sheet in Excel and in PDF), kept exactly as they were sent, in the private files folder under a random name. Read only through the enquiry's RFQ,
/// by someone who may see it.
/// </summary>
[NotAudited]
public sealed class RfqEnquiryFile : CompanyEntity
{
    public const int MaxFileName = DocumentFileNames.MaxLength;
    public const int MaxContentType = 100;

    private RfqEnquiryFile()
    {
    }

    public long EnquiryId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the bytes, in hexadecimal.</summary>
    public string Checksum { get; private set; } = string.Empty;

    public string StorageName { get; private set; } = string.Empty;

    public static RfqEnquiryFile Create(RfqEnquiry enquiry, string fileName, string contentType, long sizeBytes, string checksum, string storageName) => new()
    {
        EnquiryId = enquiry.Id,
        FileName = fileName,
        ContentType = contentType,
        SizeBytes = sizeBytes,
        Checksum = checksum,
        StorageName = storageName,
    };
}

public static class RfqEnquiryErrors
{
    public static readonly Error Locked = Error.Conflict("rfq_enquiry.locked", "This enquiry has been sent or is being sent, so it cannot be changed.");

    public static readonly Error AlreadySent = Error.Conflict("rfq_enquiry.already_sent", "This enquiry has already been sent.");
}
