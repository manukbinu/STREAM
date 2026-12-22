using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>
/// Writes the sheet of an enquiry (docs/adr/0049): the company's letterhead, our RFQ number, the supplier's own ID and name and the day to reply by, the items it is asked about, and, in the Excel file, empty
/// shaded columns for the answer (unit price, currency, delivery time, country of origin, what is offered, deviations). The PDF is for reading and printing, with one blank column for the answer.
/// The two files say the same; neither carries anything about the customer. The sheet of a revision (docs/adr/0067) says which one it is and marks what is asked differently. Its words are
/// <see cref="EnquirySheetNames"/>, by which a sheet that comes back filled in is read.
/// </summary>
internal sealed class EnquirySheetWriter : IEnquirySheetWriter
{
    private static readonly string[] ItemColumns =
    [
        EnquirySheetNames.Number, EnquirySheetNames.ItemId, EnquirySheetNames.Description, EnquirySheetNames.Specification, EnquirySheetNames.Manufacturer, EnquirySheetNames.PartNumber,
        EnquirySheetNames.Quantity, EnquirySheetNames.Unit, EnquirySheetNames.NeededBy,
    ];

    private static readonly string[] AnswerColumns =
    [
        EnquirySheetNames.UnitPrice, EnquirySheetNames.Currency, EnquirySheetNames.DeliveryDays, EnquirySheetNames.CountryOfOrigin, EnquirySheetNames.OfferedManufacturer,
        EnquirySheetNames.OfferedPartNumber, EnquirySheetNames.Remarks,
    ];

    private static readonly double[] ExcelWidths = [5, 14, 38, 44, 18, 18, 10, 8, 13, 12, 10, 12, 16, 18, 18, 30];

    // The certificates column stands after the specification, and only on a sheet that asks for some (docs/adr/0065): a sheet that asks for none reads as it always did.
    private const int CertificatePlace = 4;
    private const double CertificateWidth = 44;

    // What has changed stands after everything that is asked, and only on the sheet of a revision.
    private const double ChangedWidth = 30;

    /// <summary>The most characters an Excel cell holds is 32,767.</summary>
    private const int CellLimit = 32_000;

    private const string Instruction = "Please fill in the shaded columns, and send this file back quoting the RFQ number.";

    public byte[] Xlsx(EnquirySheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        var certified = AsksForCertificates(sheet);
        var revised = IsRevision(sheet);
        var columns = ColumnsOf(certified, revised);
        double[] asked = certified ? [.. ExcelWidths[..CertificatePlace], CertificateWidth, .. ExcelWidths[CertificatePlace..ItemColumns.Length]] : ExcelWidths[..ItemColumns.Length];
        double[] widths = [.. asked, .. revised ? [ChangedWidth] : Array.Empty<double>(), .. ExcelWidths[ItemColumns.Length..]];

        var book = new ExcelSheet();
        for (var column = 0; column < widths.Length; column++)
        {
            book.Width(column, widths[column]);
        }

        var last = columns.Length + AnswerColumns.Length - 1;
        var row = book.AddRow(24, ExcelCell.Of(sheet.CompanyName, ExcelStyle.Title));
        book.Merge(row, 0, last);
        foreach (var line in sheet.CompanyLines)
        {
            row = book.AddRow(ExcelCell.Of(line, ExcelStyle.Small));
            book.Merge(row, 0, last);
        }

        book.AddBlankRow();
        row = book.AddRow(20, ExcelCell.Of(TitleOf(sheet), ExcelStyle.Title));
        book.Merge(row, 0, last);

        var facts = Facts(sheet);
        foreach (var (label, value) in facts)
        {
            book.AddRow(ExcelCell.Of(label, ExcelStyle.Bold), ExcelCell.Empty(ExcelStyle.Plain), ExcelCell.Of(value));
        }

        book.AddBlankRow();
        var header = columns.Select(name => ExcelCell.Of(name, ExcelStyle.Header)).Concat(AnswerColumns.Select(name => ExcelCell.Of(name, ExcelStyle.Header))).ToArray();
        var headerRow = book.AddRow(32, header);

        foreach (var line in sheet.Lines)
        {
            ExcelCell[] cells =
            [
                ExcelCell.Of(line.Number, ExcelStyle.Number),
                ExcelCell.Of(line.ItemCode, ExcelStyle.Cell),
                ExcelCell.Of(line.Description, ExcelStyle.Cell),
                ExcelCell.Of(line.Specification, ExcelStyle.Cell),
                .. certified ? new[] { ExcelCell.Of(Cut(CertificatesText(line), CellLimit), ExcelStyle.Cell) } : [],
                ExcelCell.Of(line.Manufacturer, ExcelStyle.Cell),
                ExcelCell.Of(line.PartNumber, ExcelStyle.Cell),
                ExcelCell.Of(line.Quantity),
                ExcelCell.Of(line.Unit, ExcelStyle.Cell),
                line.NeededBy is { } due ? ExcelCell.Of(due) : ExcelCell.Empty(ExcelStyle.Cell),
                .. revised ? new[] { string.IsNullOrEmpty(line.Changed) ? ExcelCell.Empty(ExcelStyle.Cell) : ExcelCell.Of(Cut(line.Changed, CellLimit), ExcelStyle.Changed) } : [],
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
        document.Info.Title = $"Request for quotation {sheet.RfqNumber}{(IsRevision(sheet) ? $", {SupplierQuotationRevision.NameOf(sheet.Revision)}" : string.Empty)}";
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
        PdfText.Add(title, TitleOf(sheet));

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

        // With certificates, or with what has changed, the other columns give up a little for them.
        var certified = AsksForCertificates(sheet);
        var revised = IsRevision(sheet);
        string[] columns = [.. ColumnsOf(certified, revised), "Your answer: price, currency, delivery time, origin, remarks"];
        double[] weights = (certified, revised) switch
        {
            (true, true) => [0.7, 2.0, 3.2, 3.3, 3.3, 2.0, 2.0, 1.3, 0.9, 1.7, 2.9, 3.4],
            (true, false) => [0.7, 2.1, 3.6, 4.0, 3.8, 2.3, 2.1, 1.4, 0.9, 1.8, 4.0],
            (false, true) => [0.8, 2.4, 3.9, 4.0, 2.2, 2.2, 1.4, 1.1, 1.9, 3.1, 3.7],
            _ => [0.8, 2.6, 4.5, 5.0, 2.3, 2.3, 1.4, 1.1, 2.0, 4.7],
        };
        var widths = PdfText.ColumnWidths([.. columns.Zip(weights)]);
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
        for (var column = 0; column < columns.Length; column++)
        {
            PdfText.Add(headings.Cells[column].AddParagraph(), columns[column], bold: true, cellWidth: widths[column]);
        }

        foreach (var line in sheet.Lines)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            var next = 0;
            Cell Put(string? text, bool bold = false, ParagraphAlignment align = ParagraphAlignment.Left)
            {
                var cell = row.Cells[next];
                var paragraph = cell.AddParagraph();
                paragraph.Format.Alignment = align;
                PdfText.Add(paragraph, text, bold, cellWidth: widths[next]);
                next++;
                return cell;
            }

            Put(line.Number.ToString(CultureInfo.InvariantCulture));
            Put(line.ItemCode);
            Put(line.Description);
            Put(line.Specification);
            if (certified)
            {
                Put(CertificatesText(line));
            }

            Put(line.Manufacturer);
            Put(line.PartNumber);
            Put(line.Quantity.ToString("0.###", CultureInfo.InvariantCulture), align: ParagraphAlignment.Right);
            Put(line.Unit);
            Put(line.NeededBy?.ToString("d MMM yyyy", CultureInfo.InvariantCulture));
            if (revised)
            {
                var changed = Put(line.Changed, bold: true);
                if (!string.IsNullOrEmpty(line.Changed))
                {
                    changed.Shading.Color = Color.FromRgb(0xE3, 0xEA, 0xF3);
                }
            }

            Put(null).Shading.Color = Color.FromRgb(0xFF, 0xF5, 0xD1);
        }

        var note = section.AddParagraph();
        note.Format.SpaceBefore = Unit.FromCentimeter(0.4);
        note.Format.Font.Size = 8.5;
        PdfText.Add(note, $"Please quote the RFQ number {sheet.RfqNumber} in your reply. The Excel file that comes with this one has a column for each part of your answer.");

        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Colors.DimGray;
        footer.AddText($"{sheet.RfqNumber}  ·  {(revised ? $"{SupplierQuotationRevision.NameOf(sheet.Revision)}  ·  " : string.Empty)}Supplier {sheet.SupplierCode}  ·  Page ");
        footer.AddPageField();
        footer.AddText(" of ");
        footer.AddNumPagesField();

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static bool AsksForCertificates(EnquirySheet sheet) => sheet.Lines.Any(line => line.Certificates is { Count: > 0 });

    private static bool IsRevision(EnquirySheet sheet) => sheet.Revision > SupplierQuotationRevision.Original;

    private static string TitleOf(EnquirySheet sheet) =>
        IsRevision(sheet) ? $"REQUEST FOR QUOTATION, {SupplierQuotationRevision.NameOf(sheet.Revision).ToUpperInvariant()}" : "REQUEST FOR QUOTATION";

    /// <summary>The headings of what is asked, in order; those of the answer follow them.</summary>
    private static string[] ColumnsOf(bool certified, bool revised) =>
    [
        .. ItemColumns[..CertificatePlace],
        .. certified ? new[] { EnquirySheetNames.Certificates } : [],
        .. ItemColumns[CertificatePlace..],
        .. revised ? new[] { EnquirySheetNames.Changed } : [],
    ];

    /// <summary>One certificate to a line: "CE — CE marking: conforms to the directive".</summary>
    private static string CertificatesText(EnquirySheetLine line) =>
        string.Join('\n', (line.Certificates ?? []).Select(certificate =>
            string.IsNullOrWhiteSpace(certificate.Description) ? $"{certificate.Code} — {certificate.Name}" : $"{certificate.Code} — {certificate.Name}: {certificate.Description}"));

    private static string Cut(string text, int limit) => text.Length <= limit ? text : text[..(limit - 1)] + "…";

    /// <summary>What goes above the table: our number, the day, who it is for, when to reply, and what the customer asked for in prices and delivery terms.</summary>
    private static List<(string Label, string Value)> Facts(EnquirySheet sheet)
    {
        var facts = new List<(string, string)> { (EnquirySheetNames.RfqNumber, sheet.RfqNumber) };
        if (IsRevision(sheet))
        {
            facts.Add((EnquirySheetNames.Revision, sheet.Revision.ToString(CultureInfo.InvariantCulture)));
        }

        facts.Add(("Date", sheet.Date.ToString("d MMM yyyy", CultureInfo.InvariantCulture)));
        facts.Add((EnquirySheetNames.SupplierId, sheet.SupplierCode));
        facts.Add(("Supplier", sheet.SupplierName));
        facts.Add(("Reply by", sheet.ReplyBy is { } day ? day.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "As soon as possible"));
        if (!string.IsNullOrWhiteSpace(sheet.Currency))
        {
            facts.Add((EnquirySheetNames.QuotePricesIn, sheet.Currency));
        }

        if (!string.IsNullOrWhiteSpace(sheet.Incoterm))
        {
            facts.Add(("Delivery terms", sheet.Incoterm));
        }

        if (sheet.Changes is { Count: > 0 } changes)
        {
            facts.Add(("Also changed", string.Join("; ", changes)));
        }

        return facts;
    }
}
