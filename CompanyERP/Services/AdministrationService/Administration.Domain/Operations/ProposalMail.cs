using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Which way a mail of a proposal went.</summary>
public enum ProposalMailDirection
{
    /// <summary>The customer wrote it.</summary>
    Received = 0,

    /// <summary>The company wrote it: the application, or a person by hand.</summary>
    Sent = 1,
}

/// <summary>A mail as it is about to be kept.</summary>
/// <param name="MessageId">The id the mail systems know it by, which every mail has once; null for one the application sent, until its copy in the mailbox is read.</param>
/// <param name="SenderIsUnknown">It came from an address that is not known as the customer's.</param>
/// <param name="SenderCheckFailed">The mail service could not confirm that it is from the address it names.</param>
public sealed record ProposalMailContent(
    ProposalMailDirection Direction,
    string? MessageId,
    DateTimeOffset At,
    string? SenderName,
    string? SenderAddress,
    string? Subject,
    string? Text,
    bool SenderIsUnknown = false,
    bool SenderCheckFailed = false,
    IReadOnlyList<ProposalNote>? Notes = null);

/// <summary>
/// One mail of a proposal, received or sent, kept as plain text with the version it belongs to. It is never written to the activity log and is read only through its proposal, by someone who holds the right to
/// proposals. Its files are <see cref="ProposalFile"/>. Nothing about it ever changes, except that a mail the application sent is given its message id when its copy is read.
/// </summary>
[NotAudited]
public sealed class ProposalMail : CompanyEntity
{
    public const int MaxMessageId = SupplierQuotationMail.MaxMessageId;
    public const int MaxSenderName = SupplierQuotationMail.MaxSenderName;
    public const int MaxSenderAddress = SupplierQuotationMail.MaxSenderAddress;
    public const int MaxSubject = SupplierQuotationMail.MaxSubject;

    /// <summary>The most of a mail's text that is kept. A longer one is cut, and says so.</summary>
    public const int MaxText = SupplierQuotationMail.MaxText;

    private ProposalMail()
    {
    }

    public long ProposalId { get; private set; }

    /// <summary>The version it belongs to.</summary>
    public long RevisionId { get; private set; }

    public ProposalMailDirection Direction { get; private set; }

    public string? MessageId { get; private set; }

    /// <summary>When it was received, or sent.</summary>
    public DateTimeOffset At { get; private set; }

    public string? SenderName { get; private set; }

    public string? SenderAddress { get; private set; }

    public string Subject { get; private set; } = string.Empty;

    public string Text { get; private set; } = string.Empty;

    /// <summary>Whether the mail said more than is kept.</summary>
    public bool TextIsCut { get; private set; }

    public bool SenderIsUnknown { get; private set; }

    public bool SenderCheckFailed { get; private set; }

    /// <summary>What was pointed out when it was filed, as a JSON list of <see cref="ProposalNote"/>.</summary>
    public string NotesJson { get; private set; } = "[]";

    public static ProposalMail Create(ProposalRevision revision, ProposalMailContent content)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(content);
        var text = (content.Text ?? string.Empty).ReplaceLineEndings("\n").Replace("\0", string.Empty, StringComparison.Ordinal).Trim();
        return new ProposalMail
        {
            ProposalId = revision.ProposalId,
            RevisionId = revision.Id,
            Direction = content.Direction,
            MessageId = content.MessageId,
            At = content.At,
            SenderName = Cut(OrgText.Clean(content.SenderName), MaxSenderName),
            SenderAddress = Cut(OrgText.Clean(content.SenderAddress), MaxSenderAddress),
            Subject = Cut(OrgText.CleanRequired(content.Subject), MaxSubject)!,
            Text = Cut(text, MaxText)!,
            TextIsCut = text.Length > MaxText,
            SenderIsUnknown = content.SenderIsUnknown,
            SenderCheckFailed = content.SenderCheckFailed,
            NotesJson = ProposalNotes.Write(content.Notes ?? []),
        };
    }

    public IReadOnlyList<ProposalNote> Notes() => ProposalNotes.Read(NotesJson);

    /// <summary>The copy of a mail the application sent was found in the mailbox: from now on it is known by its message id, so that the copy is not kept as a mail of its own.</summary>
    public void Pair(string messageId, DateTimeOffset at)
    {
        MessageId = messageId;
        At = at;
    }

    /// <summary>Text cut to a length, never in the middle of a character that takes two.</summary>
    private static string? Cut(string? text, int max)
    {
        if (text is null || text.Length <= max)
        {
            return text;
        }

        return text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];
    }
}
