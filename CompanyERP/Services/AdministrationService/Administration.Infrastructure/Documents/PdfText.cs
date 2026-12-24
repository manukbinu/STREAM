using System.Collections.Concurrent;
using System.Text;
using MigraDoc.DocumentObjectModel;
using PdfSharp.Drawing;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>The text of a PDF written with MigraDoc: what it takes to put a customer's or a person's wording into a table cell safely, and how wide the columns of a table are.</summary>
internal static class PdfText
{
    /// <summary>The size the tables are written in, in points.</summary>
    public const double TableFontSize = 8;

    /// <summary>How wide a table can be, in centimetres: an A4 page on its side with a margin of 1.5 cm left and right.</summary>
    public const double PageWidth = 26.7;

    // What MigraDoc keeps free inside a cell, in centimetres: 1.2 mm at each side.
    private const double CellPadding = 0.24;

    private static readonly Lock Gate = new();
    private static readonly ConcurrentDictionary<(Rune Letter, bool Bold), double> LetterWidths = new();
    private static XGraphics? ruler;

    /// <summary>
    /// Text into a paragraph, one line break for each line of the text, and nothing a PDF could not hold. For a table it is told how wide the cell is: a word that is wider than that (a long item ID, a part
    /// number) is cut into pieces on lines of their own, because a cell does not break a word and the rest of it would be drawn over the next column.
    /// </summary>
    /// <param name="cellWidth">The width of the cell in centimetres, for text that goes into a table written in <see cref="TableFontSize"/>.</param>
    public static void Add(Paragraph paragraph, string? text, bool bold = false, double? cellWidth = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(Clean);
        var first = true;
        foreach (var line in cellWidth is { } width ? lines.SelectMany(line => Fitting(line, width, bold)) : lines)
        {
            if (!first)
            {
                paragraph.AddLineBreak();
            }

            first = false;
            var run = paragraph.AddFormattedText(line);

            // Bold only when asked: a run that says "not bold" would undo the bold of the paragraph it is in (a title, the company's name).
            if (bold)
            {
                run.Bold = true;
            }
        }
    }

    /// <summary>
    /// A long text in pieces that each take at most so many lines in a cell of this width, cut between words. A row of a table is never broken over two pages, so a text that may be longer than a page is written
    /// in several rows.
    /// </summary>
    /// <param name="cellWidth">The width of the cell in centimetres, for text written in <see cref="TableFontSize"/>.</param>
    public static IReadOnlyList<string> Pieces(string? text, double cellWidth, int mostLines) =>
        string.IsNullOrEmpty(text)
            ? []
            : [.. text.ReplaceLineEndings("\n").Split('\n')
                .Select(Clean)
                .SelectMany(line => Fitting(line, cellWidth, bold: false))
                .SelectMany(line => Wrapped(line, cellWidth - CellPadding))
                .Chunk(mostLines)
                .Select(lines => string.Concat(lines.Select((line, place) => place == 0 ? line.Text : line.Begins ? $"\n{line.Text}" : $" {line.Text}")))];

    /// <summary>The page shared out among the columns of a table by their weights, with no column narrower than the longest word of its heading.</summary>
    /// <param name="columns">The headings, which are written in bold, and the weights.</param>
    /// <returns>The widths in centimetres. Together they are <see cref="PageWidth"/>.</returns>
    public static double[] ColumnWidths(IReadOnlyList<(string Heading, double Weight)> columns)
    {
        var least = columns.Select(column => LongestWord(column.Heading, bold: true) + CellPadding).ToArray();
        var widths = Shared(columns, []);
        if (least.Sum() > PageWidth)
        {
            // More headings than the page has room for: the weights alone say what each gets, and a heading that does not fit is cut like any other word.
            return widths;
        }

        // A column that gets less than its heading needs is given that, and the others share what is left; which may leave another too narrow, so it is done until none is.
        var settled = new Dictionary<int, double>();
        while (Enumerable.Range(0, columns.Count).Where(index => widths[index] < least[index]).ToList() is { Count: > 0 } narrow)
        {
            narrow.ForEach(index => settled[index] = least[index]);
            widths = Shared(columns, settled);
        }

        return widths;
    }

    private static double[] Shared(IReadOnlyList<(string Heading, double Weight)> columns, Dictionary<int, double> settled)
    {
        var left = PageWidth - settled.Values.Sum();
        var weights = columns.Where((_, index) => !settled.ContainsKey(index)).Sum(column => column.Weight);
        return [.. columns.Select((column, index) => settled.TryGetValue(index, out var width) ? width : left * column.Weight / weights)];
    }

    private static string Clean(string line) => new string([.. line.Where(character => !char.IsControl(character) || character == '\t')]).Replace('\t', ' ');

    /// <summary>The line in the pieces that fit a cell of this width. MigraDoc itself goes on to a next line at a space and after a hyphen, and nowhere else, so a cut is only made in what lies between them.</summary>
    private static IEnumerable<string> Fitting(string line, double cellWidth, bool bold)
    {
        var room = cellWidth - CellPadding;
        var (start, at, word) = (0, 0, 0d);
        foreach (var letter in line.EnumerateRunes())
        {
            var wide = WidthOf(letter, bold);
            if (letter.Value != ' ' && word > 0 && word + wide > room)
            {
                yield return line[start..at];
                (start, word) = (at, 0);
            }

            at += letter.Utf16SequenceLength;
            word = letter.Value is ' ' or '-' ? 0 : word + wide;
        }

        yield return line[start..];
    }

    /// <summary>The line as it goes over the lines of a cell: what stands in each, and whether it begins there.</summary>
    private static IEnumerable<(string Text, bool Begins)> Wrapped(string line, double room)
    {
        var space = WidthOf(new Rune(' '), bold: false);
        var (held, filled, begins) = (new StringBuilder(), 0d, true);
        foreach (var word in line.Split(' '))
        {
            var wide = word.EnumerateRunes().Sum(letter => WidthOf(letter, bold: false));
            if (held.Length > 0 && filled + space + wide > room)
            {
                yield return (held.ToString(), begins);
                held.Clear();
                (filled, begins) = (0, false);
            }

            if (held.Length > 0)
            {
                held.Append(' ');
                filled += space;
            }

            held.Append(word);
            filled += wide;
        }

        yield return (held.ToString(), begins);
    }

    private static double LongestWord(string text, bool bold)
    {
        var (longest, word) = (0d, 0d);
        foreach (var letter in text.EnumerateRunes())
        {
            word += letter.Value == ' ' ? 0 : WidthOf(letter, bold);
            longest = Math.Max(longest, word);
            word = letter.Value is ' ' or '-' ? 0 : word;
        }

        return longest;
    }

    /// <summary>How wide a letter is in a table, in centimetres. PDFsharp puts letters side by side and moves none of them closer together, so a word is as wide as its letters are.</summary>
    private static double WidthOf(Rune letter, bool bold) => LetterWidths.GetOrAdd((letter, bold), static key =>
    {
        PdfFonts.Install();
        lock (Gate)
        {
            ruler ??= XGraphics.CreateMeasureContext(new XSize(1000, 1000), XGraphicsUnit.Point, XPageDirection.Downwards);
            var font = new XFont(PdfFonts.FamilyName, TableFontSize, key.Bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
            return Unit.FromPoint(ruler.MeasureString(key.Letter.ToString(), font).Width).Centimeter;
        }
    });
}
