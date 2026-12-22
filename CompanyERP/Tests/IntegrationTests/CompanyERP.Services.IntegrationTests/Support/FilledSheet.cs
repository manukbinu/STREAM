using System.Globalization;
using CompanyERP.Administration.Domain.Operations;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>Our own sheet as a supplier sends it back: the very file that was sent, with something written into the columns of the answer.</summary>
internal static class FilledSheet
{
    /// <summary>The sheet with these unit prices for its items, from the first row down (null for no answer), each in this currency (null: the currency is left out).</summary>
    public static byte[] Priced(byte[] sheet, IReadOnlyList<decimal?> prices, string? currency = "USD") =>
        Write(sheet, (number, at) => at < prices.Count && prices[at] is { } price
            ? new Dictionary<string, object?> { [EnquirySheetNames.UnitPrice] = price, [EnquirySheetNames.Currency] = currency }
            : []);

    /// <summary>A number as Excel keeps "€12.50" or "15%": the number alone, and beside it how it is to be shown.</summary>
    /// <param name="Format">The format, as Excel writes one; null for one of its own, by its number.</param>
    public sealed record Shown(decimal Value, string? Format, uint OwnFormat = 0);

    /// <summary>The sheet with whatever is given for an item, by its number and the heading of the column. A value is text, a number, or a number that is <see cref="Shown"/> in some way.</summary>
    public static byte[] Of(byte[] sheet, IReadOnlyDictionary<int, Dictionary<string, object?>> answers) =>
        Write(sheet, (number, _) => answers.GetValueOrDefault(number) ?? []);

    /// <summary>
    /// The sheet as a spreadsheet program leaves it when somebody opens it, works on it and saves it: the texts are kept in a list of their own and only pointed to, and the rows of the items may stand in
    /// another order, or be fewer.
    /// </summary>
    /// <param name="order">The rows of the items as they shall stand, by the place they had (0 is the first).</param>
    public static byte[] SavedAgain(byte[] sheet, params int[] order)
    {
        using var stream = new MemoryStream();
        stream.Write(sheet);
        using (var book = SpreadsheetDocument.Open(stream, isEditable: true))
        {
            var part = book.WorkbookPart!.WorksheetParts.Single();
            var data = part.Worksheet!.Descendants<SheetData>().Single();
            var rows = data.Elements<Row>().ToList();
            var first = rows.FindIndex(row => row.Elements<Cell>().FirstOrDefault() is { } cell && TextOf(cell) == EnquirySheetNames.Number) + 1;
            var items = rows.Skip(first).TakeWhile(row => int.TryParse(row.Elements<Cell>().FirstOrDefault()?.CellValue?.Text, NumberStyles.None, CultureInfo.InvariantCulture, out _)).ToList();
            var after = rows.Skip(first + items.Count).ToList();
            foreach (var row in rows.Skip(first))
            {
                row.Remove();
            }

            var number = (uint)first;
            foreach (var row in order.Select(place => items[place]).Concat(after))
            {
                row.RowIndex = ++number;
                foreach (var cell in row.Elements<Cell>())
                {
                    cell.CellReference = ColumnOf(cell) + number.ToString(CultureInfo.InvariantCulture);
                }

                data.Append(row);
            }

            // Where cells were joined below the table no longer holds once rows are gone, and nothing reads it.
            part.Worksheet.Elements<MergeCells>().ToList().ForEach(merges => merges.Remove());

            var texts = new SharedStringTable();
            foreach (var cell in part.Worksheet.Descendants<Cell>().Where(cell => cell.InlineString is not null))
            {
                texts.Append(new SharedStringItem(new Text(cell.InlineString!.InnerText) { Space = SpaceProcessingModeValues.Preserve }));
                cell.InlineString = null;
                cell.DataType = CellValues.SharedString;
                cell.CellValue = new CellValue((texts.ChildElements.Count - 1).ToString(CultureInfo.InvariantCulture));
            }

            book.WorkbookPart.AddNewPart<SharedStringTablePart>().SharedStringTable = texts;
            part.Worksheet.Save();
        }

        return stream.ToArray();
    }

    private static byte[] Write(byte[] sheet, Func<int, int, Dictionary<string, object?>> answersOf)
    {
        using var stream = new MemoryStream();
        stream.Write(sheet);
        using (var book = SpreadsheetDocument.Open(stream, isEditable: true))
        {
            var part = book.WorkbookPart!.WorksheetParts.Single();
            var rows = part.Worksheet!.Descendants<Row>().ToList();
            var heading = rows.FindIndex(row => row.Elements<Cell>().FirstOrDefault() is { } first && TextOf(first) == EnquirySheetNames.Number);
            var columns = rows[heading].Elements<Cell>().ToDictionary(TextOf, ColumnOf);

            var at = 0;
            foreach (var row in rows.Skip(heading + 1))
            {
                if (!int.TryParse(row.Elements<Cell>().FirstOrDefault()?.CellValue?.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    break;
                }

                foreach (var (column, value) in answersOf(number, at++))
                {
                    var cell = row.Elements<Cell>().Single(candidate => ColumnOf(candidate) == columns[column]);
                    cell.RemoveAllChildren();
                    switch (value)
                    {
                        case null:
                            cell.DataType = null;
                            break;
                        case string text:
                            cell.DataType = CellValues.InlineString;
                            cell.InlineString = new InlineString(new Text(text));
                            break;
                        case Shown shown:
                            cell.DataType = CellValues.Number;
                            cell.CellValue = new CellValue(shown.Value.ToString(CultureInfo.InvariantCulture));
                            cell.StyleIndex = StyleOf(book.WorkbookPart.WorkbookStylesPart!.Stylesheet!, cell.StyleIndex?.Value ?? 0, shown);
                            break;
                        default:
                            cell.DataType = CellValues.Number;
                            cell.CellValue = new CellValue(Convert.ToString(value, CultureInfo.InvariantCulture)!);
                            break;
                    }
                }
            }

            part.Worksheet.Save();
        }

        return stream.ToArray();
    }

    /// <summary>A style like the one the cell has, that shows a number in this way.</summary>
    private static uint StyleOf(Stylesheet styles, uint like, Shown shown)
    {
        var id = shown.OwnFormat;
        if (shown.Format is { } format)
        {
            styles.NumberingFormats ??= new NumberingFormats();
            id = styles.NumberingFormats.Elements<NumberingFormat>().Select(known => known.NumberFormatId!.Value).Append(163u).Max() + 1;
            styles.NumberingFormats.Append(new NumberingFormat { NumberFormatId = id, FormatCode = format });
        }

        var style = (CellFormat)styles.CellFormats!.Elements<CellFormat>().ElementAt((int)like).CloneNode(deep: true);
        style.NumberFormatId = id;
        style.ApplyNumberFormat = true;
        styles.CellFormats.Append(style);
        return (uint)styles.CellFormats.Elements<CellFormat>().Count() - 1;
    }

    private static string TextOf(Cell cell) => cell.InlineString?.InnerText ?? cell.CellValue?.Text ?? string.Empty;

    private static string ColumnOf(Cell cell) => new([.. cell.CellReference!.Value!.TakeWhile(char.IsAsciiLetter)]);
}
