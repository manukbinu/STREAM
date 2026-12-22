using System.Globalization;
using System.Text.RegularExpressions;
using CompanyERP.Administration.Domain.Organization;

namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>One row of our own sheet as it came back: which item it says it is, and the cells the supplier fills in, as they are.</summary>
/// <param name="Row">Its row in the file, from 1, as Excel shows it.</param>
/// <param name="Words">What the row says first, for naming one that names no item.</param>
public sealed record AnsweredRow(
    int Row,
    int? Number,
    string? ItemCode,
    string? Words,
    SourceCell UnitPrice,
    SourceCell Currency,
    SourceCell DeliveryDays,
    SourceCell CountryOfOrigin,
    SourceCell OfferedManufacturer,
    SourceCell OfferedPartNumber,
    SourceCell Remarks)
{
    /// <summary>Whether the supplier wrote anything in it. A currency alone is not an answer.</summary>
    public bool SaysSomething =>
        !UnitPrice.IsBlank || !DeliveryDays.IsBlank || !CountryOfOrigin.IsBlank || !OfferedManufacturer.IsBlank || !OfferedPartNumber.IsBlank || !Remarks.IsBlank;
}

/// <summary>Our own sheet as it came back: what it was made for, and its rows.</summary>
/// <param name="Revision">The version it was made for: 0 for the enquiry itself.</param>
public sealed record AnsweredSheet(string RfqNumber, string? SupplierCode, int Revision, IReadOnlyList<AnsweredRow> Rows)
{
    /// <summary>Whether it holds at least one price that can be read.</summary>
    public bool HasPrices => Rows.Any(row => EnquiryAnswerReader.PriceOf(row.UnitPrice) is not null);
}

/// <summary>What a sheet answers about the items of one version, by their numbers, and what has to be pointed out about it.</summary>
public sealed record SheetAnswers(IReadOnlyDictionary<int, QuotationLineAnswer> ByNumber, IReadOnlyList<QuotationNote> Notes)
{
    public int PricedCount => ByNumber.Values.Count(answer => answer.UnitPrice is not null);
}

/// <summary>
/// Reads our own sheet when a supplier sends it back filled in (docs/adr/0067). It is known by what it says, never by the name of the file: the headings the sheet is written with, and our RFQ number above
/// them (<see cref="EnquirySheetNames"/>). Columns may have moved, and rows may have been sorted or taken out.
/// <para>
/// Nothing is guessed. A row counts only when its number and its item are both the ones that were asked for; a price counts only when it is a number, or is written as a plain one. Everything else is left
/// empty and pointed out, with the supplier's own words, for a person to look at.
/// </para>
/// </summary>
public static partial class EnquiryAnswerReader
{
    /// <summary>The rows above the table in which its headings are looked for.</summary>
    private const int MaxHeadRows = 200;

    /// <summary>How many of a kind are named in one remark before the rest is only counted.</summary>
    private const int MostNamed = 8;

    private static readonly string[] Needed = [EnquirySheetNames.Number, EnquirySheetNames.ItemId, EnquirySheetNames.UnitPrice];

    /// <summary>The sheet, or null when none of the workbook's is one of ours. Of several (a supplier may copy it) the first with a price is taken.</summary>
    public static AnsweredSheet? Read(SourceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var ours = document.Sheets.Select(Read).OfType<AnsweredSheet>().ToList();
        return ours.Find(sheet => sheet.HasPrices) ?? ours.FirstOrDefault();
    }

    /// <summary>What the sheet says about the items that were asked for in a version.</summary>
    /// <param name="askedCurrency">The currency the version asked prices in: taken, and pointed out, where the supplier gives a price without one.</param>
    public static SheetAnswers Fit(AnsweredSheet sheet, IReadOnlyList<QuotationLineAsked> asked, string? askedCurrency)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(asked);

        var remarks = new Remarks();
        var items = asked.ToDictionary(line => line.Number);
        var matched = new List<AnsweredRow>();
        foreach (var row in sheet.Rows.Where(row => row.SaysSomething))
        {
            if (row is { Number: null, ItemCode: null })
            {
                // A line of the supplier's own under the table: the freight, a total, another offer.
                if (!row.UnitPrice.IsBlank)
                {
                    remarks.Extra.Add($"row {row.Row}{(row.Words is null ? string.Empty : $" ({Quoted(row.Words)})")}");
                }

                continue;
            }

            if (row.Number is { } number && items.TryGetValue(number, out var item) && IsSame(row.ItemCode, item.ItemCode))
            {
                matched.Add(row);
            }
            else
            {
                remarks.Strange.Add($"row {row.Row} ({string.Join(", ", new[] { row.Number?.ToString(CultureInfo.InvariantCulture), row.ItemCode }.OfType<string>())})");
            }
        }

        var answers = new Dictionary<int, QuotationLineAnswer>();
        foreach (var rows in matched.GroupBy(row => row.Number!.Value).OrderBy(group => group.Key))
        {
            if (rows.Count() > 1)
            {
                remarks.Twice.Add($"item {rows.Key}");
                continue;
            }

            var answer = AnswerOf(rows.First(), rows.Key, askedCurrency, remarks);
            if (answer.SaysSomething)
            {
                answers.Add(rows.Key, answer);
            }
        }

        return new SheetAnswers(answers, remarks.ToNotes(Currencies.Clean(askedCurrency)));
    }

    /// <summary>A few of a kind by name, and how many more there are.</summary>
    public static string Listed(IReadOnlyList<string> named)
    {
        ArgumentNullException.ThrowIfNull(named);
        return named.Count <= MostNamed
            ? string.Join(", ", named)
            : string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", named.Take(MostNamed))} and {named.Count - MostNamed} more");
    }

    /// <summary>The price in a cell; null when there is none, or when it is not a plain number: a day, or a percentage, which a workbook keeps as a number too.</summary>
    internal static decimal? PriceOf(SourceCell cell)
    {
        if (cell.Date is not null || cell.Sign == SourceCell.Percent)
        {
            return null;
        }

        var value = cell.Number ?? PlainNumberOf(cell.Text);
        return value is >= 0 and <= SupplierQuotationLine.MaxUnitPrice ? value : null;
    }

    private static AnsweredSheet? Read(SourceSheet sheet)
    {
        for (var row = 0; row < Math.Min(sheet.Rows.Count, MaxHeadRows); row++)
        {
            if (ColumnsOf(sheet, row) is { } columns)
            {
                return Fact(sheet, row, EnquirySheetNames.RfqNumber).Text is { Length: > 0 } number
                    ? new AnsweredSheet(number, Tidy(Fact(sheet, row, EnquirySheetNames.SupplierId).Text), WholeNumberOf(Fact(sheet, row, EnquirySheetNames.Revision)) ?? 0, [.. RowsOf(sheet, row, columns)])
                    : null;
            }
        }

        return null;
    }

    /// <summary>Where each heading stands in this row, or null when it is not the row of our headings.</summary>
    private static Dictionary<string, int>? ColumnsOf(SourceSheet sheet, int row)
    {
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var column = 0; column < sheet.Rows[row].Count; column++)
        {
            if (Tidy(sheet.Cell(row, column).Text) is { } heading)
            {
                columns.TryAdd(heading, column);
            }
        }

        return Needed.All(columns.ContainsKey) ? columns : null;
    }

    /// <summary>What stands beside a label above the table.</summary>
    private static SourceCell Fact(SourceSheet sheet, int headingRow, string label)
    {
        for (var row = 0; row < headingRow; row++)
        {
            var cells = sheet.Rows[row];
            var at = -1;
            for (var column = 0; column < cells.Count; column++)
            {
                if (at < 0)
                {
                    at = string.Equals(Tidy(cells[column].Text)?.TrimEnd(':', ' '), label, StringComparison.OrdinalIgnoreCase) ? column : -1;
                }
                else if (Tidy(cells[column].Text) is { } text)
                {
                    return cells[column] with { Text = text };
                }
            }
        }

        return SourceCell.Empty;
    }

    private static IEnumerable<AnsweredRow> RowsOf(SourceSheet sheet, int headingRow, Dictionary<string, int> columns)
    {
        for (var row = headingRow + 1; row < sheet.Rows.Count; row++)
        {
            SourceCell Cell(string heading) => columns.TryGetValue(heading, out var column) ? sheet.Cell(row, column) : SourceCell.Empty;

            var found = new AnsweredRow(
                row + 1,
                WholeNumberOf(Cell(EnquirySheetNames.Number)),
                Tidy(Cell(EnquirySheetNames.ItemId).Text),
                sheet.Rows[row].Select(cell => Tidy(cell.Text)).FirstOrDefault(text => text is not null && text.Any(char.IsLetter)),
                Cell(EnquirySheetNames.UnitPrice),
                Cell(EnquirySheetNames.Currency),
                Cell(EnquirySheetNames.DeliveryDays),
                Cell(EnquirySheetNames.CountryOfOrigin),
                Cell(EnquirySheetNames.OfferedManufacturer),
                Cell(EnquirySheetNames.OfferedPartNumber),
                Cell(EnquirySheetNames.Remarks));
            if (found.SaysSomething || found.Number is not null)
            {
                yield return found;
            }
        }
    }

    private static QuotationLineAnswer AnswerOf(AnsweredRow row, int number, string? askedCurrency, Remarks remarks)
    {
        string Item(SourceCell cell) => $"item {number} ({Quoted(ShownIn(cell))})";

        decimal? price = null;
        if (!row.UnitPrice.IsBlank)
        {
            price = PriceOf(row.UnitPrice);
            if (price is null)
            {
                remarks.Prices.Add(Item(row.UnitPrice));
            }
            else if (decimal.Round(price.Value, 4, MidpointRounding.AwayFromZero) is var rounded && rounded != price)
            {
                remarks.Rounded.Add(Item(row.UnitPrice));
                price = rounded;
            }
        }

        // The supplier may write the currency into the price instead of beside it: Excel makes a number of "€12.50", and shows the sign.
        string? currency = null;
        var sign = price is null ? null : row.UnitPrice.Sign;
        var shown = CurrencySigns.CurrenciesOf(sign);
        if (!row.Currency.IsBlank)
        {
            if (!Currencies.IsKnown(row.Currency.Text))
            {
                remarks.Currencies.Add(Item(row.Currency));
            }
            else if (shown.Count > 0 && !shown.Contains(Currencies.Clean(row.Currency.Text)!, StringComparer.Ordinal))
            {
                remarks.TwoCurrencies.Add($"item {number} ({Quoted(ShownIn(row.UnitPrice))} and {Quoted(row.Currency.Text)})");
            }
            else
            {
                currency = Currencies.Clean(row.Currency.Text);
            }
        }
        else if (sign is not null)
        {
            // Several countries write $ and £, and words are no currency: which one it is, a person says.
            currency = shown is [var only] ? only : null;
            if (currency is null)
            {
                remarks.Currencies.Add($"item {number} ({Quoted(sign)})");
            }
        }
        else if (price is not null)
        {
            currency = Currencies.Clean(askedCurrency);
            remarks.NoCurrency.Add($"item {number}");
        }

        int? days = null;
        if (!row.DeliveryDays.IsBlank)
        {
            days = DaysOf(row.DeliveryDays);
            if (days is null)
            {
                remarks.Deliveries.Add(Item(row.DeliveryDays));
            }
        }

        string? Text(SourceCell cell, int max)
        {
            var text = cell.IsBlank ? null : cell.Text.ReplaceLineEndings("\n").Trim();
            if (text is null || text.Length <= max)
            {
                return text;
            }

            remarks.Cut.Add($"item {number}");
            return text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];
        }

        return new QuotationLineAnswer(
            price,
            currency,
            days,
            Text(row.CountryOfOrigin, SupplierQuotationLine.MaxCountryOfOrigin),
            Text(row.OfferedManufacturer, SupplierQuotationLine.MaxManufacturerName),
            Text(row.OfferedPartNumber, SupplierQuotationLine.MaxPartNumber),
            Text(row.Remarks, SupplierQuotationLine.MaxRemarks)).Tidy();
    }

    /// <summary>
    /// A number written as text: digits, with a point before the decimals. One like <c>1.250</c> is not taken: some write one and a quarter that way, and others one thousand two hundred and fifty.
    /// </summary>
    private static decimal? PlainNumberOf(string text)
    {
        var plain = text.Trim();
        return PlainNumber().IsMatch(plain) && !EitherWay().IsMatch(plain) && decimal.TryParse(plain, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    /// <summary>What a cell holds, as a person sees it there.</summary>
    private static string ShownIn(SourceCell cell) => cell switch
    {
        { Sign: null } => cell.Text,
        { Sign: SourceCell.Percent, Number: { } part } when Math.Abs(part) < 1_000_000 => string.Create(CultureInfo.InvariantCulture, $"{part * 100:0.####}%"),
        _ => $"{cell.Sign} {cell.Text}",
    };

    private static int? DaysOf(SourceCell cell)
    {
        if (cell.Date is not null)
        {
            return null;
        }

        var days = cell.Number is { } value
            ? decimal.Truncate(value) == value && value is >= 0 and <= SupplierQuotationLine.MaxDeliveryDays ? (int)value : (int?)null
            : Days().Match(cell.Text) is { Success: true } match ? int.Parse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : null;
        return days <= SupplierQuotationLine.MaxDeliveryDays ? days : null;
    }

    private static int? WholeNumberOf(SourceCell cell)
    {
        var value = cell.Number ?? (cell.Text.Trim() is { Length: > 0 and <= 9 } text && text.All(char.IsAsciiDigit) ? decimal.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture) : null);
        return value is >= 0 and <= 999_999_999 && decimal.Truncate(value.Value) == value ? (int)value : null;
    }

    private static bool IsSame(string? one, string? other) => string.Equals(OrgText.Clean(one) ?? string.Empty, OrgText.Clean(other) ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    /// <summary>One line, without spaces around it or more than one between words; null for nothing.</summary>
    private static string? Tidy(string? text) => string.IsNullOrWhiteSpace(text) ? null : Spaces().Replace(text, " ").Trim();

    private static string Quoted(string words)
    {
        var line = Tidy(words) ?? string.Empty;
        return $"'{(line.Length <= 40 ? line : line[..(char.IsHighSurrogate(line[36]) ? 36 : 37)] + "...")}'";
    }

    [GeneratedRegex(@"^[0-9]{1,12}(\.[0-9]{1,15})?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainNumber();

    [GeneratedRegex(@"^[1-9][0-9]{0,2}\.[0-9]{3}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EitherWay();

    [GeneratedRegex(@"^\s*([0-9]{1,4})\s*(?:days?|d)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Days();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Spaces();

    /// <summary>What is pointed out, by kind: a sheet with five hundred odd prices gives one remark and not five hundred.</summary>
    private sealed class Remarks
    {
        public List<string> Prices { get; } = [];

        public List<string> Rounded { get; } = [];

        public List<string> Currencies { get; } = [];

        public List<string> TwoCurrencies { get; } = [];

        public List<string> NoCurrency { get; } = [];

        public List<string> Deliveries { get; } = [];

        public List<string> Cut { get; } = [];

        public List<string> Strange { get; } = [];

        public List<string> Twice { get; } = [];

        public List<string> Extra { get; } = [];

        public List<QuotationNote> ToNotes(string? askedCurrency)
        {
            var notes = new List<QuotationNote>();
            void Add(List<string> named, string code, Func<string, string> words)
            {
                if (named.Count > 0)
                {
                    notes.Add(new QuotationNote(code, words(Listed([.. named.Distinct()]))));
                }
            }

            Add(Prices, QuotationNoteCodes.PriceNotANumber, items => $"The price is not a plain number, so it was left empty: {items}.");
            Add(Rounded, QuotationNoteCodes.PriceRounded, items => $"The price has more than four decimals and was rounded: {items}.");
            Add(Currencies, QuotationNoteCodes.CurrencyUnknown, items => $"The currency is not a currency code, so it was left empty: {items}.");
            Add(TwoCurrencies, QuotationNoteCodes.CurrencyUnclear, items => $"The price is shown in another currency than the one beside it, so the currency was left empty: {items}.");
            Add(
                NoCurrency,
                askedCurrency is null ? QuotationNoteCodes.CurrencyMissing : QuotationNoteCodes.CurrencyAssumed,
                items => askedCurrency is null
                    ? $"The supplier gave no currency, and none was asked for, so it was left empty: {items}."
                    : $"The supplier gave no currency. {askedCurrency}, which was asked for, was taken: {items}.");
            Add(Deliveries, QuotationNoteCodes.DeliveryNotANumber, items => $"The delivery time is not a number of days, so it was left empty: {items}.");
            Add(Cut, QuotationNoteCodes.TextCut, items => $"What the supplier wrote is longer than can be kept and was cut. The whole of it is in the file: {items}.");
            Add(Twice, QuotationNoteCodes.ItemTwice, items => $"The sheet answers an item more than once, so nothing was taken for it: {items}.");
            Add(Strange, QuotationNoteCodes.RowNotAsked, rows => $"The sheet has rows whose number and item are not what was asked for, and nothing was taken from them: {rows}.");
            Add(Extra, QuotationNoteCodes.RowWithoutItem, rows => $"The sheet has prices that belong to no item. Look at them in the file: {rows}.");
            return notes;
        }

    }
}

/// <summary>The stable codes of what is pointed out about a sheet or a mail, for a screen to switch on.</summary>
public static class QuotationNoteCodes
{
    // About a sheet, item by item.
    public const string PriceNotANumber = "price_not_a_number";
    public const string PriceRounded = "price_rounded";
    public const string CurrencyUnknown = "currency_unknown";
    public const string CurrencyUnclear = "currency_unclear";
    public const string CurrencyMissing = "currency_missing";
    public const string CurrencyAssumed = "currency_assumed";
    public const string DeliveryNotANumber = "delivery_not_a_number";
    public const string TextCut = "text_cut";
    public const string ItemTwice = "item_twice";
    public const string RowNotAsked = "row_not_asked";
    public const string RowWithoutItem = "row_without_item";
    public const string KeptFromBefore = "kept_from_before";

    // About a mail, and what came with it.
    public const string FileNotKept = "file_not_kept";
    public const string PicturesInText = "pictures_in_text";
    public const string SheetOfAnotherVersion = "sheet_of_another_version";
    public const string SheetOfAnother = "sheet_of_another";
    public const string SheetWithoutPrices = "sheet_without_prices";
    public const string PricesNotTaken = "prices_not_taken";
    public const string VersionUnknown = "version_unknown";
    public const string FromJunk = "from_junk";
}
