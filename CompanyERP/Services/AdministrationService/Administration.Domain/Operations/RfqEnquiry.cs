using System.Globalization;
using System.Linq.Expressions;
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

    /// <summary>The mail service refused it, or could not be reached; <see cref="RfqEnquiry.LastError"/> says why. It can be sent again, and changed before that unless an earlier mail of it had gone.</summary>
    Failed = 3,
}

/// <summary>
/// The request for quotation that goes to one supplier: which of the RFQ's lines the supplier is asked about, the words of its email if they differ from the ones the RFQ gives every supplier, and
/// what became of it. An RFQ has at most one for each supplier. A supplier is known here only by its id: its name is read where it is shown (docs/adr/0068), and its email address when the mail is made, and
/// neither is kept here (docs/adr/0049). Changes are logged as changes of the RFQ, and the sending is a named activity of it.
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

    /// <summary>Why the last attempt failed, or that the mail came back, in words that hold no address.</summary>
    public string? LastError { get; private set; }

    /// <summary>When the mail came back: it could not be delivered to at least one of the supplier's addresses. Null while that is not so.</summary>
    public DateTimeOffset? DeliveryFailedAt { get; private set; }

    /// <summary>When a mail of this enquiry last came back, by the mailbox's own clock. It stays when it is sent again: a notice that is not newer than this one has been dealt with.</summary>
    public DateTimeOffset? ReturnedAt { get; private set; }

    /// <summary>How many times it was sent again after it could not be delivered. Each is a mail of its own.</summary>
    public int Resends { get; private set; }

    /// <summary>
    /// On its way or sent: no longer the person's to change, and what the supplier was asked. One that came back is sent again as it is, and stays what the supplier was asked if that does not succeed: the mail
    /// can have reached another of its addresses.
    /// </summary>
    public bool IsLocked => Status is RfqEnquiryStatus.Sending or RfqEnquiryStatus.Sent || Resends > 0;

    /// <summary>The same rule as <see cref="IsLocked"/>, for a question to the database: the enquiries that went to their supplier, or are on their way.</summary>
    public static readonly Expression<Func<RfqEnquiry, bool>> HasLeft = enquiry => enquiry.Status == RfqEnquiryStatus.Sending || enquiry.Status == RfqEnquiryStatus.Sent || enquiry.Resends > 0;

    /// <summary>Sent, and not come back: there is nothing to send.</summary>
    public bool IsDone => Status == RfqEnquiryStatus.Sent && DeliveryFailedAt is null;

    /// <summary>
    /// The id the mail is sent under, so that asking twice sends once (Identity remembers it). It changes only when the mail is sent again after it could not be delivered, which makes it another mail.
    /// </summary>
    public string RequestId => Resends == 0
        ? string.Create(CultureInfo.InvariantCulture, $"rfq-enquiry-{Id}")
        : string.Create(CultureInfo.InvariantCulture, $"rfq-enquiry-{Id}-{Resends}");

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

    /// <summary>
    /// The mail service is about to be asked. A sent enquiry is never asked again, unless it could not be delivered; one that was on its way is asked again (the request id keeps it from being sent twice).
    /// </summary>
    public Result BeginSend()
    {
        if (IsDone)
        {
            return Result.Failure(RfqEnquiryErrors.AlreadySent);
        }

        if (DeliveryFailedAt is not null)
        {
            Resends++;
            DeliveryFailedAt = null;
        }

        Status = RfqEnquiryStatus.Sending;
        SentAt = null;
        Attempts++;
        LastError = null;
        return Result.Success();
    }

    /// <summary>The mail came back. Only what was sent can come back.</summary>
    /// <returns>Whether anything changed: a second notice for the same mail says nothing new.</returns>
    public bool MarkUndelivered(DateTimeOffset at)
    {
        if (ReturnedAt is { } dealtWith && at <= dealtWith)
        {
            return false;
        }

        ReturnedAt = at;
        if (!IsDone)
        {
            return false;
        }

        DeliveryFailedAt = at;
        LastError = EnquiryTexts.CameBack;
        return true;
    }

    /// <summary>The mail service accepted it. The words it went with are kept from now on: what every supplier is told can still change for the ones that are asked later.</summary>
    public void MarkSent(StatusChange by, string subject, string body)
    {
        Subject = OrgText.CleanRequired(subject);
        Body = body.ReplaceLineEndings("\n").Trim();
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
