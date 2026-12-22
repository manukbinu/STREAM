namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>Reads a mailbox (docs/adr/0066). Nothing in it is ever changed: nothing is marked as read, moved or deleted.</summary>
public interface IMailboxReader
{
    /// <summary>Signs in. What it gives is good for one reading.</summary>
    /// <exception cref="MailboxReadException">The mail service refuses, or cannot be reached.</exception>
    Task<IMailboxSession> OpenAsync(MailRoute route, CancellationToken cancellationToken);
}

/// <summary>A mailbox that has been signed in to. Every member throws <see cref="MailboxReadException"/> when the mail service refuses or cannot be reached.</summary>
public interface IMailboxSession
{
    /// <summary>
    /// The mails that were received, or sent, from a moment on, the oldest first: at most <paramref name="max"/> of those that <paramref name="skip"/> does not know. Every folder is looked in, the junk
    /// folder included.
    /// </summary>
    Task<MailboxListing> ListAsync(DateTimeOffset since, Func<string, bool> skip, int max, CancellationToken cancellationToken);

    /// <summary>One mail as a whole; null when it is no longer there.</summary>
    Task<MailboxItem?> ReadAsync(MailboxEntry entry, CancellationToken cancellationToken);

    /// <summary>The bytes of a file of a mail; null when it is no longer there, or is not a file, or is larger than <paramref name="limit"/>.</summary>
    Task<byte[]?> ReadAttachmentAsync(string messageId, string attachmentId, int limit, CancellationToken cancellationToken);
}

/// <summary>What was found, and whether there is more after it.</summary>
public sealed record MailboxListing(IReadOnlyList<MailboxEntry> Entries, bool HasMore);

/// <summary>A mail that has been found and not opened.</summary>
/// <param name="Id">What the mail service knows it by.</param>
/// <param name="MessageId">What every mail system knows it by.</param>
/// <param name="IsSent">It lies in the folder of what was sent from this mailbox.</param>
/// <param name="IsJunk">It lies in the junk folder.</param>
public sealed record MailboxEntry(string Id, string MessageId, DateTimeOffset At, bool IsSent, bool IsJunk);

/// <summary>One line of the head of a mail.</summary>
public sealed record MailHeader(string Name, string Value);

/// <summary>A file, a mail or a link that hangs on a mail; <paramref name="Kind"/> is one of <see cref="Contracts.Mail.MailboxAttachmentKinds"/>.</summary>
public sealed record MailboxItemAttachment(string Id, string Name, string? ContentType, long Size, bool IsInline, string Kind);

/// <summary>One mail as the mail service has it, as plain text. It is judged by <see cref="Mail.MailboxJudge"/> before anything of it is handed on.</summary>
/// <param name="Headers">The head of the mail, as it came. What this mailbox sent itself has none.</param>
public sealed record MailboxItem(
    MailboxEntry Entry,
    string? FromName,
    string? FromAddress,
    IReadOnlyList<string> Recipients,
    string Subject,
    string Text,
    bool TextIsCut,
    IReadOnlyList<MailHeader> Headers,
    IReadOnlyList<MailboxItemAttachment> Attachments)
{
    // What a mail says never reaches a log through the record being written as text.
    public override string ToString() => nameof(MailboxItem);
}

/// <summary>The mailbox could not be read. The message is safe to show to an administrator: it holds no secret.</summary>
public sealed class MailboxReadException : Exception
{
    /// <summary>
    /// The mailbox as a whole cannot be read now: the mail service refuses the application, wants to be left alone, or cannot be reached. When it is false, it may just as well be the one mail that was asked for.
    /// </summary>
    public bool IsGeneral { get; init; }

    public MailboxReadException()
    {
    }

    public MailboxReadException(string message)
        : base(message)
    {
    }

    public MailboxReadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
