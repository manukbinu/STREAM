using System.Globalization;
using CompanyERP.Administration.Domain.Procurement;

namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>
/// Reads the bid sheet that SAP Ariba sends (an Excel workbook): its sheet of terms and items has a header row whose columns are found by what they are called, because their places
/// differ from one RFQ to the next. The items are the rows that have a quantity; the delivery terms are rows of their own above them. The sheet does not say the RFQ's number or
/// what it is about, so those come from the attachment it names or from the file's name, and are marked to be checked.
/// </summary>
public sealed class SapAribaBidSheetReader : IRfqLayoutReader
{
    /// <summary>How far down a sheet its header row can be.</summary>
    private const int HeaderReach = 25;

    private sealed record Columns(int Row, IReadOnlyDictionary<string, int> Index);

    public string Name => "SAP Ariba bid sheet";

    public SourceKind Kind => SourceKind.Workbook;

    public bool Recognizes(SourceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Kind == SourceKind.Workbook && document.Sheets.Any(sheet => HeaderOf(sheet) is not null);
    }

    public RfqReading Read(SourceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var warnings = new List<ReadWarning>();
        var sheet = document.Sheets.First(candidate => HeaderOf(candidate) is not null);
        var header = HeaderOf(sheet)!;

        string? incoterm = null;
        string? place = null;
        string? attachment = null;
        string? currency = null;
        string? shipTo = null;
        var lines = new List<ReadLine>();

        for (var row = header.Row + 1; row < sheet.Rows.Count; row++)
        {
            var name = Text(sheet, header, row, "name");
            var answer = Text(sheet, header, row, "answer");

            // The terms are rows of questions and answers, above and between the items.
            if (name.Equals("Inco Term", StringComparison.OrdinalIgnoreCase))
            {
                incoterm ??= ProcurementText.Tidy(answer);
            }
            else if (name.Equals("Inco Term Location", StringComparison.OrdinalIgnoreCase))
            {
                place ??= ProcurementText.Tidy(answer);
            }
            else if (name.StartsWith("Attach the corresponding Technical Bid", StringComparison.OrdinalIgnoreCase))
            {
                attachment ??= ProcurementText.Tidy(answer);
            }

            var quantity = Cell(sheet, header, row, "quantity").Number ?? Number(Text(sheet, header, row, "quantity"));
            var description = ProcurementText.Tidy(Text(sheet, header, row, "description")) ?? ProcurementText.Tidy(name);
            if (quantity is not > 0 || description is null)
            {
                continue;
            }

            var position = lines.Count + 1;
            currency ??= CurrencyOf(Text(sheet, header, row, "currency"));
            shipTo ??= ShipToOf(Text(sheet, header, row, "ship to"));

            var delivery = Cell(sheet, header, row, "requested delivery date");
            var date = delivery.Date ?? ParseDate(delivery.Text);
            if (date is null && !delivery.IsEmpty)
            {
                warnings.Add(new ReadWarning("rfq_read.date", $"The delivery date of line {position} could not be read ('{delivery.Text}'). Enter it.", position));
            }

            var text = SapItemText.Parse(Text(sheet, header, row, "internalnote").Split('\n'));
            var extras = new List<RfqLineExtra>();
            if (ProcurementText.Tidy(Text(sheet, header, row, "number")) is { } item)
            {
                extras.Add(new RfqLineExtra("Ariba item", item));
            }

            extras.AddRange(text.Extras());

            lines.Add(new ReadLine(
                description,
                quantity.Value,
                MaterialNumber: null,
                UnitText: ProcurementText.Tidy(Text(sheet, header, row, "unit of measure")),
                RequiredDate: date,
                Specification: text.Specification(),
                ManufacturerName: text.ManufacturerName(),
                PartNumber: text.PartNumber(),
                Extras: extras));
        }

        // The sheet does not say the RFQ's number or what it is about: the attachment it names, or the file's own name, does.
        var (fromAttachment, _) = RfqFileNames.Parse(attachment);
        var (fromFile, title) = RfqFileNames.Parse(document.FileName);
        var number = fromAttachment ?? fromFile;
        if (number is not null || title is not null)
        {
            warnings.Add(new ReadWarning(
                "rfq_read.number_from_name",
                "The sheet does not say the customer's RFQ number or what the RFQ is about. They were taken from the name of the file; check them.",
                Severity: ReadSeverity.Check));
        }

        if (lines.Count == 0)
        {
            warnings.Add(new ReadWarning("rfq_read.no_lines", "No lines with a quantity were found in the sheet."));
        }

        return new RfqReading(Name, new ReadHeader(number, null, title, Currency: currency, Incoterm: incoterm, IncotermPlace: place, ShipTo: shipTo), lines, warnings);
    }

    /// <summary>
    /// The header row of the sheet of items, with where each column is, or null if the sheet is not one. A column is known by what it is called without the asterisk that marks
    /// those the bidder must fill in: <c>* Price</c> and <c>Price</c> are one column.
    /// </summary>
    private static Columns? HeaderOf(SourceSheet sheet)
    {
        for (var row = 0; row < Math.Min(sheet.Rows.Count, HeaderReach); row++)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var column = 0; column < sheet.Rows[row].Count; column++)
            {
                var title = Normalize(sheet.Rows[row][column].Text);
                if (title.Length > 0)
                {
                    index.TryAdd(title, column);
                }
            }

            if (index.ContainsKey("number") && index.ContainsKey("name") && index.ContainsKey("quantity") && (index.ContainsKey("unit of measure") || index.ContainsKey("description")))
            {
                return new Columns(row, index);
            }
        }

        return null;
    }

    private static string Normalize(string title)
    {
        var text = ProcurementText.TidyRequired(title).TrimStart('*', ' ').TrimEnd(':', ' ');
        return text.ToLowerInvariant();
    }

    private static SourceCell Cell(SourceSheet sheet, Columns header, int row, string column) =>
        header.Index.TryGetValue(column, out var index) ? sheet.Cell(row, index) : SourceCell.Empty;

    private static string Text(SourceSheet sheet, Columns header, int row, string column) => Cell(sheet, header, row, column).Text;

    private static decimal? Number(string text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>A delivery date written as text, the way Excel shows an American date (<c>11/12/2026 02:55:00</c>), or null.</summary>
    private static DateOnly? ParseDate(string text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ? DateOnly.FromDateTime(value) : null;

    private static string? CurrencyOf(string text)
    {
        var code = ProcurementText.Tidy(text)?.ToUpperInvariant();
        return code is { Length: Rfq.CurrencyLength } && code.All(char.IsAsciiLetter) ? code : null;
    }

    /// <summary>The address as Ariba writes it, the parts between bars (<c>DAS ISLAND | Abu Dhabi |  |  | United Arab Emirates (AE)</c>), as one line.</summary>
    private static string? ShipToOf(string text)
    {
        var parts = text.Split('|').Select(part => ProcurementText.Tidy(part)).OfType<string>().ToList();
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }
}
