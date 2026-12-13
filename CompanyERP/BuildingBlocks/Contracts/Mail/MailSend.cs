namespace CompanyERP.Contracts.Mail;

/// <summary>One file that goes with an email. Its bytes travel as base64 text: the internal port speaks JSON.</summary>
public sealed record MailAttachmentPayload(string FileName, string ContentType, string ContentBase64);

/// <summary>
/// One email to be sent as a person, with their own mail account (<c>POST /internal/v1/mail/send</c> on Identity). The sender is named by id: it is the signed-in person of the service that asks, which Identity
/// believes because the internal port is loopback and needs the services' key. <see cref="RequestId"/> makes a repeat harmless: the same id never sends twice.
/// </summary>
/// <param name="Cc">Further recipients that are seen by all, if any.</param>
public sealed record SendMailRequest(
    long SenderUserId,
    string RequestId,
    string To,
    IReadOnlyList<string>? Cc,
    string Subject,
    string Body,
    IReadOnlyList<MailAttachmentPayload>? Attachments)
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

    /// <summary>The mail service refused the message or could not be reached. The words hold no address.</summary>
    public const string DeliveryFailed = "mail.delivery_failed";

    /// <summary>The same request is being sent right now; ask again in a moment.</summary>
    public const string InProgress = "mail.in_progress";
}

/// <summary>What a message may hold, one rule for the person's own screens and for the services that send for them.</summary>
public static class MailLimits
{
    public const int MaxSubject = 300;

    public const int MaxBody = 20_000;

    public const int MaxRecipients = 10;

    public const int MaxAttachments = 6;

    /// <summary>
    /// All the attachments of one message together, as raw bytes. Microsoft Graph takes a message of a few megabytes as JSON, so this is what both ways of sending can carry; the files that are sent
    /// (the enquiry sheets) are a few hundred kilobytes.
    /// </summary>
    public const int MaxAttachmentBytes = 2_500_000;
}
