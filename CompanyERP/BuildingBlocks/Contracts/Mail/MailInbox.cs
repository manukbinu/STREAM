namespace CompanyERP.Contracts.Mail;

/// <summary>
/// The organization's own mailbox (docs/adr/0066), as another service may know it (<c>GET /internal/v1/mail/organization</c>): the sender address of the Mail Configuration screen, which enquiries go out from and
/// replies come back to; whether mail can be sent from it and read in it now; and, when it cannot, why, in words a person can act on. Never a secret.
/// </summary>
public sealed record OrganizationMailbox(string? Address, string? Name, bool CanSend, MailProblem? SendProblem, bool CanBeRead, MailProblem? ReadProblem);

/// <summary>What is wrong, as a stable code, and in words that hold no address and no secret.</summary>
public sealed record MailProblem(string Code, string Message);

/// <summary>
/// Asks what has come to the organization's mailbox, and gone from it, since a moment (<c>POST /internal/v1/mail/organization/messages</c>). Identity looks at the mails one by one, the oldest first, and
/// hands on only those that may belong to an RFQ; what the others say never leaves it.
/// </summary>
/// <param name="Since">From this moment on, by the clock of the mail service.</param>
/// <param name="Skip">The message ids of mails that have been looked at already: they are passed over.</param>
/// <param name="Max">How many mails to look at, at most.</param>
public sealed record ReadMailboxRequest(DateTimeOffset Since, IReadOnlyList<string>? Skip, int Max);

/// <summary>What was found. Everything up to <paramref name="ReadUpTo"/> has been looked at; <paramref name="HasMore"/> says that there is more after it.</summary>
/// <param name="Address">The mailbox that was read.</param>
/// <param name="Messages">The mails that may belong to an RFQ, the oldest first.</param>
/// <param name="LookedAt">The message ids of every mail that was looked at now, handed on or not.</param>
/// <param name="Unreadable">Those among them that could not be opened, though the mailbox could be read: nobody knows what they are about. They are worth another try.</param>
/// <param name="ReadUpTo">When the last of them was received; null when there was nothing.</param>
public sealed record ReadMailboxResponse(
    string Address,
    IReadOnlyList<MailboxMessage> Messages,
    IReadOnlyList<string> LookedAt,
    IReadOnlyList<UnreadableMail> Unreadable,
    DateTimeOffset? ReadUpTo,
    bool HasMore)
{
    // What the mails say never reaches a log through the record being written as text.
    public override string ToString() => $"{nameof(ReadMailboxResponse)} ({Messages.Count})";
}

/// <summary>A mail that could not be opened: all that is known of it is that it is there, and since when.</summary>
/// <param name="IsSent">It lies among what was sent from the mailbox, so it is nobody's answer.</param>
public sealed record UnreadableMail(string MessageId, DateTimeOffset At, bool IsSent);

/// <summary>One mail of the organization's mailbox that may belong to an RFQ, as plain text.</summary>
/// <param name="Id">What the mail service knows it by: only for asking for its files.</param>
/// <param name="MessageId">What every mail system knows it by; it has one, wherever a copy of it lies.</param>
/// <param name="IsOwn">It was written from this very mailbox, by the application or by a person.</param>
/// <param name="At">When it was received, or sent if it is the mailbox's own.</param>
/// <param name="Recipients">The addresses it went to, those who got a copy included.</param>
/// <param name="TextIsCut">It said more than is handed on.</param>
/// <param name="IsAutomatic">No person wrote it: an out-of-office reply, a notification of some system.</param>
/// <param name="IsDeliveryFailure">It says that a mail which left this mailbox could not be delivered.</param>
/// <param name="SenderCheckFailed">The mail service could not confirm that it is from the address it names.</param>
/// <param name="IsJunk">The mail service took it for junk.</param>
public sealed record MailboxMessage(
    string Id,
    string MessageId,
    bool IsOwn,
    DateTimeOffset At,
    string? FromName,
    string? FromAddress,
    IReadOnlyList<string> Recipients,
    string Subject,
    string Text,
    bool TextIsCut,
    IReadOnlyList<MailboxAttachment> Attachments,
    bool IsAutomatic,
    bool IsDeliveryFailure,
    bool SenderCheckFailed,
    bool IsJunk)
{
    // What the mail says, and who wrote it, never reach a log through the record being written as text.
    public override string ToString() => nameof(MailboxMessage);
}

/// <summary>Something that hangs on a mail.</summary>
/// <param name="Kind">One of <see cref="MailboxAttachmentKinds"/>.</param>
/// <param name="IsInline">It is shown within the text: a logo, a signature.</param>
public sealed record MailboxAttachment(string Id, string Name, string? ContentType, long Size, bool IsInline, string Kind);

public static class MailboxAttachmentKinds
{
    public const string File = "file";

    /// <summary>Another mail.</summary>
    public const string Mail = "mail";

    /// <summary>Only a link to a file that is kept elsewhere.</summary>
    public const string Link = "link";
}

/// <summary>Asks for the bytes of one file of one mail (<c>POST /internal/v1/mail/organization/attachment</c>). The ids are the mail service's, too long and too strange for an address.</summary>
public sealed record MailboxAttachmentRequest(string MessageId, string AttachmentId);

/// <summary>How much of the mailbox is read at once.</summary>
public static class MailboxLimits
{
    /// <summary>The most mails one request looks at: each is opened, and the one who asks is waiting.</summary>
    public const int MaxAtOnce = 20;

    /// <summary>The most mails a request can name as looked at already.</summary>
    public const int MaxSkip = 5_000;

    /// <summary>The most of a mail's text that is read, a long exchange quoted below it included.</summary>
    public const int MaxText = 200_000;

    /// <summary>The largest file that is read: what a quotation keeps.</summary>
    public const int MaxAttachmentBytes = 10 * 1024 * 1024;

    /// <summary>The most files, pictures and links of one mail that are told of.</summary>
    public const int MaxAttachments = 100;
}
