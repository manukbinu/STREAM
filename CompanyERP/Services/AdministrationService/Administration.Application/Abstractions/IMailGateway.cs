using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>One file that goes with an email.</summary>
public sealed record OutgoingAttachment(string FileName, string ContentType, byte[] Content);

/// <summary>
/// One email to a supplier, from the organization's mailbox. <paramref name="SenderUserId"/> is the person who sends it. <paramref name="RequestId"/> makes asking twice harmless: the mail service remembers
/// it, and never sends the same request twice, whoever asks. What it says and who it goes to are the supplier's and the company's business: they never reach a log through the record being written as text.
/// </summary>
public sealed record OutgoingMail(
    long SenderUserId,
    string RequestId,
    string To,
    IReadOnlyList<string> Cc,
    string Subject,
    string Body,
    IReadOnlyList<OutgoingAttachment> Attachments)
{
    public override string ToString() => $"{nameof(OutgoingMail)} {RequestId}";
}

/// <summary>
/// Sends an email from the organization's mailbox (docs/adr/0066), which Identity knows and signs in to. A failure to send is a failed result, never an exception: its words are the mail service's own, with
/// every address taken out. A request that was already accepted is a success, so that sending again after not hearing back is safe. Not every failure says that nothing went:
/// <see cref="MailFailures.MayHaveGone"/>.
/// </summary>
public interface IMailGateway
{
    Task<Result<Unit>> SendAsync(OutgoingMail mail, CancellationToken cancellationToken);
}

public static class MailFailures
{
    /// <summary>
    /// Whether it is not known what became of the mail: the same one is on its way right now, or the answer was lost. It is then neither sent nor failed, so what it is about stays as it is while it is on its
    /// way: nothing in it is changed, and asking again later finds out, and sends nothing twice.
    /// </summary>
    public static bool MayHaveGone(this Error failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return failure.Code is MailErrorCodes.InProgress or MailErrorCodes.NoAnswer;
    }
}

/// <summary>
/// The organization's mailbox, which enquiries go out from and suppliers answer to (docs/adr/0066). Identity holds what signs in to it; this service only asks. A failure is a failed result with words a
/// person can act on, and no address in them.
/// </summary>
public interface IMailboxGateway
{
    /// <summary>Which mailbox it is, and whether it can be sent from and read now.</summary>
    Task<Result<OrganizationMailbox>> DescribeAsync(CancellationToken cancellationToken);

    /// <summary>What has come to it, and gone from it, since a moment: only the mails that may belong to an RFQ. Nothing in the mailbox is changed.</summary>
    Task<Result<ReadMailboxResponse>> ReadAsync(ReadMailboxRequest request, CancellationToken cancellationToken);

    /// <summary>The bytes of one file of one mail, named by the ids they were handed on with. A file or a mail that has gone since is a failure with the code <see cref="MailErrorCodes.MessageGone"/>.</summary>
    Task<Result<byte[]>> ReadAttachmentAsync(string messageId, string attachmentId, CancellationToken cancellationToken);
}

/// <summary>Whether, and how often, this installation reads what suppliers answer (docs/configuration.md, <c>SupplierReplies</c>).</summary>
public interface ISupplierReplySettings
{
    /// <summary>
    /// Off where the mailbox is another installation's to read: two that read the same mailbox would each file what is the other's.
    /// </summary>
    bool IsEnabled { get; }
}
