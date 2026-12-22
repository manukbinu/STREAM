namespace CompanyERP.Contracts.Mail;

/// <summary>One file that goes with an email. Its bytes travel as base64 text: the internal port speaks JSON.</summary>
public sealed record MailAttachmentPayload(string FileName, string ContentType, string ContentBase64);

/// <summary>
/// One email to be sent as a person, with their own mail account, or from the organization's mailbox (<c>POST /internal/v1/mail/send</c> on Identity). The sender is named by id: it is the signed-in person of
/// the service that asks, which Identity believes because the internal port is loopback and needs the services' key. <see cref="RequestId"/> makes a repeat harmless: the same id never sends twice.
/// </summary>
/// <param name="Cc">Further recipients that are seen by all, if any.</param>
/// <param name="AsOrganization">
/// It goes out from the organization's mailbox (the Mail Configuration screen), which keeps a copy, and not from the person's own account (docs/adr/0066). The person is still named, as who sent it. The request
/// id is then unique whoever asks: a mail of the organization that one person began is not sent again by another.
/// </param>
public sealed record SendMailRequest(
    long SenderUserId,
    string RequestId,
    string To,
    IReadOnlyList<string>? Cc,
    string Subject,
    string Body,
    IReadOnlyList<MailAttachmentPayload>? Attachments,
    bool AsOrganization = false)
{
    // What the message says and who it goes to never reach a log through the record being written as text.
    public override string ToString() => $"{nameof(SendMailRequest)} {RequestId}";
}

/// <summary>What the request came to: <see cref="MailOutcomes"/>.</summary>
public sealed record SendMailResponse(string Outcome);

public static class MailOutcomes
{
    /// <summary>The mail service accepted the message now.</summary>
    public const string Sent = "sent";

    /// <summary>An earlier request with the same id had already been accepted, so nothing was sent again.</summary>
    public const string AlreadySent = "already_sent";
}

/// <summary>The stable codes the send answers with when it did not send.</summary>
public static class MailErrorCodes
{
    /// <summary>The sender has not set up their own mail, has not confirmed the address, or has not given the password the server needs.</summary>
    public const string SenderNotConfigured = "mail.sender_not_configured";

    /// <summary>The organization has no mail service set up for the system to send through.</summary>
    public const string NotConfigured = "mail.not_configured";

    /// <summary>The organization's mailbox cannot be read the way it is set up: only a Microsoft 365 mailbox can.</summary>
    public const string CannotBeRead = "mail.cannot_be_read";

    /// <summary>The mail service did not let the mailbox be read, or could not be reached. The words hold no address.</summary>
    public const string ReadFailed = "mail.read_failed";

    /// <summary>The mail, or the file, is no longer where it was: somebody moved or deleted it meanwhile.</summary>
    public const string MessageGone = "mail.message_gone";

    /// <summary>The mail service refused the message or could not be reached. The words hold no address.</summary>
    public const string DeliveryFailed = "mail.delivery_failed";

    /// <summary>The same request is being sent right now; ask again in a moment.</summary>
    public const string InProgress = "mail.in_progress";

    /// <summary>
    /// Whoever asked for the mail to be sent did not hear what came of it: the answer was lost, or did not come in time. It may have gone. Asking again with the same request id says so, and sends nothing twice.
    /// </summary>
    public const string NoAnswer = "mail.no_answer";
}

/// <summary>What a message may hold, one rule for the person's own screens and for the services that send for them.</summary>
public static class MailLimits
{
    /// <summary>What a person may write (300 characters) and the reference that is put after it when it goes to a supplier.</summary>
    public const int MaxSubject = 300 + MailReferences.MaxLength;

    public const int MaxBody = 20_000;

    public const int MaxRecipients = 10;

    public const int MaxAttachments = 6;

    /// <summary>
    /// All the attachments of one message together, as raw bytes. Microsoft Graph takes a message of a few megabytes as JSON, so this is what both ways of sending can carry; the files that are sent
    /// (the enquiry sheets) are a few hundred kilobytes.
    /// </summary>
    public const int MaxAttachmentBytes = 2_500_000;
}
