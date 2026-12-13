using System.Globalization;
using CompanyERP.Administration.Domain.Procurement;

namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>
/// Reads the RFQ form that SAP prints (a PDF with text in it): a head on every page (the customer, the date and the RFQ number), the buyer, a table of lines (<c>00010 120013161910 1 EA ...</c>),
/// and under each line its short text, its basic data, its class and characteristics, the manufacturer's part number, the equipment and the plant, which a page break may split anywhere.
/// The form is recognised by what it says, so any customer that sends this form is read.
/// </summary>
public sealed class SapRfqFormReader : IRfqLayoutReader
{
    /// <summary>The heading above the part of the last page that is not about the lines.</summary>
    private static readonly string[] EndMarks = ["COMMENTS OR SPECIAL INSTRUCTION", "INSPECTION/TESTING AND CERTIFICATION"];

    /// <summary>How far down a page its repeated head can reach. The form's is seven lines.</summary>
    private const int HeadReach = 20;

    public string Name => "SAP RFQ form";

    public SourceKind Kind => SourceKind.Pdf;

    public bool Recognizes(SourceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var lines = document.Pages.SelectMany(page => page.Lines).ToList();
        return document.Kind == SourceKind.Pdf
            && lines.Any(line => SapPatterns.HeadNumber().IsMatch(line))
            && lines.Any(line => SapPatterns.ItemRow().IsMatch(line));
    }

    public RfqReading Read(SourceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var warnings = new List<ReadWarning>();
        string? number = null;
        DateOnly? date = null;
        var body = new List<string>();

        foreach (var page in document.Pages)
        {
            // The head is repeated on every page: it is read once and taken off.
            var head = page.Lines.Take(HeadReach).ToList().FindIndex(line => SapPatterns.HeadNumber().IsMatch(line));
            if (head < 0)
            {
                body.AddRange(page.Lines);
                continue;
            }

            foreach (var line in page.Lines.Take(head + 1))
            {
                number ??= SapPatterns.HeadNumber().Match(line) is { Success: true } numberMatch ? numberMatch.Groups["number"].Value : null;
                date ??= SapPatterns.HeadDate().Match(line) is { Success: true } dateMatch && TryDate(dateMatch.Groups["date"].Value, out var parsed) ? parsed : null;
            }

            body.AddRange(page.Lines.Skip(head + 1));
        }

        var (buyerName, buyerEmail) = Buyer(body);
        var expected = body.Select(line => SapPatterns.TotalLines().Match(line)).FirstOrDefault(match => match.Success) is { } total && int.TryParse(total.Groups["count"].Value, CultureInfo.InvariantCulture, out var count)
            ? count
            : (int?)null;

        var rows = Enumerable.Range(0, body.Count).Where(index => SapPatterns.ItemRow().IsMatch(body[index])).ToList();
        var lines = new List<ReadLine>();
        for (var position = 0; position < rows.Count; position++)
        {
            var end = position + 1 < rows.Count ? rows[position + 1] : body.Count;
            var block = body.Skip(rows[position] + 1).Take(end - rows[position] - 1).ToList();

            // What follows the last line is not about it: the comments and the requirements of the inspection.
            var stop = block.FindIndex(line => EndMarks.Any(mark => line.StartsWith(mark, StringComparison.OrdinalIgnoreCase)));
            if (stop >= 0)
            {
                block = block[..stop];
            }

            lines.Add(ReadLineOf(SapPatterns.ItemRow().Match(body[rows[position]]), SapItemText.Parse(block), position + 1, warnings));
        }

        if (expected is { } said && said != lines.Count)
        {
            warnings.Add(new ReadWarning("rfq_read.line_count", $"The form says it has {said} lines, and {lines.Count} were read. Check that none is missing.", Severity: ReadSeverity.Warning));
        }

        if (lines.Count == 0)
        {
            warnings.Add(new ReadWarning("rfq_read.no_lines", "No lines were found in the form."));
        }

        return new RfqReading(Name, new ReadHeader(number, date, BuyerName: buyerName, BuyerEmail: buyerEmail), lines, warnings, expected);
    }

    private static ReadLine ReadLineOf(System.Text.RegularExpressions.Match row, SapItemText text, int position, List<ReadWarning> warnings)
    {
        var material = row.Groups["material"].Value;
        var description = text.ShortText ?? (text.BasicDataText.Count > 0 ? text.BasicDataText[0] : null);
        if (description is null)
        {
            description = material;
            warnings.Add(new ReadWarning("rfq_read.no_description", $"Line {position} has no short text, so its description is its material number.", position));
        }

        var quantity = decimal.TryParse(row.Groups["qty"].Value.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : 0;
        if (quantity <= 0)
        {
            warnings.Add(new ReadWarning("rfq_read.no_quantity", $"Line {position} has no quantity the form could be read for. Enter it.", position));
        }

        DateOnly? delivery = null;
        if (row.Groups["date"].Success)
        {
            delivery = TryDate(row.Groups["date"].Value, out var parsed) ? parsed : null;
        }

        if (text.ManufacturerPartNumbers.Count > 1)
        {
            warnings.Add(new ReadWarning(
                "rfq_read.part_numbers",
                $"Line {position} names more than one manufacturer part number ({string.Join(", ", text.ManufacturerPartNumbers)}). The first is used.",
                position,
                ReadSeverity.Check));
        }

        return new ReadLine(
            description,
            quantity,
            row.Groups["ref"].Value,
            material,
            row.Groups["unit"].Value,
            delivery,
            text.Specification(),
            text.ManufacturerName(),
            text.PartNumber(),
            text.Extras());
    }

    /// <summary>The buyer's name and address, under the "Buyer Details" heading. SAP writes the answer to "TPI applicable?" after the name; it is not part of it.</summary>
    private static (string? Name, string? Email) Buyer(List<string> body)
    {
        var heading = body.FindIndex(line => line.StartsWith("Buyer Details", StringComparison.OrdinalIgnoreCase));
        if (heading < 0)
        {
            return (null, null);
        }

        string? name = null;
        string? email = null;
        foreach (var line in body.Skip(heading + 1).Take(5))
        {
            var tidy = ProcurementText.Tidy(line);
            if (tidy is null)
            {
                continue;
            }

            if (SapPatterns.Email().Match(tidy) is { Success: true } address)
            {
                email ??= address.Groups[0].Value;
            }
            else if (name is null)
            {
                name = SapPatterns.NameWithTpi().Match(tidy) is { Success: true } withTpi ? ProcurementText.Tidy(withTpi.Groups["name"].Value) : tidy;
            }
        }

        return (name, email);
    }

    private static bool TryDate(string text, out DateOnly date) =>
        DateOnly.TryParseExact(text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
