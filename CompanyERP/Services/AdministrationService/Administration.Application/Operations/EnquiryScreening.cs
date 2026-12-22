namespace CompanyERP.Administration.Application.Operations;

/// <summary>Where, in what a supplier is sent, the customer was named.</summary>
/// <param name="Where">Which text: the subject, the message, or a line's wording ("Line 3, specification").</param>
public sealed record EnquiryMention(string Where);

/// <summary>
/// Looks, before an enquiry is sent, for the customer in the words that go to the supplier. The sheet never carries the customer's name or RFQ number as such, but the wording of a line (a
/// specification that says "for use at ADNOC") or a message somebody typed can: the person is told where, and decides. It is a courtesy and not a guarantee: a customer who is not named is not found.
/// </summary>
public static class EnquiryScreening
{
    private const int LeastLetters = 3;

    /// <summary>
    /// The names to look for: the customer's name and ID, the RFQ number the customer gave, and the buyer's name, each only if it is long enough to be a name and not a letter or two that would be in
    /// every text.
    /// </summary>
    public static IReadOnlyList<string> Needles(string? customerName, string? customerCode, string? customerRfqNumber, string? buyerName)
    {
        var needles = new List<string>();
        foreach (var text in new[] { customerName, customerCode, customerRfqNumber, buyerName })
        {
            var clean = text?.Trim();
            if (clean is { Length: >= LeastLetters } && !needles.Contains(clean, StringComparer.OrdinalIgnoreCase))
            {
                needles.Add(clean);
            }
        }

        return needles;
    }

    /// <summary>The texts, each with where it is, that hold one of the needles, whatever the case.</summary>
    public static IReadOnlyList<EnquiryMention> Find(IReadOnlyList<string> needles, IEnumerable<(string Where, string? Text)> texts)
    {
        ArgumentNullException.ThrowIfNull(needles);
        ArgumentNullException.ThrowIfNull(texts);

        return needles.Count == 0 ? [] : [.. texts.Where(text => Names(needles, text.Text)).Select(text => new EnquiryMention(text.Where))];
    }

    /// <summary>Whether a text holds one of the needles, whatever the case.</summary>
    public static bool Names(IReadOnlyList<string> needles, string? text)
    {
        ArgumentNullException.ThrowIfNull(needles);
        return text is { Length: > 0 } && needles.Any(needle => text.Contains(needle, StringComparison.OrdinalIgnoreCase));
    }
}
