using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>
/// Writes the sheet of an enquiry (docs/adr/0049): the company's letterhead, our RFQ number, the supplier's ID and the day to reply by, the items it is asked about, and, in the Excel file, empty
/// shaded columns for the answer (unit price, currency, delivery time, country of origin, what is offered, deviations). The PDF is for reading and printing, with one blank column for the answer.
/// The two files say the same; neither carries anything about the customer.
/// </summary>
internal sealed class EnquirySheetWriter : IEnquirySheetWriter
{
    private static readonly string[] ItemColumns = ["#", "Our item ID", "Description", "Specification", "Manufacturer", "Part number", "Quantity", "Unit", "Needed by"];
    private static readonly string[] AnswerColumns = ["Unit price", "Currency", "Delivery time (days)", "Country of origin", "Manufacturer offered", "Part number offered", "Deviation / remarks"];
    private static readonly double[] ExcelWidths = [5, 14, 38, 44, 18, 18, 10, 8, 13, 12, 10, 12, 16, 18, 18, 30];

    private const string Instruction = "Please fill in the shaded columns, and send this file back quoting the RFQ number.";

    public byte[] Xlsx(EnquirySheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        var book = new ExcelSheet();
        for (var column = 0; column < ExcelWidths.Length; column++)
        {
            book.Width(column, ExcelWidths[column]);
        }

        var last = ItemColumns.Length + AnswerColumns.Length - 1;
        var row = book.AddRow(24, ExcelCell.Of(sheet.CompanyName, ExcelStyle.Title));
        book.Merge(row, 0, last);
        foreach (var line in sheet.CompanyLines)
        {
            row = book.AddRow(ExcelCell.Of(line, ExcelStyle.Small));
            book.Merge(row, 0, last);
        }

        book.AddBlankRow();
        row = book.AddRow(20, ExcelCell.Of("REQUEST FOR QUOTATION", ExcelStyle.Title));
        book.Merge(row, 0, last);

        var facts = Facts(sheet);
        foreach (var (label, value) in facts)
        {
            book.AddRow(ExcelCell.Of(label, ExcelStyle.Bold), ExcelCell.Empty(ExcelStyle.Plain), ExcelCell.Of(value));
        }

        book.AddBlankRow();
        var header = ItemColumns.Select(name => ExcelCell.Of(name, ExcelStyle.Header)).Concat(AnswerColumns.Select(name => ExcelCell.Of(name, ExcelStyle.Header))).ToArray();
        var headerRow = book.AddRow(32, header);

        foreach (var line in sheet.Lines)
        {
            ExcelCell[] cells =
            [
                ExcelCell.Of(line.Number, ExcelStyle.Number),
                ExcelCell.Of(line.ItemCode, ExcelStyle.Cell),
                ExcelCell.Of(line.Description, ExcelStyle.Cell),
                ExcelCell.Of(line.Specification, ExcelStyle.Cell),
                ExcelCell.Of(line.Manufacturer, ExcelStyle.Cell),
                ExcelCell.Of(line.PartNumber, ExcelStyle.Cell),
                ExcelCell.Of(line.Quantity),
                ExcelCell.Of(line.Unit, ExcelStyle.Cell),
                line.NeededBy is { } due ? ExcelCell.Of(due) : ExcelCell.Empty(ExcelStyle.Cell),
                .. Enumerable.Range(0, AnswerColumns.Length).Select(_ => ExcelCell.Empty(ExcelStyle.Answer)),
            ];
            book.AddRow(cells);
        }

        book.AddBlankRow();
        row = book.AddRow(ExcelCell.Of(Instruction, ExcelStyle.Note));
        book.Merge(row, 0, last);

        return book.ToBytes("Enquiry", frozenRows: headerRow);
    }

    public byte[] Pdf(EnquirySheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        PdfFonts.Install();

        var document = new Document();
        document.Info.Title = $"Request for quotation {sheet.RfqNumber}";
        document.Info.Author = sheet.CompanyName;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = PdfFonts.FamilyName;
        normal.Font.Size = 8.5;

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.4);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.6);

        var name = section.AddParagraph();
        name.Format.Font.Size = 15;
        name.Format.Font.Bold = true;
        PdfText.Add(name, sheet.CompanyName);
        foreach (var line in sheet.CompanyLines)
        {
            var paragraph = section.AddParagraph();
            paragraph.Format.Font.Size = 8;
            paragraph.Format.Font.Color = Colors.DimGray;
            PdfText.Add(paragraph, line);
        }

        var title = section.AddParagraph();
        title.Format.SpaceBefore = Unit.FromCentimeter(0.5);
        title.Format.SpaceAfter = Unit.FromCentimeter(0.25);
        title.Format.Font.Size = 13;
        title.Format.Font.Bold = true;
        PdfText.Add(title, "REQUEST FOR QUOTATION");

        var facts = section.AddTable();
        facts.AddColumn(Unit.FromCentimeter(4));
        facts.AddColumn(Unit.FromCentimeter(9));
        foreach (var (label, value) in Facts(sheet))
        {
            var row = facts.AddRow();
            PdfText.Add(row.Cells[0].AddParagraph(), label, bold: true);
            PdfText.Add(row.Cells[1].AddParagraph(), value);
        }

        var spacer = section.AddParagraph();
        spacer.Format.SpaceAfter = Unit.FromCentimeter(0.2);

        double[] widths = [0.8, 2.6, 4.5, 5.0, 2.3, 2.3, 1.4, 1.1, 2.0, 4.7];
        var table = section.AddTable();
        table.Borders.Width = 0.4;
        table.Borders.Color = Colors.Gray;
        table.Format.Font.Size = 8;
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        var headings = table.AddRow();
        headings.HeadingFormat = true;
        headings.Shading.Color = Color.FromRgb(0xE3, 0xEA, 0xF3);
        headings.VerticalAlignment = VerticalAlignment.Center;
        for (var column = 0; column < ItemColumns.Length; column++)
        {
            PdfText.Add(headings.Cells[column].AddParagraph(), ItemColumns[column], bold: true);
        }

        PdfText.Add(headings.Cells[ItemColumns.Length].AddParagraph(), "Your answer: price, currency, delivery time, origin, remarks", bold: true);

        foreach (var line in sheet.Lines)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            row.Cells[0].AddParagraph(line.Number.ToString(CultureInfo.InvariantCulture));
            PdfText.Add(row.Cells[1].AddParagraph(), line.ItemCode, wrapAt: 11);
            PdfText.Add(row.Cells[2].AddParagraph(), line.Description, wrapAt: 24);
            PdfText.Add(row.Cells[3].AddParagraph(), line.Specification, wrapAt: 27);
            PdfText.Add(row.Cells[4].AddParagraph(), line.Manufacturer, wrapAt: 11);
            PdfText.Add(row.Cells[5].AddParagraph(), line.PartNumber, wrapAt: 11);
            var quantity = row.Cells[6].AddParagraph(line.Quantity.ToString("0.###", CultureInfo.InvariantCulture));
            quantity.Format.Alignment = ParagraphAlignment.Right;
            PdfText.Add(row.Cells[7].AddParagraph(), line.Unit);
            PdfText.Add(row.Cells[8].AddParagraph(), line.NeededBy?.ToString("d MMM yyyy", CultureInfo.InvariantCulture));
            row.Cells[9].Shading.Color = Color.FromRgb(0xFF, 0xF5, 0xD1);
            row.Cells[9].AddParagraph();
        }

        var note = section.AddParagraph();
        note.Format.SpaceBefore = Unit.FromCentimeter(0.4);
        note.Format.Font.Size = 8.5;
        PdfText.Add(note, $"Please quote the RFQ number {sheet.RfqNumber} in your reply. The Excel file that comes with this one has a column for each part of your answer.");

        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Colors.DimGray;
        footer.AddText($"{sheet.RfqNumber}  ·  Supplier {sheet.SupplierCode}  ·  Page ");
        footer.AddPageField();
        footer.AddText(" of ");
        footer.AddNumPagesField();

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>What goes above the table: our number, the day, who it is for (by ID), when to reply, and what the customer asked for in prices and delivery terms.</summary>
    private static List<(string Label, string Value)> Facts(EnquirySheet sheet)
    {
        var facts = new List<(string, string)>
        {
            ("RFQ number", sheet.RfqNumber),
            ("Date", sheet.Date.ToString("d MMM yyyy", CultureInfo.InvariantCulture)),
            ("Supplier ID", sheet.SupplierCode),
            ("Reply by", sheet.ReplyBy is { } day ? day.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "As soon as possible"),
        };
        if (!string.IsNullOrWhiteSpace(sheet.Currency))
        {
            facts.Add(("Quote prices in", sheet.Currency));
        }

        if (!string.IsNullOrWhiteSpace(sheet.Incoterm))
        {
            facts.Add(("Delivery terms", sheet.Incoterm));
        }

        return facts;
    }
}
