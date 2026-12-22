using System.Globalization;
using System.Text.RegularExpressions;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// The words an enquiry to a supplier starts from, and how they are filled in. A company can write its own (Operations, RFQ Settings); what an RFQ then says is the text with the RFQ's number
/// and the day to reply by put in, and the person can change it there. The subject always holds the RFQ's number, which is how a supplier's reply is found again.
/// </summary>
public static partial class EnquiryTexts
{
    public const string NumberPlaceholder = "{number}";
    public const string ReplyByPlaceholder = "{replyBy}";

    public const string DefaultSubject = "Request for quotation " + NumberPlaceholder;

    public const string DefaultBody =
        "Dear Sir or Madam,\n\n"
        + "Please quote for the items in the attached sheet, under our request for quotation " + NumberPlaceholder + ".\n\n"
        + "For each item we need your price, the delivery time and the country of origin, and any way in which what you offer differs from what we ask. "
        + "Please send your reply " + ReplyByPlaceholder + ", and mention " + NumberPlaceholder + " in it.\n\n"
        + "Thank you.";

    /// <summary>
    /// What is said of a mail to a supplier that could not be delivered, wherever that is shown. What the other mail system wrote is not repeated: it names addresses, which no RFQ shows (docs/adr/0068).
    /// </summary>
    public const string CameBack = "It came back from at least one of the supplier's addresses. Check them in the supplier's record before you send it again.";

    /// <summary>What the mail of a revision starts from: the person changes it before it goes. It names the revision, so that both sides mean the same one.</summary>
    public static string RevisionSubject(string number, int revision) => $"{SupplierQuotationRevision.NameOf(revision)} of our request for quotation {number}";

    /// <summary>The message of a revision, to start from.</summary>
    public static string RevisionBody(string number, int revision, DateOnly? replyBy) => Fill(
        "Dear Sir or Madam,\n\n"
        + $"We have a revision of our request for quotation {NumberPlaceholder}. The attached sheet ({SupplierQuotationRevision.NameOf(revision)}) lists every item as we ask for it now, and what has changed is marked.\n\n"
        + $"Please send us your revised quotation {ReplyByPlaceholder}, and mention {NumberPlaceholder} in it.\n\n"
        + "Thank you.",
        number,
        replyBy);

    /// <summary>
    /// The words written for one supplier's revision, for another supplier whose own next revision has another number: "Revision 1" becomes "Revision 2". Only the whole name is replaced, never a part of a
    /// longer number.
    /// </summary>
    public static string ForRevision(string text, int written, int own) =>
        written == own ? text : RevisionName().Replace(text, match => match.Groups["number"].Value == written.ToString(CultureInfo.InvariantCulture) ? $"{match.Groups["word"].Value}{own.ToString(CultureInfo.InvariantCulture)}" : match.Value);

    [GeneratedRegex(@"(?<word>\bRevision\s+)(?<number>[0-9]+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RevisionName();

    /// <summary>The template with the RFQ's number and the day to reply by put in. With no day, the reply is asked for "as soon as possible".</summary>
    public static string Fill(string template, string number, DateOnly? replyBy)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentException.ThrowIfNullOrWhiteSpace(number);

        var when = replyBy is { } day ? "by " + day.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) : "as soon as possible";
        return template
            .Replace(NumberPlaceholder, number, StringComparison.OrdinalIgnoreCase)
            .Replace(ReplyByPlaceholder, when, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a subject template carries the RFQ's number, which a supplier's reply is found by.</summary>
    public static bool SubjectHoldsTheNumber(string? subject) => subject?.Contains(NumberPlaceholder, StringComparison.OrdinalIgnoreCase) == true;
}
