using MigraDoc.DocumentObjectModel;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>The text of a PDF written with MigraDoc: what it takes to put a customer's or a person's wording into a table cell safely.</summary>
internal static class PdfText
{
    /// <summary>The number of characters that fit across a cell of this width, at the size the tables are written in, with a margin: used to cut a word that would be drawn over the next column.</summary>
    public static int WrapAt(double widthCentimeters, double fontSize = 8) => Math.Max(6, (int)(widthCentimeters * 4.3 * 8 / fontSize));

    /// <summary>
    /// Text into a paragraph, one line break for each line of the text, and nothing a PDF could not hold. A word longer than <paramref name="wrapAt"/> characters (an item ID, a part number) is cut
    /// into pieces on lines of their own, because a table cell does not break a word and the rest of it would be drawn over the next column.
    /// </summary>
    public static void Add(Paragraph paragraph, string? text, bool bold = false, int? wrapAt = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var normal = text.ReplaceLineEndings("\n");
        var broken = wrapAt is { } at ? string.Join('\n', normal.Split('\n').Select(line => BreakLongWords(line, at))) : normal;
        var lines = broken.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0)
            {
                paragraph.AddLineBreak();
            }

            var clean = new string([.. lines[index].Where(character => !char.IsControl(character) || character == '\t')]).Replace('\t', ' ');
            var run = paragraph.AddFormattedText(clean);

            // Bold only when asked: a run that says "not bold" would undo the bold of the paragraph it is in (a title, the company's name).
            if (bold)
            {
                run.Bold = true;
            }
        }
    }

    public static string BreakLongWords(string line, int at) =>
        string.Join(' ', line.Split(' ').Select(word => word.Length <= at ? word : string.Join('\n', Enumerable.Range(0, (word.Length + at - 1) / at).Select(index => word.Substring(index * at, Math.Min(at, word.Length - (index * at)))))));
}
