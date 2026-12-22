using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The sheet a supplier receives (docs/adr/0049), written as Excel and as PDF and read back with the libraries that read customers' files: what a supplier needs is there, the columns for the
/// answer are empty, nothing a person typed can turn into a formula or break the file, and a long list runs onto more pages.
/// </summary>
public sealed class EnquirySheetWriterTests
{
    private const string Pdf = "application/pdf";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly EnquirySheetWriter Writer = new();
    private static readonly SourceDocumentLoader Loader = new();

    private static EnquirySheet Sheet(IReadOnlyList<EnquirySheetLine>? lines = null) => new(
        "Stream Energy FZE",
        ["Office 12, Example Tower", "Dubai, United Arab Emirates", "Tel: +971 4 000 0000", "Email: sales@stream.example", "Tax number: 100000000000003"],
        "RFQ-26-00001",
        new DateOnly(2026, 12, 12),
        "SED-S001",
        "Example Trading LLC",
        new DateOnly(2026, 12, 20),
        "USD",
        "DDU",
        lines ??
        [
            new EnquirySheetLine(1, "ITM-0001", "BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR", "Silica gel breather for the on-load tap changer\nwith oil seal", "COMEM", "COM-117+A", 1m, "EA", new DateOnly(2027, 1, 15)),
            new EnquirySheetLine(2, "ITM-0002", "VALVE,RLF,AIR,36,SST", null, "Expo Technologies", null, 2.5m, "M", null),
        ]);

    private static async Task<SourceDocument> LoadAsync(string name, string type, byte[] content)
    {
        var loaded = await Loader.LoadAsync(name, type, content, Ct);
        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        return loaded.Value;
    }

    private static List<string> TextOf(SourceSheet sheet) => [.. sheet.Rows.SelectMany(row => row.Select(cell => cell.Text)).Where(text => !string.IsNullOrEmpty(text))];

    [Fact]
    public async Task A_sheet_that_asks_for_certificates_has_a_column_of_their_codes_names_and_descriptions_in_both_files()
    {
        var sheet = Sheet(
        [
            new EnquirySheetLine(
                1, "ITM-0001", "BREATHER, OLTC", null, "COMEM", "COM-117", 1m, "EA", null,
                [new EnquirySheetCertificate("CE", "CE marking", "Conforms to the directive."), new EnquirySheetCertificate("ISO-9001", "ISO 9001", null)]),
            new EnquirySheetLine(2, "ITM-0002", "VALVE,RLF", null, "Expo", null, 2m, "EA", null),
        ]);

        var excel = (await LoadAsync("sheet.xlsx", Xlsx, Writer.Xlsx(sheet))).Sheets.ShouldHaveSingleItem();
        var headerRow = excel.Rows.ToList().FindIndex(row => row.Count > 1 && row[0].Text == "#");
        excel.Rows[headerRow].Select(cell => cell.Text).Take(17).ShouldBe(
        [
            "#", "Our item ID", "Description", "Specification", "Certificates required", "Manufacturer", "Part number", "Quantity", "Unit", "Needed by",
            "Unit price", "Currency", "Delivery time (days)", "Country of origin", "Manufacturer offered", "Part number offered", "Deviation / remarks",
        ]);
        excel.Cell(headerRow + 1, 4).Text.ShouldBe("CE — CE marking: Conforms to the directive.\nISO-9001 — ISO 9001");
        excel.Cell(headerRow + 2, 4).IsEmpty.ShouldBeTrue();
        excel.Cell(headerRow + 1, 7).Number.ShouldBe(1m);
        for (var column = 10; column < 17; column++)
        {
            excel.Cell(headerRow + 1, column).IsEmpty.ShouldBeTrue($"the answer column {column} is left for the supplier");
        }

        var pdf = string.Join(' ', (await LoadAsync("sheet.pdf", Pdf, Writer.Pdf(sheet))).Pages.SelectMany(page => page.Lines));
        pdf.ShouldContain("Certificates");
        pdf.ShouldContain("ISO-9001");
        pdf.ShouldContain("Conforms");

        // A sheet that asks for none reads as it always did.
        var plain = await LoadAsync("sheet.xlsx", Xlsx, Writer.Xlsx(Sheet()));
        TextOf(plain.Sheets[0]).ShouldNotContain("Certificates required");
    }

    [Fact]
    public async Task The_Excel_file_holds_the_letterhead_the_numbers_the_items_and_empty_shaded_columns_for_the_answer()
    {
        var document = await LoadAsync("sheet.xlsx", Xlsx, Writer.Xlsx(Sheet()));

        var sheet = document.Sheets.ShouldHaveSingleItem();
        sheet.Name.ShouldBe("Enquiry");
        var text = TextOf(sheet);
        text.ShouldContain("Stream Energy FZE");
        text.ShouldContain("Tax number: 100000000000003");
        text.ShouldContain("REQUEST FOR QUOTATION");
        text.ShouldContain("RFQ-26-00001");
        text.ShouldContain("SED-S001");
        text.ShouldContain("Example Trading LLC", "the supplier's own name, beside its ID");
        text.ShouldContain("USD");
        text.ShouldContain("DDU");

        var headerRow = sheet.Rows.ToList().FindIndex(row => row.Count > 1 && row[0].Text == "#");
        headerRow.ShouldBeGreaterThan(0);
        sheet.Rows[headerRow].Select(cell => cell.Text).Take(16).ShouldBe(
        [
            "#", "Our item ID", "Description", "Specification", "Manufacturer", "Part number", "Quantity", "Unit", "Needed by",
            "Unit price", "Currency", "Delivery time (days)", "Country of origin", "Manufacturer offered", "Part number offered", "Deviation / remarks",
        ]);

        sheet.Cell(headerRow + 1, 1).Text.ShouldBe("ITM-0001");
        sheet.Cell(headerRow + 1, 2).Text.ShouldBe("BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR");
        sheet.Cell(headerRow + 1, 3).Text.ShouldBe("Silica gel breather for the on-load tap changer\nwith oil seal");
        sheet.Cell(headerRow + 1, 5).Text.ShouldBe("COM-117+A");
        sheet.Cell(headerRow + 1, 6).Number.ShouldBe(1m);
        sheet.Cell(headerRow + 1, 7).Text.ShouldBe("EA");
        sheet.Cell(headerRow + 2, 6).Number.ShouldBe(2.5m);
        for (var column = 9; column < 16; column++)
        {
            sheet.Cell(headerRow + 1, column).IsEmpty.ShouldBeTrue($"the answer column {column} is left for the supplier");
            sheet.Cell(headerRow + 2, column).IsEmpty.ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Without_a_day_to_reply_by_the_sheet_says_as_soon_as_possible()
    {
        var sheet = Sheet() with { ReplyBy = null, Currency = null, Incoterm = null };

        var excel = TextOf((await LoadAsync("sheet.xlsx", Xlsx, Writer.Xlsx(sheet))).Sheets[0]);
        var pdf = string.Join('\n', (await LoadAsync("sheet.pdf", Pdf, Writer.Pdf(sheet))).Pages.SelectMany(page => page.Lines));

        excel.ShouldContain("As soon as possible");
        excel.ShouldNotContain("Delivery terms");
        pdf.ShouldContain("As soon as possible");
    }

    [Fact]
    public async Task What_a_person_typed_stays_text_and_an_odd_character_cannot_break_the_file()
    {
        var odd = Sheet(
        [
            new EnquirySheetLine(1, "ITM-0009", "=SUM(A1:A9) & <b>bold</b> \"quoted\"", "line one\r\nline two\u0001 hidden\u0007 bell", "Müller & Söhne", "٣٤٥ عربي", 1m, "EA", null),
        ]);

        var excel = await LoadAsync("sheet.xlsx", Xlsx, Writer.Xlsx(odd));
        var pdf = await LoadAsync("sheet.pdf", Pdf, Writer.Pdf(odd));

        var sheet = excel.Sheets[0];
        var headerRow = sheet.Rows.ToList().FindIndex(row => row.Count > 1 && row[0].Text == "#");
        sheet.Cell(headerRow + 1, 2).Text.ShouldBe("=SUM(A1:A9) & <b>bold</b> \"quoted\"", "text that starts with = is kept as text, not made a formula");
        sheet.Cell(headerRow + 1, 3).Text.ShouldBe("line one\nline two  hidden  bell", "control characters are taken out; a line break stays (an XML file reads it back as a plain line feed)");
        sheet.Cell(headerRow + 1, 4).Text.ShouldBe("Müller & Söhne");
        pdf.Pages.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_PDF_holds_the_same_things_for_reading_and_printing()
    {
        var document = await LoadAsync("sheet.pdf", Pdf, Writer.Pdf(Sheet()));

        document.Kind.ShouldBe(SourceKind.Pdf);
        var text = string.Join('\n', document.Pages.SelectMany(page => page.Lines));
        foreach (var expected in new[] { "Stream Energy FZE", "REQUEST FOR QUOTATION", "RFQ-26-00001", "SED-S001", "Example Trading LLC", "20 Dec 2026", "12 Dec 2026", "ITM-0001", "ITM-0002", "COMEM", "15 Jan 2027", "Page 1 of 1", "Our item ID", "Your answer" })
        {
            text.ShouldContain(expected);
        }

        text.ShouldContain("2.5");
    }

    [Fact]
    public async Task A_long_word_in_a_cell_is_broken_inside_it_and_does_not_run_over_the_next_column()
    {
        var sheet = Sheet(
        [
            new EnquirySheetLine(1, "ITM6c58846b1c4eB4R2E7A1T9HEREXTRALONG", "BREATHER, OLTC,PWR XFMR", "SPEC-WITHOUT-ANY-SPACES-AT-ALL-IN-A-VERY-LONG-RUN", "MANUFACTURERNAMEWITHOUTSPACES", "PART-NUMBER-WITHOUT-SPACES-12345", 1m, "EA", null),
        ]);

        var pdf = await LoadAsync("sheet.pdf", Pdf, Writer.Pdf(sheet));

        var text = string.Join('\n', pdf.Pages.SelectMany(page => page.Lines));
        text.ShouldContain("BREATHER", Case.Insensitive, "the description next to a long ID is not overwritten by it");
        text.ShouldContain("OLTC,PWR");
        pdf.Pages[0].Lines.ShouldContain(line => line.Contains("ITM6c58846b", StringComparison.Ordinal), "the long ID starts on its own line, in pieces");
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public void An_ordinary_ID_a_part_number_and_every_heading_are_whole_in_every_layout(bool certified, int revision)
    {
        IReadOnlyList<EnquirySheetCertificate>? certificates = certified ? [new EnquirySheetCertificate("CE", "CE marking", null)] : null;
        var sheet = Sheet([new EnquirySheetLine(1, "ITM-000123", "Breather for a transformer", "With silica gel", "Manufacturers", "PN-4451-778", 1250m, "SET", new DateOnly(2027, 3, 1)) { Certificates = certificates, Changed = revision > 0 ? "Quantity was 1000" : null }]) with { Revision = revision };

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(Writer.Pdf(sheet));
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToList();

        foreach (var whole in new[] { "ITM-000123", "PN-4451-778", "Specification", "Manufacturer", "Quantity", "transformer", "1250" })
        {
            words.ShouldContain(whole);
        }
    }

    [Fact]
    public void The_company_name_the_title_and_the_labels_are_drawn_in_the_bold_face_and_ordinary_text_is_not()
    {
        // Found on a printed sheet: a run of plain text used to say "not bold" and so undid the bold of the paragraph it was in (the company's name, the title).
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(Writer.Pdf(Sheet()));
        var words = pdf.GetPage(1).GetWords().ToList();

        string FaceOf(string text) => words.First(word => word.Text == text).FontName ?? string.Empty;

        FaceOf("Stream").ShouldContain("Bold", Case.Insensitive, "the company's name at the top is bold");
        FaceOf("REQUEST").ShouldContain("Bold", Case.Insensitive, "the title is bold");
        FaceOf("RFQ").ShouldContain("Bold", Case.Insensitive, "a label is bold");
        FaceOf("Dubai,").ShouldNotContain("Bold", Case.Insensitive, "an address line is plain");
        FaceOf("RFQ-26-00001").ShouldNotContain("Bold", Case.Insensitive, "what a label stands for is plain");
    }

    [Fact]
    public async Task A_long_list_runs_onto_more_pages_with_the_headings_again_and_the_page_count_in_the_footer()
    {
        var lines = Enumerable.Range(1, 80).Select(number =>
            new EnquirySheetLine(number, $"ITM-{number:D4}", $"Item number {number}, with a description that is long enough to take a line or two of its own in the table", "Specification text that also takes room", "COMEM", $"PN-{number}", number, "EA", null)).ToList();

        var pdf = await LoadAsync("sheet.pdf", Pdf, Writer.Pdf(Sheet(lines)));

        pdf.Pages.Count.ShouldBeGreaterThan(1);
        pdf.Pages.ShouldAllBe(page => page.Lines.Any(line => line.Contains("Our item ID", StringComparison.Ordinal)), "the headings are repeated on every page");
        pdf.Pages[^1].Lines.ShouldContain(line => line.Contains($"Page {pdf.Pages.Count} of {pdf.Pages.Count}", StringComparison.Ordinal));

        var excel = await LoadAsync("sheet.xlsx", Xlsx, Writer.Xlsx(Sheet(lines)));
        TextOf(excel.Sheets[0]).Count(text => text.StartsWith("ITM-", StringComparison.Ordinal)).ShouldBe(80);
    }

    [Fact]
    public void Nothing_in_either_file_names_a_customer_because_the_sheet_has_nowhere_to_put_one()
    {
        // The sheet is made from a type that has no field for a customer's name, RFQ number, buyer, plant, ship-to or material number (docs/adr/0049): this keeps it that way.
        typeof(EnquirySheet).GetProperties().Select(property => property.Name).Order().ToList().ShouldBe(
            ["Changes", "CompanyLines", "CompanyName", "Currency", "Date", "Incoterm", "Lines", "ReplyBy", "Revision", "RfqNumber", "SupplierCode", "SupplierName"]);
        typeof(EnquirySheetLine).GetProperties().Select(property => property.Name).Order().ToList().ShouldBe(
            ["Certificates", "Changed", "Description", "ItemCode", "Manufacturer", "NeededBy", "Number", "PartNumber", "Quantity", "Specification", "Unit"]);
        // A certificate on the sheet is its code, name and description, and never the company's remarks about it (docs/adr/0065).
        typeof(EnquirySheetCertificate).GetProperties().Select(property => property.Name).Order().ToList().ShouldBe(["Code", "Description", "Name"]);
    }
}
