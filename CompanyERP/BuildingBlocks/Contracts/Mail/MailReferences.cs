using System.Globalization;
using System.Text.RegularExpressions;

namespace CompanyERP.Contracts.Mail;

/// <summary>What a reference in a mail names: the enquiry, the supplier quotation or the proposal it belongs to, and which version of it was sent (0 for the original).</summary>
public readonly record struct MailReference(long Id, int Revision);

/// <summary>
/// The short reference that ends the subject of every enquiry, revision and proposal (<c>[Ref 10482]</c>, <c>[Ref 10482-1]</c>), and how a reply is recognised by it, by an RFQ number (docs/adr/0066) or by the
/// number of a proposal (docs/adr/0071). It is written and read in this one place: Administration writes it, Identity looks for it to know which mail to hand on, and Administration reads it again to know
/// where the mail belongs. The mail service that sends gives no id back, so the reference is what ties a reply to what was sent, whatever address the reply comes from.
/// </summary>
public static partial class MailReferences
{
    /// <summary>The longest a reference can be, with the space before it.</summary>
    public const int MaxLength = 30;

    /// <summary>The reference as it stands in a subject.</summary>
    public static string Write(long id, int revision) =>
        revision == 0
            ? string.Create(CultureInfo.InvariantCulture, $"[Ref {id}]")
            : string.Create(CultureInfo.InvariantCulture, $"[Ref {id}-{revision}]");

    /// <summary>The subject with the reference at its end. A reference that is already in it is taken out first: a mail names one thing.</summary>
    public static string Append(string subject, long id, int revision)
    {
        var plain = Strip(subject);
        return plain.Length == 0 ? Write(id, revision) : $"{plain} {Write(id, revision)}";
    }

    /// <summary>The subject without any reference.</summary>
    public static string Strip(string? subject) =>
        string.IsNullOrWhiteSpace(subject) ? string.Empty : Spaces().Replace(Reference().Replace(subject, " "), " ").Trim();

    /// <summary>The references in a text, each once, in the order they stand there.</summary>
    public static IReadOnlyList<MailReference> Find(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var known = new HashSet<MailReference>();
        var found = new List<MailReference>();
        foreach (Match match in Reference().Matches(text))
        {
            if (long.TryParse(match.Groups["id"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                && id > 0
                && (!match.Groups["revision"].Success || int.TryParse(match.Groups["revision"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                var revision = match.Groups["revision"].Success ? int.Parse(match.Groups["revision"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : 0;
                var reference = new MailReference(id, revision);
                if (known.Add(reference))
                {
                    found.Add(reference);
                }
            }
        }

        return found;
    }

    /// <summary>
    /// The company's own RFQ numbers in a text, each once, written the way the company writes them (<c>RFQ-26-00012</c>). A number is only found whole: <c>RFQ-26-000123</c> is another RFQ, not a longer way to
    /// write <c>RFQ-26-00012</c>. The dashes that writing programs put in place of a hyphen, and a space, are read as one.
    /// </summary>
    public static IReadOnlyList<string> FindRfqNumbers(string? text) => FindNumbers(RfqNumber(), "RFQ", text);

    /// <summary>The company's own proposal numbers in a text (<c>PRP-26-00007</c>), found as the RFQ numbers are. A customer knows its proposal by this number, and is never told the one of the RFQ.</summary>
    public static IReadOnlyList<string> FindProposalNumbers(string? text) => FindNumbers(ProposalNumber(), "PRP", text);

    private static List<string> FindNumbers(Regex pattern, string prefix, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        // Whoever writes a mail decides how much is in it, so nothing here takes longer than the text is long.
        var known = new HashSet<string>(StringComparer.Ordinal);
        var found = new List<string>();
        foreach (Match match in pattern.Matches(text))
        {
            var number = $"{prefix}-{match.Groups["year"].Value}-{match.Groups["number"].Value}";
            if (known.Add(number))
            {
                found.Add(number);
            }
        }

        return found;
    }

    // Never two runs of spaces beside each other with nothing certain between them: a mail of two hundred thousand spaces would be tried in every way to share them out.
    [GeneratedRegex(@"\[\s*Ref\.?\s*(?::\s*)?(?<id>[0-9]{1,18})(?:\s*-\s*(?<revision>[0-9]{1,2}))?\s*\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Reference();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])RFQ[-\u2010-\u2015_ \u00A0](?<year>[0-9]{2})[-\u2010-\u2015_ \u00A0](?<number>[0-9]{5,9})(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RfqNumber();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])PRP[-\u2010-\u2015_ \u00A0](?<year>[0-9]{2})[-\u2010-\u2015_ \u00A0](?<number>[0-9]{5,9})(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ProposalNumber();

    [GeneratedRegex(@"\s{2,}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Spaces();
}
