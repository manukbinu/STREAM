using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where the asking of one version stands.</summary>
public enum SupplierQuotationSending
{
    /// <summary>Kept without a mail: agreed on the telephone, asked in some other way, or the supplier sent new prices unasked.</summary>
    Recorded = 0,

    /// <summary>To be sent, and not sent yet.</summary>
    NotSent = 1,

    /// <summary>On its way: the mail service has been asked and has not answered.</summary>
    Sending = 2,

    /// <summary>The mail service accepted it.</summary>
    Sent = 3,

    /// <summary>The mail service refused it, or could not be reached; <see cref="SupplierQuotationRevision.LastError"/> says why. It can be sent again.</summary>
    Failed = 4,

    /// <summary>It was sent, and came back: it could not be delivered to at least one of the supplier's addresses. It can be sent again.</summary>
    Undelivered = 5,
}

/// <summary>What the supplier is asked in one version, beside the items: the mail's subject and message, the day to reply by, the currency and the delivery terms.</summary>
public sealed record QuotationAsked(string? Subject, string? Body, DateOnly? ReplyBy, string? Currency, string? DeliveryTerms);

/// <summary>What the supplier answers in one version, beside the items: its own number for the quotation, how long it is valid, and anything else it says.</summary>
public sealed record QuotationReply(string? SupplierReference, DateOnly? ValidUntil, string? Remarks);

/// <summary>Something that was pointed out while a supplier's sheet was read or its mail was filed: a stable code, and words a person can act on.</summary>
public sealed record QuotationNote(string Code, string Message);

/// <summary>
/// One version of a supplier's quotation: the original (0), which is the enquiry as it was asked, or a revision (1, 2 and so on). It keeps what was asked, where the asking stands, and what was answered. What
/// was asked never changes once it is there. The answers are filled in once and can then be changed only while it is the latest version; an earlier one that still has no prices can get them from a late
/// reply. Its own row version guards the answers, so a mail that arrives does not refuse what somebody is typing. Changes are logged as changes of the quotation.
/// </summary>
[NotAudited]
public sealed class SupplierQuotationRevision : CompanyEntity
{
    /// <summary>The number of the first version: the enquiry as it was sent.</summary>
    public const int Original = 0;

    /// <summary>The most revisions one quotation can have: far more than anybody makes, and what a reference in a subject can hold.</summary>
    public const int MaxRevisions = 99;

    public const int MaxSubject = Rfq.MaxEnquirySubject;
    public const int MaxBody = Rfq.MaxEnquiryBody;
    public const int MaxDeliveryTerms = 100;
    public const int MaxSupplierReference = 100;
    public const int MaxRemarks = 2000;
    public const int MaxError = RfqEnquiry.MaxError;
    public const int MaxName = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private SupplierQuotationRevision()
    {
    }

    public long QuotationId { get; private set; }

    /// <summary>0 for the original, then 1, 2 and so on.</summary>
    public int Number { get; private set; }

    public QuotationAsked Asked() => new(Subject, Body, ReplyBy, Currency, DeliveryTerms);

    // ---- What was asked --------------------------------------------------------------------------------------------------------

    /// <summary>The subject the supplier was written with, without the reference that is added when it is sent; null when it was not a mail.</summary>
    public string? Subject { get; private set; }

    /// <summary>The message; for a version that was only recorded, a note of what was agreed.</summary>
    public string? Body { get; private set; }

    public DateOnly? ReplyBy { get; private set; }

    /// <summary>The currency prices were asked in, three letters; null when any will do.</summary>
    public string? Currency { get; private set; }

    public string? DeliveryTerms { get; private set; }

    /// <summary>The person who made this version, by name; null when the system made it from a mail.</summary>
    public string? MadeByName { get; private set; }

    // ---- Where the asking stands -----------------------------------------------------------------------------------------------

    /// <summary>Where the sending of this revision stands. The original is always <see cref="SupplierQuotationSending.Recorded"/> here: its enquiry says where that stands.</summary>
    public SupplierQuotationSending Sending { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public long? SentBy { get; private set; }

    public string? SentByName { get; private set; }

    /// <summary>How many times the mail service has been asked.</summary>
    public int Attempts { get; private set; }

    /// <summary>How many times it was sent again after it could not be delivered. Each is a mail of its own.</summary>
    public int Resends { get; private set; }

    /// <summary>When a mail of this version last came back, by the mailbox's own clock. It stays when it is sent again: a notice that is not newer than this one has been dealt with.</summary>
    public DateTimeOffset? ReturnedAt { get; private set; }

    /// <summary>Why the last attempt failed, or that the mail came back, in words that hold no address.</summary>
    public string? LastError { get; private set; }

    // ---- What was answered -----------------------------------------------------------------------------------------------------

    /// <summary>The supplier's own number for its quotation.</summary>
    public string? SupplierReference { get; private set; }

    public DateOnly? ValidUntil { get; private set; }

    /// <summary>What the supplier says about the quotation as a whole: payment terms, packing, what is left out.</summary>
    public string? Remarks { get; private set; }

    /// <summary>When the answers were last put in or changed, from a mail or by hand. It goes with <see cref="AnsweredByName"/>: the two are said in one sentence.</summary>
    public DateTimeOffset? AnsweredAt { get; private set; }

    /// <summary>The person who put the answers in, or changed them last; null when the system read them from the sheet that came by mail and nobody has touched them since.</summary>
    public string? AnsweredByName { get; private set; }

    /// <summary>The file, our own sheet filled in by the supplier, that the prices were read from; null when a person typed them.</summary>
    public long? PricesFileId { get; private set; }

    /// <summary>What was pointed out when the sheet was read, as a JSON list of <c>{ code, message }</c>.</summary>
    public string NotesJson { get; private set; } = "[]";

    /// <summary>Goes up when only its lines or files change, so that its version moves with them.</summary>
    public int Changes { get; private set; }

    /// <summary>The id the mail is sent under, so that asking twice sends once. A mail that is sent again after it could not be delivered is another mail.</summary>
    public string RequestId => Resends == 0
        ? string.Create(CultureInfo.InvariantCulture, $"supplier-revision-{Id}")
        : string.Create(CultureInfo.InvariantCulture, $"supplier-revision-{Id}-{Resends}");

    /// <summary>Whether the mail service can be asked: it is to be sent, or an attempt did not reach the supplier.</summary>
    public bool CanBeSent => Sending is SupplierQuotationSending.NotSent or SupplierQuotationSending.Failed or SupplierQuotationSending.Undelivered or SupplierQuotationSending.Sending;

    /// <summary>Whether it ever left: what went to a supplier is never taken away.</summary>
    public bool WasSent => Sending is SupplierQuotationSending.Sending or SupplierQuotationSending.Sent or SupplierQuotationSending.Undelivered || Resends > 0;

    /// <summary>To be sent, and never gone: no mail of it has left, so the supplier cannot know of it from one.</summary>
    public bool IsWaiting => Sending is SupplierQuotationSending.NotSent or SupplierQuotationSending.Failed && !WasSent;

    /// <summary>"Original", "Revision 1", "Revision 2": what a version is called wherever people read it.</summary>
    public static string NameOf(int number) => number == Original ? "Original" : string.Create(CultureInfo.InvariantCulture, $"Revision {number}");

    /// <summary>
    /// The first version: the enquiry as it was sent, or, for a supplier that was not written to, what the RFQ asks. It is never sent from here: whether and when it went out is the enquiry's to say
    /// (<see cref="RfqEnquiry"/>), and is read there.
    /// </summary>
    public static SupplierQuotationRevision FirstOf(SupplierQuotation quotation, QuotationAsked asked, string? madeByName) => New(quotation, Original, asked, madeByName);

    /// <summary>The next version: to be sent, or only recorded.</summary>
    public static SupplierQuotationRevision NextOf(SupplierQuotation quotation, int number, QuotationAsked asked, string? madeByName, bool toBeSent)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        var next = New(quotation, number, asked, madeByName);
        next.Sending = toBeSent ? SupplierQuotationSending.NotSent : SupplierQuotationSending.Recorded;
        return next;
    }

    private static SupplierQuotationRevision New(SupplierQuotation quotation, int number, QuotationAsked asked, string? madeByName)
    {
        ArgumentNullException.ThrowIfNull(quotation);
        ArgumentNullException.ThrowIfNull(asked);
        return new SupplierQuotationRevision
        {
            QuotationId = quotation.Id,
            Number = number,
            Subject = Cut(OrgText.Clean(asked.Subject), MaxSubject),
            Body = string.IsNullOrWhiteSpace(asked.Body) ? null : asked.Body.ReplaceLineEndings("\n").Trim(),
            ReplyBy = asked.ReplyBy,
            Currency = Currencies.Clean(asked.Currency),
            DeliveryTerms = OrgText.Clean(asked.DeliveryTerms),
            MadeByName = Cut(OrgText.Clean(madeByName), MaxName),
        };
    }

    /// <summary>
    /// What was asked becomes known: the quotation came by mail from a supplier that had to be chosen, and now is. Only the original of such a quotation is without it; once it is there it never changes.
    /// </summary>
    public void BecomeKnown(QuotationAsked asked)
    {
        ArgumentNullException.ThrowIfNull(asked);
        if (Number != Original || Subject is not null || Body is not null)
        {
            throw new DomainException("supplier_quotation.asked_already_known", "What was asked in this version is already known.");
        }

        Subject = Cut(OrgText.Clean(asked.Subject), MaxSubject);
        Body = string.IsNullOrWhiteSpace(asked.Body) ? null : asked.Body.ReplaceLineEndings("\n").Trim();
        ReplyBy = asked.ReplyBy;
        Currency = Currencies.Clean(asked.Currency);
        DeliveryTerms = OrgText.Clean(asked.DeliveryTerms);
        Changes++;
    }

    // ---- Sending ---------------------------------------------------------------------------------------------------------------

    /// <summary>The mail service is about to be asked. One that was on its way is asked again under the same id, which keeps it from being sent twice; one that came back is a new mail.</summary>
    public Result BeginSend()
    {
        if (!CanBeSent)
        {
            return Result.Failure(SupplierRevisionErrors.NotToBeSent(Number, Sending));
        }

        if (Sending == SupplierQuotationSending.Undelivered)
        {
            Resends++;
        }

        Sending = SupplierQuotationSending.Sending;
        SentAt = null;
        Attempts++;
        LastError = null;
        return Result.Success();
    }

    public void MarkSent(StatusChange by)
    {
        Sending = SupplierQuotationSending.Sent;
        SentAt = by.At;
        SentBy = by.By;
        SentByName = by.ByName;
        LastError = null;
    }

    public void MarkFailed(string reason)
    {
        Sending = SupplierQuotationSending.Failed;
        LastError = Cut(OrgText.CleanRequired(reason), MaxError);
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
        if (Sending != SupplierQuotationSending.Sent)
        {
            return false;
        }

        Sending = SupplierQuotationSending.Undelivered;
        LastError = EnquiryTexts.CameBack;
        return true;
    }

    // ---- The answers -----------------------------------------------------------------------------------------------------------

    /// <summary>Puts in what the supplier says about the quotation as a whole. The lines are rows of their own.</summary>
    public void Answer(QuotationReply reply, DateTimeOffset at, string? byName)
    {
        ArgumentNullException.ThrowIfNull(reply);
        SupplierReference = OrgText.Clean(reply.SupplierReference);
        ValidUntil = reply.ValidUntil;
        Remarks = string.IsNullOrWhiteSpace(reply.Remarks) ? null : reply.Remarks.ReplaceLineEndings("\n").Trim();
        AnsweredAt = at;
        AnsweredByName = Cut(OrgText.Clean(byName), MaxName);
        Changes++;
    }

    /// <summary>The prices were read from this file, with these remarks. The name is of the person who asked for it; none when it was done by itself as the mail came.</summary>
    public void AnswerFromSheet(long fileId, IReadOnlyList<QuotationNote> notes, DateTimeOffset at, string? byName)
    {
        PricesFileId = fileId;
        NotesJson = Serialize(notes);
        AnsweredAt = at;
        AnsweredByName = Cut(OrgText.Clean(byName), MaxName);
        Changes++;
    }

    public IReadOnlyList<QuotationNote> Notes() => ReadNotes(NotesJson);

    internal static string Serialize(IReadOnlyList<QuotationNote> notes) => JsonSerializer.Serialize(notes, Json);

    internal static IReadOnlyList<QuotationNote> ReadNotes(string json) => JsonSerializer.Deserialize<List<QuotationNote>>(json, Json) ?? [];

    private static string? Cut(string? text, int max) => text is { } value && value.Length > max ? value[..max] : text;
}

public static class SupplierRevisionErrors
{
    public static Error NotToBeSent(int number, SupplierQuotationSending sending) =>
        Error.Conflict(
            "supplier_quotation.revision_not_to_be_sent",
            sending == SupplierQuotationSending.Recorded
                ? $"{SupplierQuotationRevision.NameOf(number)} was only recorded, so it is not sent."
                : $"{SupplierQuotationRevision.NameOf(number)} has already been sent.");
}

/// <summary>A currency as it is kept: three capital letters, or none.</summary>
public static class Currencies
{
    // ISO 4217: the currencies in use. It is asked only of what a supplier wrote on a sheet that is read without a person looking: "Dhs" and "Euro" are words, and nobody is there to put them right.
    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        "AED", "AFN", "ALL", "AMD", "AOA", "ARS", "AUD", "AWG", "AZN", "BAM", "BBD", "BDT", "BGN", "BHD", "BIF", "BMD", "BND", "BOB", "BRL", "BSD", "BTN", "BWP", "BYN", "BZD", "CAD", "CDF", "CHF", "CLP",
        "CNY", "COP", "CRC", "CUP", "CVE", "CZK", "DJF", "DKK", "DOP", "DZD", "EGP", "ERN", "ETB", "EUR", "FJD", "FKP", "GBP", "GEL", "GHS", "GIP", "GMD", "GNF", "GTQ", "GYD", "HKD", "HNL", "HTG", "HUF",
        "IDR", "ILS", "INR", "IQD", "IRR", "ISK", "JMD", "JOD", "JPY", "KES", "KGS", "KHR", "KMF", "KPW", "KRW", "KWD", "KYD", "KZT", "LAK", "LBP", "LKR", "LRD", "LSL", "LYD", "MAD", "MDL", "MGA", "MKD",
        "MMK", "MNT", "MOP", "MRU", "MUR", "MVR", "MWK", "MXN", "MYR", "MZN", "NAD", "NGN", "NIO", "NOK", "NPR", "NZD", "OMR", "PAB", "PEN", "PGK", "PHP", "PKR", "PLN", "PYG", "QAR", "RON", "RSD", "RUB",
        "RWF", "SAR", "SBD", "SCR", "SDG", "SEK", "SGD", "SHP", "SLE", "SOS", "SRD", "SSP", "STN", "SVC", "SYP", "SZL", "THB", "TJS", "TMT", "TND", "TOP", "TRY", "TTD", "TWD", "TZS", "UAH", "UGX", "USD",
        "UYU", "UZS", "VED", "VES", "VND", "VUV", "WST", "XAF", "XCD", "XCG", "XOF", "XPF", "YER", "ZAR", "ZMW", "ZWG",
    };

    /// <summary>The three letters in capitals; null for nothing, or for what is not three letters.</summary>
    public static string? Clean(string? value)
    {
        var clean = OrgText.Clean(value)?.ToUpperInvariant();
        return IsOne(clean) ? clean : null;
    }

    public static bool IsOne(string? value)
    {
        var clean = OrgText.Clean(value);
        return clean is { Length: Rfq.CurrencyLength } && clean.All(char.IsAsciiLetter);
    }

    /// <summary>Whether it is the code of a currency there is, and not only three letters.</summary>
    public static bool IsKnown(string? value) => OrgText.Clean(value) is { } clean && Known.Contains(clean);

    // ISO 4217: the currencies that are not counted in hundredths.
    private static readonly HashSet<string> Whole = new(StringComparer.OrdinalIgnoreCase)
    {
        "BIF", "CLP", "DJF", "GNF", "ISK", "JPY", "KMF", "KRW", "PYG", "RWF", "UGX", "UYI", "VND", "VUV", "XAF", "XOF", "XPF",
    };

    private static readonly HashSet<string> Thousandths = new(StringComparer.OrdinalIgnoreCase) { "BHD", "IQD", "JOD", "KWD", "LYD", "OMR", "TND" };

    /// <summary>How many decimals an amount of this currency is written with: two for most, none for the yen, three for the Kuwaiti dinar.</summary>
    public static int DecimalsOf(string? currency) => OrgText.Clean(currency) is not { } clean ? 2 : Whole.Contains(clean) ? 0 : Thousandths.Contains(clean) ? 3 : 2;
}

/// <summary>What the signs stand for that people write beside a price in place of a currency code. Only the ones that are met in a quotation: any other says nothing, and a person looks.</summary>
public static class CurrencySigns
{
    private static readonly Dictionary<string, string[]> Signs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["€"] = ["EUR"],
        ["£"] = ["GBP", "EGP", "FKP", "GIP", "LBP", "SDG", "SHP", "SSP", "SYP"],
        ["$"] =
        [
            "USD", "ARS", "AUD", "BBD", "BMD", "BND", "BSD", "BZD", "CAD", "CLP", "COP", "CUP", "DOP", "FJD", "GYD", "HKD", "JMD", "KYD", "LRD", "MXN", "NAD", "NZD", "SBD", "SGD", "SRD", "TTD", "TWD", "UYU",
            "XCD",
        ],
        ["US$"] = ["USD"],
        ["¥"] = ["JPY", "CNY"],
        ["₹"] = ["INR"],
        ["دإ"] = ["AED"],
    };

    /// <summary>The currencies a sign, or a currency code, can stand for; none when it says nothing.</summary>
    public static IReadOnlyList<string> CurrenciesOf(string? sign)
    {
        if (Currencies.IsKnown(sign))
        {
            return [Currencies.Clean(sign)!];
        }

        // As it is written, with dots, spaces and marks of the direction of writing among it, it is the same sign.
        var plain = string.Concat((sign ?? string.Empty).Where(letter => char.IsLetter(letter) || char.GetUnicodeCategory(letter) == UnicodeCategory.CurrencySymbol));
        return Signs.GetValueOrDefault(plain) ?? [];
    }
}
