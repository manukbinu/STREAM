using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>
/// Writes the proposal a customer gets (docs/adr/0071): the company's letterhead, whom it is for, its number and version, how long it is valid, the items with their prices, the VAT, and the terms. The PDF is for
/// reading and printing, the Excel file for working with; the two say the same. Neither can say anything that is not in <see cref="ProposalDocument"/>, and neither keeps who made it or with what.
/// </summary>
internal sealed class ProposalDocumentWriter : IProposalDocumentWriter
{
    private const string NotQuoted = "Not quoted";
    private const string NotQuotedNote = "Items marked \"Not quoted\" are not part of this proposal.";
    private const string DraftNote = "Draft: this proposal has not been sent.";
    private const string TermsHeading = "Terms and conditions";

    /// <summary>The most characters an Excel cell holds is 32,767.</summary>
    private const int CellLimit = 32_000;

    // ---- Excel -----------------------------------------------------------------------------------------------------------------

    /// <summary>One column of the Excel file: its heading, how wide it is, and what it says of an item.</summary>
    private sealed record SheetColumn(string Heading, double Width, Func<ProposalDocumentItem, ExcelCell> Of);

    public byte[] Xlsx(ProposalDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var columns = SheetColumns(document);
        var last = columns.Count - 1;

        // Where what a label stands for begins: in the first column that leaves the label room.
        var beside = HasReferences(document) ? 2 : 1;
        var book = new ExcelSheet();
        for (var column = 0; column < columns.Count; column++)
        {
            book.Width(column, columns[column].Width);
        }

        void Across(string text, uint style, double? height = null, int from = 0)
        {
            var row = from == 0 ? book.AddRow(height, ExcelCell.Of(text, style)) : book.AddRow(height, [.. Enumerable.Repeat(ExcelCell.Empty(ExcelStyle.Plain), from), ExcelCell.Of(text, style)]);
            book.Merge(row, from, last);
        }

        Across(document.CompanyName, ExcelStyle.Title, 24);
        foreach (var line in document.CompanyLines)
        {
            Across(line, ExcelStyle.Small);
        }

        book.AddBlankRow();
        Across(TitleOf(document), ExcelStyle.Title, 20);
        if (document.IsDraft)
        {
            Across(DraftNote, ExcelStyle.Bold);
        }

        void Fact(string label, string value) => book.AddRow([ExcelCell.Of(label, ExcelStyle.Bold), .. Enumerable.Repeat(ExcelCell.Empty(ExcelStyle.Plain), beside - 1), ExcelCell.Of(value)]);

        foreach (var (label, value) in Facts(document))
        {
            Fact(label, value);
        }

        Fact("To", document.CustomerName);
        foreach (var line in document.CustomerLines)
        {
            Fact(string.Empty, line);
        }

        if (document.Attention is { } attention)
        {
            Fact("Attention", attention);
        }

        book.AddBlankRow();
        var headings = book.AddRow(32, [.. columns.Select(column => ExcelCell.Of(column.Heading, ExcelStyle.Header))]);
        foreach (var item in document.Items)
        {
            book.AddRow([.. columns.Select(column => column.Of(item))]);
        }

        foreach (var (label, amount) in Totals(document))
        {
            var row = book.AddRow([ExcelCell.Of(label, ExcelStyle.Total), .. Enumerable.Repeat(ExcelCell.Empty(ExcelStyle.Total), last - 1), ExcelCell.Of(amount, ExcelStyle.NumberOf(document.Decimals, isTotal: true))]);
            book.Merge(row, 0, last - 1);
        }

        if (HasNotQuoted(document))
        {
            Across(NotQuotedNote, ExcelStyle.Small);
        }

        // Excel does not make a row as high as the words in joined cells need, so it is told.
        var wide = columns.Sum(column => column.Width);
        void Lines(string text, double characters, int from, string? label = null)
        {
            foreach (var line in text.ReplaceLineEndings("\n").Split('\n').SelectMany(line => InParts(line, 2000)))
            {
                var height = Math.Max(1, Math.Ceiling(line.Length * 1.1 / characters)) * 13.5;
                if (from == 0)
                {
                    Across(line, ExcelStyle.Note, height);
                    continue;
                }

                var row = book.AddRow(height, [ExcelCell.Of(label, ExcelStyle.Bold), .. Enumerable.Repeat(ExcelCell.Empty(ExcelStyle.Plain), from - 1), ExcelCell.Of(line, ExcelStyle.Note)]);
                book.Merge(row, from, last);
                label = null;
            }
        }

        var offers = OfferTerms(document);
        if (offers.Count > 0)
        {
            book.AddBlankRow();
            foreach (var (label, value) in offers)
            {
                Lines(value, wide - columns.Take(beside).Sum(column => column.Width), from: beside, label);
            }
        }

        if (document.Terms.Count > 0)
        {
            book.AddBlankRow();
            Across(TermsHeading, ExcelStyle.Bold);
            foreach (var term in document.Terms)
            {
                book.AddBlankRow();
                Across(term.Title, ExcelStyle.Bold);
                Lines(term.Body, wide, from: 0);
            }
        }

        return book.ToBytes("Proposal", frozenRows: headings);
    }

    private static List<SheetColumn> SheetColumns(ProposalDocument document) =>
    [
        new("No.", HasReferences(document) ? 6 : 16, item => ExcelCell.Of(item.Number, ExcelStyle.Number)),
        .. HasCustomerLines(document) ? [new SheetColumn("Your line", 11, item => Words(item.CustomerLine))] : Array.Empty<SheetColumn>(),
        .. HasMaterialNumbers(document) ? [new SheetColumn("Your material number", 18, item => Words(item.MaterialNumber))] : Array.Empty<SheetColumn>(),
        new("Description", 40, item => Words(item.Description)),
        new("Specification", 48, item => Words(item.Specification)),
        new("Make", 20, item => Words(item.Manufacturer)),
        new("Part number", 20, item => Words(item.PartNumber)),
        new("Quantity", 10, item => ExcelCell.Of(item.Quantity, ExcelStyle.NumberOf(DecimalsIn(item.Quantity)))),
        new("Unit", 8, item => Words(item.Unit)),
        new("Delivery time (days)", 14, item => item.DeliveryDays is { } days ? ExcelCell.Of(days, ExcelStyle.NumberOf(0)) : ExcelCell.Empty(ExcelStyle.Cell)),
        new($"Unit price ({document.Currency})", 14, item => item.UnitPrice is { } price ? ExcelCell.Of(price, ExcelStyle.NumberOf(item.PriceDecimals)) : Words(NotQuoted)),
        new($"Amount ({document.Currency})", 16, item => item.Amount is { } amount ? ExcelCell.Of(amount, ExcelStyle.NumberOf(document.Decimals)) : ExcelCell.Empty(ExcelStyle.Cell)),
    ];

    private static ExcelCell Words(string? text) =>
        string.IsNullOrEmpty(text) ? ExcelCell.Empty(ExcelStyle.Cell) : ExcelCell.Of(text.Length <= CellLimit ? text : text[..(CellLimit - 1)] + "…", ExcelStyle.Cell);

    /// <summary>A long line in parts that a row of the sheet can show, cut between words: no row can be higher than about thirty lines.</summary>
    private static IEnumerable<string> InParts(string line, int most)
    {
        while (line.Length > most)
        {
            var cut = line.LastIndexOf(' ', most);
            cut = cut <= 0 ? most : cut;
            yield return line[..cut];
            line = line[cut..].TrimStart();
        }

        yield return line;
    }

    // ---- PDF -------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The most lines a specification takes in one row of the table. A row is never broken over two pages, so a longer one goes on in the row below, which looks like the same one; the fewer lines, the less of a
    /// page stays empty when the next row does not fit on it.
    /// </summary>
    private const int MostLines = 6;

    public byte[] Pdf(ProposalDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfFonts.Install();

        var pdf = new Document();
        pdf.Info.Title = $"Proposal {document.Number}{(IsRevision(document) ? $", {SupplierQuotationRevision.NameOf(document.Revision)}" : string.Empty)}";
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

        Heading(section, document);
        Whom(section, document);
        Items(section, document);

        if (HasNotQuoted(document))
        {
            var note = section.AddParagraph();
            note.Format.SpaceBefore = Unit.FromCentimeter(0.2);
            note.Format.Font.Size = 8;
            PdfText.Add(note, NotQuotedNote);
        }

        Offer(section, document);
        Terms(section, document);

        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Colors.DimGray;
        footer.AddText($"{document.Number}  ·  {(IsRevision(document) ? $"{SupplierQuotationRevision.NameOf(document.Revision)}  ·  " : string.Empty)}{(document.IsDraft ? "Draft  ·  " : string.Empty)}Page ");
        footer.AddPageField();
        footer.AddText(" of ");
        footer.AddNumPagesField();

        var renderer = new PdfDocumentRenderer { Document = pdf };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static void Heading(Section section, ProposalDocument document)
    {
        var name = section.AddParagraph();
        name.Format.Font.Size = 15;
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
        title.Format.SpaceBefore = Unit.FromCentimeter(0.5);
        title.Format.SpaceAfter = Unit.FromCentimeter(0.25);
        title.Format.Font.Size = 13;
        title.Format.Font.Bold = true;
        PdfText.Add(title, TitleOf(document));
        if (document.IsDraft)
        {
            var draft = section.AddParagraph();
            draft.Format.SpaceAfter = Unit.FromCentimeter(0.25);
            PdfText.Add(draft, DraftNote, bold: true);
        }
    }

    /// <summary>The customer at the left, and at the right what tells this proposal from any other.</summary>
    private static void Whom(Section section, ProposalDocument document)
    {
        var table = section.AddTable();
        foreach (var width in new[] { 1.6, 12.6, 3.6, 8.9 })
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        var facts = Facts(document);
        for (var place = 0; place < facts.Count; place++)
        {
            var row = table.AddRow();
            PdfText.Add(row.Cells[2].AddParagraph(), facts[place].Label, bold: true);
            PdfText.Add(row.Cells[3].AddParagraph(), facts[place].Value);
            if (place > 0)
            {
                continue;
            }

            row.Cells[0].MergeDown = facts.Count - 1;
            row.Cells[1].MergeDown = facts.Count - 1;
            PdfText.Add(row.Cells[0].AddParagraph(), "To", bold: true);
            PdfText.Add(row.Cells[1].AddParagraph(), document.CustomerName, bold: true);
            foreach (var line in document.CustomerLines)
            {
                PdfText.Add(row.Cells[1].AddParagraph(), line);
            }

            if (document.Attention is { } attention)
            {
                PdfText.Add(row.Cells[1].AddParagraph(), $"Attention: {attention}");
            }
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromCentimeter(0.2);
    }

    private static void Items(Section section, ProposalDocument document)
    {
        var (hasLines, hasMaterials) = (HasCustomerLines(document), HasMaterialNumbers(document));
        List<(string Heading, double Weight)> columns =
        [
            ("No.", 0.8),
            .. hasLines ? [("Your line", 1.3)] : Array.Empty<(string, double)>(),
            .. hasMaterials ? [("Your material number", 2.3)] : Array.Empty<(string, double)>(),
            ("Description", 11.5),
            ("Quantity", 1.6),
            ("Unit", 1.2),
            ("Delivery time (days)", 1.8),
            ($"Unit price ({document.Currency})", 2.2),
            ($"Amount ({document.Currency})", 2.6),
        ];
        var widths = PdfText.ColumnWidths(columns);
        var words = columns.FindIndex(column => column.Heading == "Description");
        var last = columns.Count - 1;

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
        for (var column = 0; column < columns.Count; column++)
        {
            var heading = headings.Cells[column].AddParagraph();
            heading.Format.Alignment = column > words && column != words + 2 ? ParagraphAlignment.Right : ParagraphAlignment.Left;
            PdfText.Add(heading, columns[column].Heading, bold: true, cellWidth: widths[column]);
        }

        foreach (var item in document.Items)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            var next = 0;
            void Put(string? text, ParagraphAlignment align = ParagraphAlignment.Left)
            {
                var paragraph = row.Cells[next].AddParagraph();
                paragraph.Format.Alignment = align;
                PdfText.Add(paragraph, text, cellWidth: widths[next]);
                next++;
            }

            Put(item.Number.ToString(CultureInfo.InvariantCulture));
            if (hasLines)
            {
                Put(item.CustomerLine);
            }

            if (hasMaterials)
            {
                Put(item.MaterialNumber);
            }

            PdfText.Add(row.Cells[next++].AddParagraph(), item.Description, bold: true, cellWidth: widths[words]);
            Put(Quantity(item.Quantity), ParagraphAlignment.Right);
            Put(item.Unit);
            Put(item.DeliveryDays?.ToString(CultureInfo.InvariantCulture), ParagraphAlignment.Right);
            Put(item.UnitPrice is { } price ? Amount(price, item.PriceDecimals) : NotQuoted, ParagraphAlignment.Right);
            Put(item.Amount is { } amount ? Amount(amount, document.Decimals) : null, ParagraphAlignment.Right);

            // Under its description: what it is in detail, and what is offered for it. What does not fit one row goes on in the next, which looks like the same one.
            var cell = row.Cells[words];
            foreach (var (place, piece) in PdfText.Pieces(item.Specification, widths[words], MostLines).Index())
            {
                if (place > 0)
                {
                    var more = table.AddRow();
                    foreach (var column in Enumerable.Range(0, columns.Count))
                    {
                        row.Cells[column].Borders.Bottom.Visible = false;
                        more.Cells[column].Borders.Top.Visible = false;
                    }

                    (row, cell) = (more, more.Cells[words]);
                }

                PdfText.Add(cell.AddParagraph(), piece, cellWidth: widths[words]);
            }

            if (Offered(item) is { } offered)
            {
                PdfText.Add(cell.AddParagraph(), offered, cellWidth: widths[words]);
            }
        }

        var totals = Totals(document);
        foreach (var (place, (label, amount)) in totals.Index())
        {
            var row = table.AddRow();
            row.Shading.Color = Color.FromRgb(0xE3, 0xEA, 0xF3);
            row.KeepWith = totals.Count - 1 - place;
            row.Cells[0].MergeRight = last - 1;
            var words1 = row.Cells[0].AddParagraph();
            words1.Format.Alignment = ParagraphAlignment.Right;
            PdfText.Add(words1, label, bold: true);
            var figure = row.Cells[last].AddParagraph();
            figure.Format.Alignment = ParagraphAlignment.Right;
            PdfText.Add(figure, Amount(amount, document.Decimals), bold: true, cellWidth: widths[last]);
        }
    }

    /// <summary>How it is paid and how it is delivered.</summary>
    private static void Offer(Section section, ProposalDocument document)
    {
        var offers = OfferTerms(document);
        if (offers.Count == 0)
        {
            return;
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromCentimeter(0.1);
        var table = section.AddTable();
        table.AddColumn(Unit.FromCentimeter(3.4));
        table.AddColumn(Unit.FromCentimeter(PdfText.PageWidth - 3.4));
        foreach (var (label, value) in offers)
        {
            var row = table.AddRow();
            PdfText.Add(row.Cells[0].AddParagraph(), label, bold: true);
            PdfText.Add(row.Cells[1].AddParagraph(), value);
        }
    }

    private static void Terms(Section section, ProposalDocument document)
    {
        if (document.Terms.Count == 0)
        {
            return;
        }

        var heading = section.AddParagraph();
        heading.Format.SpaceBefore = Unit.FromCentimeter(0.5);
        heading.Format.Font.Size = 11;
        heading.Format.Font.Bold = true;
        heading.Format.KeepWithNext = true;
        PdfText.Add(heading, TermsHeading);
        foreach (var term in document.Terms)
        {
            var title = section.AddParagraph();
            title.Format.SpaceBefore = Unit.FromCentimeter(0.25);
            title.Format.Font.Bold = true;
            title.Format.KeepWithNext = true;
            PdfText.Add(title, term.Title);
            PdfText.Add(section.AddParagraph(), term.Body);
        }
    }

    // ---- What both say ---------------------------------------------------------------------------------------------------------

    private static string TitleOf(ProposalDocument document) => IsRevision(document) ? $"PROPOSAL, {SupplierQuotationRevision.NameOf(document.Revision).ToUpperInvariant()}" : "PROPOSAL";

    private static List<(string Label, string Value)> Facts(ProposalDocument document) =>
    [
        ("Proposal", document.Number),
        .. IsRevision(document) ? [("Revision", document.Revision.ToString(CultureInfo.InvariantCulture))] : Array.Empty<(string, string)>(),
        ("Date", Day(document.Date)),
        .. document.ValidUntil is { } last ? [("Valid until", Day(last))] : Array.Empty<(string, string)>(),
        .. document.CustomerRfqNumber is { } own ? [("Your RFQ", own)] : Array.Empty<(string, string)>(),
        ("Currency", document.Currency),
    ];

    private static List<(string Label, decimal Amount)> Totals(ProposalDocument document) =>
        document is { VatPercent: { } percent, VatAmount: { } vat }
            ?
            [
                ($"Total without VAT ({document.Currency})", document.Total),
                ($"VAT {percent.ToString("0.###", CultureInfo.InvariantCulture)}%", vat),
                ($"Total with VAT ({document.Currency})", document.TotalWithVat),
            ]
            : [($"Total ({document.Currency})", document.Total)];

    private static List<(string Label, string Value)> OfferTerms(ProposalDocument document) =>
    [
        .. document.PaymentTerms is { } payment ? [("Payment terms", payment)] : Array.Empty<(string, string)>(),
        .. document.DeliveryTerms is { } delivery ? [("Delivery terms", delivery)] : Array.Empty<(string, string)>(),
    ];

    /// <summary>"Make: Flexitallic, part number: CGI-150-4".</summary>
    private static string? Offered(ProposalDocumentItem item) => (item.Manufacturer, item.PartNumber) switch
    {
        ({ } make, { } part) => $"Make: {make}, part number: {part}",
        ({ } make, null) => $"Make: {make}",
        (null, { } part) => $"Part number: {part}",
        _ => null,
    };

    private static bool IsRevision(ProposalDocument document) => document.Revision > SupplierQuotationRevision.Original;

    private static bool HasCustomerLines(ProposalDocument document) => document.Items.Any(item => !string.IsNullOrEmpty(item.CustomerLine));

    private static bool HasMaterialNumbers(ProposalDocument document) => document.Items.Any(item => !string.IsNullOrEmpty(item.MaterialNumber));

    private static bool HasReferences(ProposalDocument document) => HasCustomerLines(document) || HasMaterialNumbers(document);

    private static bool HasNotQuoted(ProposalDocument document) => document.Items.Any(item => item.UnitPrice is null);

    private static string Day(DateOnly day) => day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    private static string Quantity(decimal quantity) => quantity.ToString("#,##0.######", CultureInfo.InvariantCulture);

    private static int DecimalsIn(decimal quantity) => Math.Min(ExcelStyle.MaxDecimals, (int)(quantity / 1.0000000000000000000000000000m).Scale);

    private static string Amount(decimal value, int decimals) => value.ToString(decimals == 0 ? "#,##0" : $"#,##0.{new string('0', decimals)}", CultureInfo.InvariantCulture);
}
