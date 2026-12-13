using System.Globalization;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// The words an enquiry to a supplier starts from, and how they are filled in. A company can write its own (Operations, RFQ Settings); what an RFQ then says is the text with the RFQ's number
/// and the day to reply by put in, and the person can change it there. The subject always holds the RFQ's number, which is how a supplier's reply is found again.
/// </summary>
public static class EnquiryTexts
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
