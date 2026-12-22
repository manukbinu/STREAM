using System.Globalization;
using System.IO.Compression;
using System.Text;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.SharedKernel.Results;
using ExcelDataReader;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>
/// Opens a customer's PDF or Excel file with the libraries that read them (PdfPig and ExcelDataReader) and hands back the neutral form. A customer's file is somebody else's: it is
/// read inside limits (pages, sheets, rows, columns, the size of a workbook once unpacked, and the time it takes), on a thread of its own so that a file that never ends cannot hold a
/// request, and whatever goes wrong comes back as a failed result.
/// </summary>
internal sealed class SourceDocumentLoader : ISourceDocumentLoader
{
    private const string Pdf = "application/pdf";
    private const string Xls = "application/vnd.ms-excel";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    internal const int MaxPages = 100;
    internal const int MaxSheets = 30;
    internal const int MaxRows = 5_000;
    internal const int MaxColumns = 80;
    internal const int MaxCellLength = 20_000;
    internal const long MaxCells = 400_000;
    internal const long MaxUnpackedBytes = 200L * 1024 * 1024;

    static SourceDocumentLoader()
    {
        // The old Excel format (.xls) keeps its text in code pages that .NET does not know until they are registered.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Raised inside the reading thread when a limit is passed; becomes <see cref="SourceDocumentErrors.TooLarge"/>.</summary>
    private sealed class TooLargeException : Exception;

    public Task<Result<SourceDocument>> LoadAsync(string fileName, string contentType, byte[] content, CancellationToken cancellationToken) =>
        LoadAsync(fileName, contentType, content, SourceLimits.Rfq, cancellationToken);

    public async Task<Result<SourceDocument>> LoadAsync(string fileName, string contentType, byte[] content, SourceLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);

        if (contentType is not (Pdf or Xls or Xlsx))
        {
            return SourceDocumentErrors.NotSupported(fileName);
        }

        try
        {
            // The libraries are synchronous. They run on a thread of the pool, and the request stops waiting for them after the limit (what they were doing ends with them).
            var work = Task.Run(() => contentType == Pdf ? ReadPdf(fileName, content) : ReadWorkbook(fileName, contentType, content, limits), CancellationToken.None);
            return await work.WaitAsync(limits.TimeLimit, cancellationToken);
        }
        catch (TimeoutException)
        {
            return SourceDocumentErrors.TakesTooLong(fileName);
        }
        catch (TooLargeException)
        {
            return SourceDocumentErrors.TooLarge(fileName);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A damaged file, a protected one, one the library cannot make sense of: what it says is no use to a person, and may say what is in the file.
            return SourceDocumentErrors.Unreadable(fileName);
        }
    }

    private static SourceDocument ReadPdf(string fileName, byte[] content)
    {
        using var document = PdfDocument.Open(content, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
        if (document.NumberOfPages > MaxPages)
        {
            throw new TooLargeException();
        }

        var pages = new List<SourcePage>();
        foreach (var page in document.GetPages())
        {
            pages.Add(new SourcePage(LinesOf(page)));
        }

        return SourceDocument.Pdf(fileName, pages);
    }

    /// <summary>The words of a page grouped into lines, top to bottom and left to right: the words whose middles are close enough to one another in height are one line.</summary>
    private static List<string> LinesOf(Page page)
    {
        var lines = new List<(double Middle, List<Word> Words)>();
        foreach (var word in page.GetWords().OrderByDescending(word => Middle(word)).ThenBy(word => word.BoundingBox.Left))
        {
            var middle = Middle(word);
            var tolerance = Math.Max(2, word.BoundingBox.Height * 0.5);
            var line = lines.FindIndex(candidate => Math.Abs(candidate.Middle - middle) < tolerance);
            if (line < 0)
            {
                lines.Add((middle, [word]));
            }
            else
            {
                lines[line].Words.Add(word);
            }
        }

        return [.. lines.Select(line => string.Join(' ', line.Words.OrderBy(word => word.BoundingBox.Left).Select(word => word.Text)))];
    }

    private static double Middle(Word word) => (word.BoundingBox.Top + word.BoundingBox.Bottom) / 2;

    private static SourceDocument ReadWorkbook(string fileName, string contentType, byte[] content, SourceLimits limits)
    {
        // A workbook of the new format is a zip: one that unpacks to more than any RFQ could is not read.
        if (contentType == Xlsx)
        {
            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
            if (archive.Entries.Sum(entry => entry.Length) > MaxUnpackedBytes)
            {
                throw new TooLargeException();
            }
        }

        using var stream = new MemoryStream(content, writable: false);
        using var reader = ExcelReaderFactory.CreateReader(stream, new ExcelReaderConfiguration { FallbackEncoding = Encoding.GetEncoding(1252) });

        var sheets = new List<SourceSheet>();
        long cells = 0;
        do
        {
            if (sheets.Count >= MaxSheets)
            {
                throw new TooLargeException();
            }

            var rows = new List<IReadOnlyList<SourceCell>>();
            while (reader.Read())
            {
                if (rows.Count >= limits.MaxRows)
                {
                    throw new TooLargeException();
                }

                var columns = Math.Min(reader.FieldCount, limits.MaxColumns);
                var row = new SourceCell[columns];
                for (var column = 0; column < columns; column++)
                {
                    var cell = CellOf(reader.GetValue(column));
                    row[column] = cell.Number is null ? cell : cell with { Sign = SignOf(reader, column) };
                }

                cells += columns;
                if (cells > limits.MaxCells)
                {
                    throw new TooLargeException();
                }

                rows.Add(row);
            }

            sheets.Add(new SourceSheet(reader.Name ?? string.Empty, rows));
        }
        while (reader.NextResult());

        return SourceDocument.Workbook(fileName, sheets);
    }

    /// <summary>
    /// What the cell shows beside its number. Excel's own formats 41 to 44 are two pairs, one without and one with the currency (ECMA-376, 18.8.30). A file that Excel saves writes them out; where one does
    /// not, the library has each pair the wrong way round, and the comma style would be taken for dollars.
    /// </summary>
    private static string? SignOf(IExcelDataReader reader, int column)
    {
#pragma warning disable CA1305 // Asked for a culture, the library would put that culture's currency into Excel's own formats. It is the file's that counts.
        var sign = NumberFormatSign.Of(reader.GetNumberFormatString(column));
#pragma warning restore CA1305
        return reader.GetNumberFormatIndex(column) switch
        {
            41 or 43 => null,
            42 or 44 => sign ?? "$",
            _ => sign,
        };
    }

    private static SourceCell CellOf(object? value)
    {
        switch (value)
        {
            case null:
                return SourceCell.Empty;
            case DateTime moment:
                // The day: what a time zone did to the time of day is nobody's information.
                return new SourceCell(moment.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), Date: DateOnly.FromDateTime(moment));
            case double number:
                return new SourceCell(Limit(number.ToString("0.###############", CultureInfo.InvariantCulture)), Number: ToDecimal(number));
            case int integer:
                return new SourceCell(integer.ToString(CultureInfo.InvariantCulture), Number: integer);
            case bool flag:
                return new SourceCell(flag ? "TRUE" : "FALSE");
            default:
                return new SourceCell(Limit(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty));
        }
    }

    private static decimal? ToDecimal(double number) =>
        double.IsFinite(number) && Math.Abs(number) < (double)decimal.MaxValue / 2 ? (decimal)number : null;

    /// <summary>A cell of a customer's sheet can hold a book; what a reader looks at is a line or a few.</summary>
    private static string Limit(string text) => text.Length <= MaxCellLength ? text : text[..MaxCellLength];
}
