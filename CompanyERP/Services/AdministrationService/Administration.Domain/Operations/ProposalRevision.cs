using System.Globalization;
using System.Linq.Expressions;
using System.Text.Json;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where one version stands on its way to the customer.</summary>
public enum ProposalSending
{
    /// <summary>It has not been sent.</summary>
    NotSent = 0,

    /// <summary>On its way: the mail service has been asked and has not answered.</summary>
    Sending = 1,

    /// <summary>The mail service accepted it.</summary>
    Sent = 2,

    /// <summary>The mail service refused it, or could not be reached; <see cref="ProposalRevision.LastError"/> says why. It can be sent again.</summary>
    Failed = 3,

    /// <summary>It was sent, and came back: it could not be delivered to at least one of the addresses. It can be sent again.</summary>
    Undelivered = 4,

    /// <summary>A person sent it some other way, and said how (<see cref="ProposalRevision.SentWay"/>).</summary>
    AnotherWay = 5,
}

/// <summary>What people decide in one version, beside the wording of its items and its terms.</summary>
/// <param name="ValidityDays">How many days it is valid, from the day it is sent.</param>
/// <param name="VatPercent">The VAT on top of the prices; null for no VAT line.</param>
/// <param name="ContactName">Whom it is for, at the customer.</param>
/// <param name="Recipient">The address the mail goes to.</param>
/// <param name="Cc">Who gets a copy.</param>
public sealed record ProposalContent(
    int? ValidityDays,
    decimal? VatPercent,
    string? PaymentTerms,
    string? DeliveryTerms,
    string? ContactName,
    string? Recipient,
    IReadOnlyList<string> Cc,
    string? Subject,
    string? Body)
{
    /// <summary>The part that is about the mail alone: it can still be put right when the mail came back.</summary>
    public bool HasSameMail(ProposalContent other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Recipient == other.Recipient && Cc.SequenceEqual(other.Cc, StringComparer.OrdinalIgnoreCase) && Subject == other.Subject && Body == other.Body;
    }

    /// <summary>The part that stands in the document.</summary>
    public bool HasSameDocument(ProposalContent other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return ValidityDays == other.ValidityDays && VatPercent == other.VatPercent && PaymentTerms == other.PaymentTerms && DeliveryTerms == other.DeliveryTerms && ContactName == other.ContactName;
    }
}

/// <summary>
/// One version of a proposal: the original (0), or a revision (1, 2 and so on) that was made because the customer asked for a change. It keeps what people decide, the mail it goes with and where that stands;
/// and from the moment it is sent, what it came to. While it has not been sent, its items and prices are read from the cost sheet of the same number. Changes are logged as changes of the proposal.
/// </summary>
[NotAudited]
public sealed class ProposalRevision : CompanyEntity
{
    public const int MaxValidityDays = 999;
    public const int MaxTermsLine = 500;
    public const int MaxContactName = 200;
    public const int MaxAddress = 254;
    public const int MaxSubject = Rfq.MaxEnquirySubject;
    public const int MaxBody = Rfq.MaxEnquiryBody;
    public const int MaxChangeNote = 2000;
    public const int MaxSentWay = 100;
    public const int MaxError = RfqEnquiry.MaxError;
    public const int MaxName = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private ProposalRevision()
    {
    }

    public long ProposalId { get; private set; }

    /// <summary>0 for the original, then 1, 2 and so on: the number of the versions of the comparison and the cost sheet it goes with.</summary>
    public int Number { get; private set; }

    /// <summary>What the customer asked for, in the company's own words; null for the original. The customer never reads it.</summary>
    public string? ChangeNote { get; private set; }

    public string MadeByName { get; private set; } = string.Empty;

    // ---- What people decide ----------------------------------------------------------------------------------------------------

    public int? ValidityDays { get; private set; }

    public decimal? VatPercent { get; private set; }

    public string? PaymentTerms { get; private set; }

    public string? DeliveryTerms { get; private set; }

    public string? ContactName { get; private set; }

    /// <summary>The items' own wording, as a JSON list of <see cref="ProposalItemWords"/>.</summary>
    public string WordsJson { get; private set; } = "[]";

    // ---- The mail --------------------------------------------------------------------------------------------------------------

    public string? Recipient { get; private set; }

    /// <summary>Who gets a copy, as a JSON list of addresses.</summary>
    public string CcJson { get; private set; } = "[]";

    /// <summary>The subject, without the reference that is added when it is sent.</summary>
    public string? Subject { get; private set; }

    public string? Body { get; private set; }

    public ProposalSending Sending { get; private set; } = ProposalSending.NotSent;

    /// <summary>How it was sent when it was not by mail from here: "SAP Ariba".</summary>
    public string? SentWay { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>Who sent it last. It stays when a mail that came back is on its way again.</summary>
    public long? SentBy { get; private set; }

    public string? SentByName { get; private set; }

    /// <summary>How many times the mail service has been asked.</summary>
    public int Attempts { get; private set; }

    /// <summary>How many times it was sent again after it could not be delivered. Each is a mail of its own.</summary>
    public int Resends { get; private set; }

    /// <summary>When a mail of this version last came back, by the mailbox's own clock. A notice that is not newer than this one has been dealt with.</summary>
    public DateTimeOffset? ReturnedAt { get; private set; }

    /// <summary>Why the last attempt failed, or that the mail came back, in words that hold no address.</summary>
    public string? LastError { get; private set; }

    // ---- As it was sent: all of it, or nothing ---------------------------------------------------------------------------------

    /// <summary>The day that stands on the document, in the company's own time.</summary>
    public DateOnly? DocumentDate { get; private set; }

    /// <summary>The last day it is valid; null when it does not say.</summary>
    public DateOnly? ValidUntil { get; private set; }

    public string? Currency { get; private set; }

    public int? ItemCount { get; private set; }

    public int? OfferedCount { get; private set; }

    /// <summary>What all items come to, without VAT.</summary>
    public decimal? Total { get; private set; }

    public decimal? VatAmount { get; private set; }

    public decimal? TotalWithVat { get; private set; }

    /// <summary>
    /// Whether it went to the customer, or may have: from then on what the document says stays. A mail that nobody can say about whether it left counts as one that did.
    /// </summary>
    public bool WasSent => Sending is ProposalSending.Sending or ProposalSending.Sent or ProposalSending.Undelivered or ProposalSending.AnotherWay || Resends > 0;

    /// <summary>The same rule as <see cref="WasSent"/>, for a question to the database.</summary>
    public static readonly Expression<Func<ProposalRevision, bool>> HasLeft = revision =>
        revision.Sending == ProposalSending.Sending
        || revision.Sending == ProposalSending.Sent
        || revision.Sending == ProposalSending.Undelivered
        || revision.Sending == ProposalSending.AnotherWay
        || revision.Resends > 0;

    /// <summary>Whether the mail service can be asked: it was not sent yet, or an attempt did not reach the customer, or it is not known whether it did.</summary>
    public bool CanBeSent => Sending is ProposalSending.NotSent or ProposalSending.Failed or ProposalSending.Undelivered or ProposalSending.Sending;

    /// <summary>Whether the address and the words of the mail can still be changed: before it is sent, and after it came back.</summary>
    public bool MailCanChange => Sending is ProposalSending.NotSent or ProposalSending.Failed or ProposalSending.Undelivered;

    /// <summary>The id the mail is sent under, so that asking twice sends once. A mail that is sent again after it could not be delivered is another mail.</summary>
    public string RequestId => Resends == 0
        ? string.Create(CultureInfo.InvariantCulture, $"proposal-revision-{Id}")
        : string.Create(CultureInfo.InvariantCulture, $"proposal-revision-{Id}-{Resends}");

    public static ProposalRevision FirstOf(Proposal proposal, ProposalContent content, string madeByName)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        var first = new ProposalRevision { ProposalId = proposal.Id, Number = proposal.LatestRevision, MadeByName = Cut(madeByName, MaxName)! };
        first.Change(content);
        return first;
    }

    /// <summary>The next version, which starts as a copy of the one before it, with a mail of its own.</summary>
    /// <param name="changeNote">What the customer asked for.</param>
    public static ProposalRevision NextOf(Proposal proposal, ProposalRevision before, string? changeNote, string subject, string body, string madeByName)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentNullException.ThrowIfNull(before);
        var next = new ProposalRevision
        {
            ProposalId = proposal.Id,
            Number = proposal.LatestRevision,
            ChangeNote = string.IsNullOrWhiteSpace(changeNote) ? null : Cut(changeNote.ReplaceLineEndings("\n").Trim(), MaxChangeNote),
            MadeByName = Cut(madeByName, MaxName)!,
            WordsJson = before.WordsJson,
        };
        next.Change(before.Content() with { Subject = subject, Body = body });
        return next;
    }

    public ProposalContent Content() => new(ValidityDays, VatPercent, PaymentTerms, DeliveryTerms, ContactName, Recipient, Cc(), Subject, Body);

    public IReadOnlyList<string> Cc() => JsonSerializer.Deserialize<List<string>>(CcJson, Json) ?? [];

    public IReadOnlyList<ProposalItemWords> Words() => JsonSerializer.Deserialize<List<ProposalItemWords>>(WordsJson, Json) ?? [];

    /// <summary>What the figures depend on.</summary>
    public ProposalOffering Offering() => new(ValidityDays, VatPercent, Words());

    /// <summary>Puts in what people decide.</summary>
    /// <returns>Which of it changed, in words for the log.</returns>
    /// <exception cref="DomainException">A part is not acceptable, or can no longer be changed. The handlers judge that first.</exception>
    public IReadOnlyList<string> Change(ProposalContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var tidy = Tidy(content);
        if (tidy.ValidityDays is < 1 or > MaxValidityDays || tidy.VatPercent is < 0 or > Proposing.MaxVatPercent)
        {
            throw new DomainException("proposal.invalid_content", "The validity is a number of days, and the VAT a percentage from 0 to 100.");
        }

        var before = Content();
        if ((WasSent && !tidy.HasSameDocument(before)) || (!MailCanChange && !tidy.HasSameMail(before)))
        {
            throw new DomainException("proposal.content_stays", "What went to the customer cannot be changed.");
        }

        var changed = new List<string>();
        void Say(bool isAnother, string what)
        {
            if (isAnother)
            {
                changed.Add(what);
            }
        }

        Say(tidy.ValidityDays != before.ValidityDays, "the validity");
        Say(tidy.VatPercent != before.VatPercent, "the VAT");
        Say(tidy.PaymentTerms != before.PaymentTerms, "the payment terms");
        Say(tidy.DeliveryTerms != before.DeliveryTerms, "the delivery terms");
        Say(tidy.ContactName != before.ContactName, "the contact");
        Say(tidy.Recipient != before.Recipient || !tidy.Cc.SequenceEqual(before.Cc, StringComparer.OrdinalIgnoreCase), "the recipients");
        Say(tidy.Subject != before.Subject || tidy.Body != before.Body, "the message");

        ValidityDays = tidy.ValidityDays;
        VatPercent = tidy.VatPercent;
        PaymentTerms = tidy.PaymentTerms;
        DeliveryTerms = tidy.DeliveryTerms;
        ContactName = tidy.ContactName;
        Recipient = tidy.Recipient;
        CcJson = JsonSerializer.Serialize(tidy.Cc, Json);
        Subject = tidy.Subject;
        Body = tidy.Body;
        return changed;
    }

    /// <summary>What was typed, as it is kept: without spaces around it, and nothing where nothing was said.</summary>
    public static ProposalContent Tidy(ProposalContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new ProposalContent(
            content.ValidityDays,
            content.VatPercent,
            Lines(content.PaymentTerms),
            Lines(content.DeliveryTerms),
            OrgText.Clean(content.ContactName),
            OrgText.Clean(content.Recipient),
            [.. content.Cc.Select(OrgText.Clean).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)],
            OrgText.Clean(content.Subject),
            Lines(content.Body));
    }

    /// <summary>Puts in the wording of single items: the whole list.</summary>
    /// <returns>The keys of the items whose wording is another one now.</returns>
    /// <exception cref="DomainException">It has gone to the customer.</exception>
    public IReadOnlyList<string> ChangeWords(IReadOnlyList<ProposalItemWords> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var after = words.OrderBy(word => word.Key, StringComparer.Ordinal).ThenBy(word => word.Field).ToList();
        var before = Words();
        if (before.SequenceEqual(after))
        {
            return [];
        }

        if (WasSent)
        {
            throw new DomainException("proposal.content_stays", "What went to the customer cannot be changed.");
        }

        WordsJson = JsonSerializer.Serialize(after, Json);
        return [.. before.Except(after).Concat(after.Except(before)).Select(word => word.Key).Distinct(StringComparer.Ordinal)];
    }

    // ---- Sending ---------------------------------------------------------------------------------------------------------------

    /// <summary>Keeps what the version comes to, as it stands on the document. The items, the terms and the files are rows of their own.</summary>
    public void Keep(ProposalResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (WasSent || result.Problems.Count > 0 || result.Total is null || result.Currency is null)
        {
            throw new DomainException("proposal.cannot_be_kept", "Only a version that has not been sent, and that has every price, is kept.");
        }

        DocumentDate = result.Day;
        ValidUntil = result.ValidUntil;
        Currency = result.Currency;
        ItemCount = result.Items.Count;
        OfferedCount = result.OfferedCount;
        Total = result.Total;
        VatAmount = result.VatAmount;
        TotalWithVat = result.TotalWithVat;
    }

    /// <summary>The first attempt failed for certain, so nothing went to the customer: it is a draft again, and follows the cost sheet.</summary>
    public void Drop()
    {
        if (WasSent)
        {
            throw new DomainException("proposal.content_stays", "What went to the customer is kept.");
        }

        DocumentDate = null;
        ValidUntil = null;
        Currency = null;
        ItemCount = null;
        OfferedCount = null;
        Total = null;
        VatAmount = null;
        TotalWithVat = null;
    }

    /// <summary>The mail service is about to be asked. One that was on its way is asked again under the same id, which keeps it from being sent twice; one that came back is a new mail.</summary>
    public Result BeginSend()
    {
        if (!CanBeSent)
        {
            return Result.Failure(ProposalRevisionErrors.AlreadySent(Number));
        }

        if (Sending == ProposalSending.Undelivered)
        {
            Resends++;
        }

        Sending = ProposalSending.Sending;
        SentAt = null;
        Attempts++;
        LastError = null;
        return Result.Success();
    }

    public void MarkSent(StatusChange by)
    {
        Sending = ProposalSending.Sent;
        SentAt = by.At;
        SentBy = by.By;
        SentByName = Cut(by.ByName, MaxName);
        LastError = null;
    }

    /// <summary>The attempt failed for certain. If it is the first, nothing has gone to the customer.</summary>
    public void MarkFailed(string reason)
    {
        Sending = ProposalSending.Failed;
        LastError = Cut(reason, MaxError);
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
        if (Sending != ProposalSending.Sent)
        {
            return false;
        }

        Sending = ProposalSending.Undelivered;
        LastError = ProposalTexts.CameBack;
        return true;
    }

    /// <summary>A person sends it some other way, or has done so after the mail came back.</summary>
    public Result MarkSentAnotherWay(string? way, StatusChange by)
    {
        if (!MailCanChange)
        {
            return Result.Failure(Sending == ProposalSending.Sending ? ProposalRevisionErrors.OnItsWay(Number) : ProposalRevisionErrors.AlreadySent(Number));
        }

        if (OrgText.Clean(way) is not { Length: <= MaxSentWay } how)
        {
            return Result.Failure(ProposalRevisionErrors.WayRequired);
        }

        Sending = ProposalSending.AnotherWay;
        SentWay = how;
        SentAt = by.At;
        SentBy = by.By;
        SentByName = Cut(by.ByName, MaxName);
        LastError = null;
        return Result.Success();
    }

    private static string? Lines(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.ReplaceLineEndings("\n").Trim();

    private static string? Cut(string? text, int max)
    {
        var clean = OrgText.CleanRequired(text);
        return clean.Length <= max ? clean : clean[..max];
    }
}

public static class ProposalRevisionErrors
{
    public static readonly Error WayRequired = Error.Validation(
        "proposal.way_required",
        $"Say how the proposal is sent, in at most {ProposalRevision.MaxSentWay} characters.",
        new Dictionary<string, string[]> { ["way"] = [$"Say how the proposal is sent, in at most {ProposalRevision.MaxSentWay} characters."] });

    public static Error AlreadySent(int number) =>
        Error.Conflict("proposal.already_sent", $"{SupplierQuotationRevision.NameOf(number)} has already been sent.");

    /// <summary>Nobody can say yet whether it left. Sending it again asks for the same mail, and sends nothing twice.</summary>
    public static Error OnItsWay(int number) =>
        Error.Conflict("proposal.being_sent", $"{SupplierQuotationRevision.NameOf(number)} may be on its way: the mail service has not answered yet. Choose Send again to ask once more; nothing is sent twice.");
}
