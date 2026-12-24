using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>
/// Decides what of the organization's mailbox is anybody else's business (docs/adr/0066). The mailbox also gets mail that has nothing to do with an RFQ: only a mail that may belong to one, or to the proposal
/// its customer was sent (docs/adr/0071), is handed on, and the others are not described, counted or logged anywhere. It also says what kind of mail it is, from what the mail says about itself.
/// </summary>
public static class MailboxJudge
{
    // The words mail programs put before the subject of a reply nobody wrote. Compared at the start of the subject only: a person may well write about being out of the office.
    private static readonly string[] AutomaticSubjects =
    [
        "automatic reply", "auto reply", "auto-reply", "autoreply", "out of office", "out-of-office", "out of the office", "ooo:", "auto:", "automatische antwort", "abwesenheit", "réponse automatique",
        "risposta automatica", "respuesta automática", "resposta automática", "automatisch antwoord", "otomatik yanıt", "رد تلقائي",
    ];

    // How the notice of a mail that could not be delivered is called, by the mail servers that are met most.
    private static readonly string[] FailureSubjects =
    [
        "undeliver", "delivery status notification (failure)", "delivery status notification", "delivery failure", "delivery has failed", "delivery failed", "mail delivery fail", "returned mail", "failure notice",
        "could not be delivered", "couldn't be delivered", "not delivered", "non-delivery", "message not deliver", "unzustellbar", "nicht zustellbar", "non recapitabile", "mancato recapito", "no se puede entregar",
        "impossible de remettre", "non remis",
    ];

    // A mail server that is still trying, or that says the mail has arrived or was read, reports no failure.
    private static readonly string[] OtherReports =
    [
        "delayed", "delivery delayed", "delivery status notification (delay)", "delivery status notification (success)", "delivered:", "relayed:", "expanded:", "read:", "not read:",
        "warning: could not send message for past", "warning: message", "verzögert",
    ];

    /// <summary>The mail as it is handed on; null when it is no business of the one who asks.</summary>
    /// <param name="address">The organization's mailbox.</param>
    public static MailboxMessage? Judge(MailboxItem item, string address)
    {
        ArgumentNullException.ThrowIfNull(item);

        // What was sent lies in its own folder. A copy that somebody has moved from there is known by its head: a mail that never travelled says nothing about how it came.
        var fromItself = Same(item.FromAddress, address);
        var isOwn = item.Entry.IsSent || (fromItself && !item.Headers.Any(header => Named(header, "Received")));

        // It names this mailbox as its sender, and came from outside: a copy the mailbox sent to itself, whose other copy lies among what was sent; or somebody else's, under a borrowed name.
        if (fromItself && !isOwn)
        {
            return null;
        }

        if (!NamesOurs(item) && (isOwn || !item.Attachments.Any(IsWorkbook)))
        {
            return null;
        }

        var failure = !isOwn && IsDeliveryFailure(item);
        return new MailboxMessage(
            item.Entry.Id,
            item.Entry.MessageId,
            isOwn,
            item.Entry.At,
            item.FromName,
            item.FromAddress,
            item.Recipients,
            item.Subject,
            item.Text,
            item.TextIsCut,
            [.. item.Attachments.Take(MailboxLimits.MaxAttachments).Select(file => new MailboxAttachment(file.Id, file.Name, file.ContentType, file.Size, file.IsInline, file.Kind))],
            !isOwn && !failure && IsAutomatic(item),
            failure,
            !isOwn && SenderCheckFailed(item),
            item.Entry.IsJunk);
    }

    /// <summary>It carries a reference the application gave, or the number of an RFQ or of a proposal: in its subject, in its text, or in the name of a file.</summary>
    private static bool NamesOurs(MailboxItem item) =>
        Names(item.Subject) || Names(item.Text) || item.Attachments.Any(file => Names(file.Name));

    private static bool Names(string? text) => MailReferences.Find(text).Count > 0 || MailReferences.FindRfqNumbers(text).Count > 0 || MailReferences.FindProposalNumbers(text).Count > 0;

    /// <summary>
    /// An Excel file may be our own sheet, filled in and sent back in a mail that says nothing else: only what is in the file can tell. Some mail programs mark every file as shown within the text, so that
    /// says nothing about a workbook.
    /// </summary>
    private static bool IsWorkbook(MailboxItemAttachment file) =>
        file.Kind == MailboxAttachmentKinds.File
        && (file.Name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
            || file.Name.EndsWith(".xls", StringComparison.OrdinalIgnoreCase)
            || (file.ContentType is { } type && (type.Contains("spreadsheetml", StringComparison.OrdinalIgnoreCase) || type.Contains("ms-excel", StringComparison.OrdinalIgnoreCase))));

    /// <summary>
    /// Whether no person wrote it. A mail system says so in the head of the mail (RFC 3834), and Exchange's out-of-office replies do; the subject is for those that do not. The head that asks others not to
    /// reply automatically (<c>X-Auto-Response-Suppress</c>) is on many mails that people wrote, so it says nothing here.
    /// </summary>
    private static bool IsAutomatic(MailboxItem item) =>
        IsMailSystem(item.FromAddress)
        || item.Headers.Any(header =>
            (Named(header, "Auto-Submitted") && !header.Value.Trim().StartsWith("no", StringComparison.OrdinalIgnoreCase))
            || Named(header, "X-Autoreply")
            || Named(header, "X-Autorespond")
            || (Named(header, "Precedence") && header.Value.Trim().StartsWith("auto", StringComparison.OrdinalIgnoreCase))
            || IsReport(header))
        || StartsWithOneOf(item.Subject, AutomaticSubjects)
        || StartsWithOneOf(item.Subject, OtherReports);

    /// <summary>
    /// Whether it is the notice of a mail server that a mail could not be delivered. The servers do not agree on how to say so, and Exchange does not always put it into the head of its own notices, so
    /// there are several signs, each enough: its own mark; a report of a delivery; or a subject that says so from an address no person writes from.
    /// </summary>
    private static bool IsDeliveryFailure(MailboxItem item)
    {
        if (StartsWithOneOf(item.Subject, OtherReports))
        {
            return false;
        }

        if (item.Headers.Any(header => Named(header, "X-MS-Exchange-Message-Is-Ndr") || Named(header, "X-Failed-Recipients")))
        {
            return true;
        }

        if (item.Headers.Any(header => IsReport(header) && header.Value.Contains("delivery-status", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return IsMailSystem(item.FromAddress) && FailureSubjects.Any(words => item.Subject.Contains(words, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What mail systems send each other about a mail: that it arrived, that it did not, that it was read.</summary>
    private static bool IsReport(MailHeader header) => Named(header, "Content-Type") && header.Value.Contains("multipart/report", StringComparison.OrdinalIgnoreCase);

    private static bool IsMailSystem(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return true;
        }

        var name = address.Trim().Split('@')[0];
        return name.Equals("postmaster", StringComparison.OrdinalIgnoreCase)
            || name.Replace("-", string.Empty, StringComparison.Ordinal).Equals("mailerdaemon", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("MicrosoftExchange", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The mail service writes what came of its checks into the head of the mail. A check that failed is said there in so many words; one that was not possible is no failure.</summary>
    private static bool SenderCheckFailed(MailboxItem item) =>
        item.Headers.Any(header =>
            Named(header, "Authentication-Results")
            && (header.Value.Contains("dmarc=fail", StringComparison.OrdinalIgnoreCase) || header.Value.Contains("compauth=fail", StringComparison.OrdinalIgnoreCase)));

    private static bool StartsWithOneOf(string subject, string[] words)
    {
        var start = subject.TrimStart();
        return words.Any(word => start.StartsWith(word, StringComparison.OrdinalIgnoreCase));
    }

    private static bool Named(MailHeader header, string name) => string.Equals(header.Name, name, StringComparison.OrdinalIgnoreCase);

    private static bool Same(string? one, string? other) => string.Equals(one?.Trim(), other?.Trim(), StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(one);
}
