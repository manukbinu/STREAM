using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>
/// Writes a printed or exported page (docs/adr/0050): the company's letterhead, the title, the facts and notes, and the table, as an Excel workbook (numbers as numbers, the headings kept in view, one
/// page wide when printed) and as a PDF (landscape A4, the headings on every page, the page count in the footer). The words of every cell are the words of the screen.
/// </summary>
internal sealed class TableDocumentWriter : ITableDocumentWriter
{
    public byte[] Xlsx(TableDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var book = new ExcelSheet();
        var columns = Math.Max(document.Columns.Count, 2);
        for (var column = 0; column < document.Columns.Count; column++)
        {
            book.Width(column, Math.Clamp(document.Columns[column].Weight * 14, 8, 52));
        }

        var last = columns - 1;
        var row = book.AddRow(24, ExcelCell.Of(document.CompanyName, ExcelStyle.Title));
        book.Merge(row, 0, last);
        foreach (var line in document.CompanyLines)
        {
            row = book.AddRow(ExcelCell.Of(line, ExcelStyle.Small));
            book.Merge(row, 0, last);
        }

        book.AddBlankRow();
        row = book.AddRow(20, ExcelCell.Of(document.Title, ExcelStyle.Title));
        book.Merge(row, 0, last);
        foreach (var fact in document.Facts)
        {
            row = book.AddRow(ExcelCell.Of(fact.Label, ExcelStyle.Bold), ExcelCell.Of(fact.Value, ExcelStyle.Note));
        }

        foreach (var note in document.Notes)
        {
            row = book.AddRow(ExcelCell.Of(note, ExcelStyle.Small));
            book.Merge(row, 0, last);
        }

        row = book.AddRow(ExcelCell.Of($"Prepared by {document.PreparedBy} on {document.PreparedOn.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}", ExcelStyle.Small));
        book.Merge(row, 0, last);
        book.AddBlankRow();

        var headerRow = book.AddRow(30, [.. document.Columns.Select(column => ExcelCell.Of(column.Heading, ExcelStyle.Header))]);
        foreach (var values in document.Rows)
        {
            book.AddRow([.. document.Columns.Select((column, index) => Cell(column, index < values.Count ? values[index] : string.Empty, isTotal: false))]);
        }

        foreach (var values in document.Totals ?? [])
        {
            book.AddRow([.. document.Columns.Select((column, index) => Cell(column, index < values.Count ? values[index] : string.Empty, isTotal: true))]);
        }

        return book.ToBytes(SheetName(document.Title), frozenRows: headerRow);
    }

    /// <summary>A number is written as a number, and shown with the decimals its words have.</summary>
    private static ExcelCell Cell(TableColumn column, string text, bool isTotal) =>
        column.IsNumber && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            ? ExcelCell.Of(number, ExcelStyle.NumberOf(number.Scale, isTotal))
            : ExcelCell.Of(text, isTotal ? ExcelStyle.Total : ExcelStyle.Cell);

    /// <summary>A sheet's name: at most 31 characters and none of <c>: \ / ? * [ ]</c>.</summary>
    private static string SheetName(string title)
    {
        var clean = new string([.. title.Select(character => character is ':' or '\\' or '/' or '?' or '*' or '[' or ']' ? ' ' : character)]).Trim();
        return clean.Length == 0 ? "Sheet" : clean.Length <= 31 ? clean : clean[..31];
    }

    public byte[] Pdf(TableDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfFonts.Install();

        var pdf = new Document();
        pdf.Info.Title = document.Title;
        pdf.Info.Author = document.CompanyName;
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = PdfFonts.FamilyName;
        normal.Font.Size = 8.5;

        var section = pdf.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.4);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.6);

        var name = section.AddParagraph();
        name.Format.Font.Size = 14;
        name.Format.Font.Bold = true;
        PdfText.Add(name, document.CompanyName);
        foreach (var line in document.CompanyLines)
        {
            var paragraph = section.AddParagraph();
            paragraph.Format.Font.Size = 8;
            paragraph.Format.Font.Color = Colors.DimGray;
            PdfText.Add(paragraph, line);
        }

        var title = section.AddParagraph();
        title.Format.SpaceBefore = Unit.FromCentimeter(0.4);
        title.Format.SpaceAfter = Unit.FromCentimeter(0.2);
        title.Format.Font.Size = 13;
        title.Format.Font.Bold = true;
        PdfText.Add(title, document.Title);

        if (document.Facts.Count > 0)
        {
            var facts = section.AddTable();
            facts.AddColumn(Unit.FromCentimeter(4.5));
            facts.AddColumn(Unit.FromCentimeter(16));
            foreach (var fact in document.Facts)
            {
                var row = facts.AddRow();
                PdfText.Add(row.Cells[0].AddParagraph(), fact.Label, bold: true);
                PdfText.Add(row.Cells[1].AddParagraph(), fact.Value);
            }

            section.AddParagraph().Format.SpaceAfter = Unit.FromCentimeter(0.15);
        }

        foreach (var note in document.Notes)
        {
            var paragraph = section.AddParagraph();
            paragraph.Format.Font.Size = 8;
            paragraph.Format.Font.Color = Colors.DimGray;
            PdfText.Add(paragraph, note);
        }

        var prepared = section.AddParagraph();
        prepared.Format.SpaceAfter = Unit.FromCentimeter(0.25);
        prepared.Format.Font.Size = 8;
        prepared.Format.Font.Color = Colors.DimGray;
        PdfText.Add(prepared, $"Prepared by {document.PreparedBy} on {document.PreparedOn.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}");

        var widths = PdfText.ColumnWidths([.. document.Columns.Select(column => (column.Heading, column.Weight))]);
        var table = section.AddTable();
        table.Borders.Width = 0.4;
        table.Borders.Color = Colors.Gray;
        table.Format.Font.Size = PdfText.TableFontSize;
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        var headings = table.AddRow();
        headings.HeadingFormat = true;
        headings.Shading.Color = Color.FromRgb(0xE3, 0xEA, 0xF3);
        headings.VerticalAlignment = VerticalAlignment.Center;
        for (var column = 0; column < document.Columns.Count; column++)
        {
            PdfText.Add(headings.Cells[column].AddParagraph(), document.Columns[column].Heading, bold: true, cellWidth: widths[column]);
        }

        foreach (var (values, isTotal) in document.Rows.Select(values => (values, false)).Concat((document.Totals ?? []).Select(values => (values, true))))
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            if (isTotal)
            {
                row.Shading.Color = headings.Shading.Color;
            }

            for (var column = 0; column < document.Columns.Count; column++)
            {
                var paragraph = row.Cells[column].AddParagraph();
                if (document.Columns[column].IsNumber)
                {
                    paragraph.Format.Alignment = ParagraphAlignment.Right;
                }

                PdfText.Add(paragraph, column < values.Count ? values[column] : string.Empty, bold: isTotal, cellWidth: widths[column]);
            }
        }

        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Colors.DimGray;
        footer.AddText($"{document.Title}  ·  {document.CompanyName}  ·  Page ");
        footer.AddPageField();
        footer.AddText(" of ");
        footer.AddNumPagesField();

        var renderer = new PdfDocumentRenderer { Document = pdf };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }
}

/// <summary>How many rows a list may have to be printed or exported at once, under <c>Exports:MaxRows</c> in configuration (10,000 unless it says otherwise).</summary>
internal sealed class ExportLimits(Microsoft.Extensions.Configuration.IConfiguration configuration) : IExportLimits
{
    public const int Default = 10_000;

    public int MaxRows => int.TryParse(configuration["Exports:MaxRows"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : Default;
}
