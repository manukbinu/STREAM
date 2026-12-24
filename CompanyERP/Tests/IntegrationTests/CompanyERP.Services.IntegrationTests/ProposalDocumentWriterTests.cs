using System.IO.Compression;
using System.Text;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What a customer receives (docs/adr/0071), written as Excel and as PDF and read back with the libraries that read customers' files: the two say the same, whatever a person typed cannot break them or turn into
/// a formula, a long text runs on, and there is no place in them for anything a customer may not read.
/// </summary>
public sealed class ProposalDocumentWriterTests
{
    private const string Pdf = "application/pdf";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly ProposalDocumentWriter Writer = new();
    private static readonly SourceDocumentLoader Loader = new();

    private static readonly ProposalDocumentItem[] Example =
    [
        new(1, "00010", "6000158301", "GASKET, SPIRAL WOUND, 4 IN, CLASS 150", "ASME B16.20, SS316 winding, graphite filler\nInner and outer ring", "Flexitallic", "CGI-150-4", 10m, "EA", 14, 15.73m, 2, 157.30m),
        new(2, "00020", "6000158302", "VALVE, BALL, 2 IN, FLANGED RF", null, "Kitz", null, 2m, "EA", 30, 1331m, 2, 2662m),
        new(3, "00030", "6000158303", "BOLT, STUD, M16 X 100", "ASTM A193 B7", null, "B7-16-100", 50m, "EA", 7, 2.42m, 2, 121m),
    ];

    internal static ProposalDocument Document(IReadOnlyList<ProposalDocumentItem>? items = null) => new(
        "Stream Energy FZE",
        ["Office 12, Example Tower", "Dubai, United Arab Emirates", "Tel: +971 4 000 0000", "Email: sales@stream.example", "Tax number: 100000000000003"],
        "PRP-26-00001",
        0,
        IsDraft: false,
        "Gulf Gas Operations",
        ["Corniche Road, Tower 3", "P.O. Box 898", "Abu Dhabi, United Arab Emirates"],
        "Karim Saeed",
        "6000158172",
        new DateOnly(2026, 12, 23),
        new DateOnly(2027, 1, 22),
        "USD",
        2,
        items ?? Example,
        2940.30m,
        5m,
        147.02m,
        3087.32m,
        "30 days net after delivery",
        "DDU (Delivered Duty Unpaid)",
        [new ProposalTermText("Warranty", "12 months from delivery.\nFair wear and tear is not covered."), new ProposalTermText("Cancellation", "An order can be cancelled within 7 days.")]);

    private static async Task<SourceDocument> LoadAsync(string name, string type, byte[] content)
    {
        var loaded = await Loader.LoadAsync(name, type, content, Ct);
        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        return loaded.Value;
    }

    private static async Task<SourceSheet> ExcelAsync(ProposalDocument document) => (await LoadAsync("proposal.xlsx", Xlsx, Writer.Xlsx(document))).Sheets.ShouldHaveSingleItem();

    private static async Task<SourceDocument> PdfAsync(ProposalDocument document) => await LoadAsync("proposal.pdf", Pdf, Writer.Pdf(document));

    private static string Whole(SourceDocument pdf) => string.Join('\n', pdf.Pages.SelectMany(page => page.Lines));

    private static List<string> TextOf(SourceSheet sheet) => [.. sheet.Rows.SelectMany(row => row.Select(cell => cell.Text)).Where(text => !string.IsNullOrEmpty(text))];

    private static int HeadingsOf(SourceSheet sheet) => sheet.Rows.ToList().FindIndex(row => row.Count > 1 && row[0].Text == "No.");

    /// <summary>What a row says beside its label, wherever the joined cells begin.</summary>
    private static string? Beside(SourceSheet sheet, string label) =>
        sheet.Rows.FirstOrDefault(row => row.Count > 0 && row[0].Text == label)?.Skip(1).Select(cell => cell.Text).FirstOrDefault(text => !string.IsNullOrEmpty(text));

    // ---- what they say -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_Excel_file_says_whom_it_is_for_what_is_offered_and_on_which_terms()
    {
        var sheet = await ExcelAsync(Document());

        sheet.Name.ShouldBe("Proposal");
        var text = TextOf(sheet);
        foreach (var expected in new[] { "Stream Energy FZE", "Tax number: 100000000000003", "PROPOSAL", "Gulf Gas Operations", "P.O. Box 898", "Abu Dhabi, United Arab Emirates", "Terms and conditions", "Warranty", "12 months from delivery.", "Fair wear and tear is not covered.", "Cancellation" })
        {
            text.ShouldContain(expected);
        }

        (Beside(sheet, "Proposal"), Beside(sheet, "Date"), Beside(sheet, "Valid until"), Beside(sheet, "Your RFQ"), Beside(sheet, "Currency"), Beside(sheet, "To"), Beside(sheet, "Attention"))
            .ShouldBe(("PRP-26-00001", "23 Dec 2026", "22 Jan 2027", "6000158172", "USD", "Gulf Gas Operations", "Karim Saeed"));
        (Beside(sheet, "Payment terms"), Beside(sheet, "Delivery terms")).ShouldBe(("30 days net after delivery", "DDU (Delivered Duty Unpaid)"));

        var top = HeadingsOf(sheet);
        sheet.Rows[top].Select(cell => cell.Text).Take(12).ShouldBe(
            ["No.", "Your line", "Your material number", "Description", "Specification", "Make", "Part number", "Quantity", "Unit", "Delivery time (days)", "Unit price (USD)", "Amount (USD)"]);
        sheet.Rows[top + 1].Select(cell => cell.Text).Take(7).ShouldBe(["1", "00010", "6000158301", "GASKET, SPIRAL WOUND, 4 IN, CLASS 150", "ASME B16.20, SS316 winding, graphite filler\nInner and outer ring", "Flexitallic", "CGI-150-4"]);
        (sheet.Cell(top + 1, 7).Number, sheet.Cell(top + 1, 9).Number, sheet.Cell(top + 1, 10).Number, sheet.Cell(top + 1, 11).Number).ShouldBe((10m, 14m, 15.73m, 157.30m), "figures are numbers, to work with");
        sheet.Rows.Skip(top + 4).Take(3).Select(row => (row[0].Text, row[11].Number)).ShouldBe([("Total without VAT (USD)", 2940.30m), ("VAT 5%", 147.02m), ("Total with VAT (USD)", 3087.32m)]);
        text.ShouldNotContain(line => line.Contains("Draft", StringComparison.Ordinal) || line.Contains("Not quoted", StringComparison.Ordinal) || line.Contains("Revision", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_PDF_says_the_same()
    {
        var pdf = await PdfAsync(Document());

        var text = Whole(pdf);
        foreach (var expected in new[]
        {
            "Stream Energy FZE", "Tax number: 100000000000003", "PROPOSAL", "PRP-26-00001", "23 Dec 2026", "22 Jan 2027", "6000158172", "Gulf Gas Operations", "P.O. Box 898", "Attention: Karim Saeed",
            "00010", "6000158301", "SPIRAL WOUND", "graphite filler", "Inner and outer ring", "Make: Flexitallic, part number: CGI-150-4", "Make: Kitz", "Part number: B7-16-100", "15.73", "157.30", "1,331.00", "2,662.00",
            "Total without VAT (USD)", "2,940.30", "VAT 5%", "147.02", "Total with VAT (USD)", "3,087.32", "30 days net after delivery", "DDU (Delivered Duty Unpaid)", "Terms and conditions", "Warranty",
            "Fair wear and tear is not covered.", "Cancellation", "Page 1 of 1",
        })
        {
            text.ShouldContain(expected);
        }

        text.ShouldNotContain("Draft");
        text.ShouldNotContain("Not quoted");
        text.ShouldNotContain("Revision");
    }

    [Fact]
    public async Task A_revision_and_a_draft_say_so_in_both()
    {
        var document = Document() with { Revision = 2, IsDraft = true };

        var sheet = await ExcelAsync(document);
        TextOf(sheet).ShouldContain("PROPOSAL, REVISION 2");
        TextOf(sheet).ShouldContain("Draft: this proposal has not been sent.");
        Beside(sheet, "Revision").ShouldBe("2");

        var pdf = await PdfAsync(document);
        Whole(pdf).ShouldContain("PROPOSAL, REVISION 2");
        Whole(pdf).ShouldContain("Draft: this proposal has not been sent.");

        // The two lines more take the last of the terms over to a second page, and the foot of each says what it belongs to.
        pdf.Pages.Count.ShouldBe(2);
        string.Concat(string.Concat(pdf.Pages[0].Lines).Where(character => !char.IsWhiteSpace(character))).ShouldContain("PRP-26-00001·Revision2·Draft·Page1of2");
        string.Concat(string.Concat(pdf.Pages[1].Lines).Where(character => !char.IsWhiteSpace(character))).ShouldContain("PRP-26-00001·Revision2·Draft·Page2of2");
    }

    [Fact]
    public async Task What_there_is_nothing_to_say_about_is_left_out()
    {
        var plain = Example.Select(item => item with { CustomerLine = null, MaterialNumber = null }).ToArray();
        var document = Document(plain) with { CustomerRfqNumber = null, ValidUntil = null, Attention = null, CustomerLines = [], VatPercent = null, VatAmount = null, TotalWithVat = 2940.30m, PaymentTerms = null, DeliveryTerms = null, Terms = [] };

        var sheet = await ExcelAsync(document);
        var words = TextOf(sheet);
        string[] absent = ["Your line", "Your material number", "Your RFQ", "Valid until", "Attention", "Payment terms", "Delivery terms", "Terms and conditions", "Total with VAT (USD)"];
        words.ShouldNotContain(word => absent.Contains(word));
        sheet.Rows.Single(row => row.Count > 0 && row[0].Text == "Total (USD)")[9].Number.ShouldBe(2940.30m);
        var fact = sheet.Rows.Single(row => row.Count > 1 && row[0].Text == "Currency");
        fact[1].Text.ShouldBe("USD", "what a label stands for is right beside it");

        var text = Whole(await PdfAsync(document));
        foreach (var word in absent)
        {
            text.ShouldNotContain(word);
        }

        text.ShouldContain("Total (USD)");
    }

    [Fact]
    public async Task An_item_without_a_price_reads_Not_quoted_and_both_say_what_that_means()
    {
        var document = Document([Example[0], Example[1] with { UnitPrice = null, Amount = null, DeliveryDays = null }]) with { Total = 157.30m, VatAmount = 7.87m, TotalWithVat = 165.17m };

        var sheet = await ExcelAsync(document);
        var top = HeadingsOf(sheet);
        (sheet.Cell(top + 2, 10).Text, sheet.Cell(top + 2, 11).IsEmpty, sheet.Cell(top + 2, 9).IsEmpty).ShouldBe(("Not quoted", true, true));
        TextOf(sheet).ShouldContain("Items marked \"Not quoted\" are not part of this proposal.");

        var text = Whole(await PdfAsync(document));
        text.ShouldContain("Not quoted");
        text.ShouldContain("are not part of this proposal.");
        text.ShouldNotContain("2,662.00");
    }

    [Theory]
    [InlineData("JPY", 0, "15,730", "157,300")]
    [InlineData("KWD", 3, "15.730", "157.300")]
    [InlineData("USD", 2, "0.0135", "0.14")]
    public async Task Amounts_have_the_decimals_of_their_currency_and_small_prices_four(string currency, int decimals, string price, string amount)
    {
        var (unit, sum) = (decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture));
        var item = Example[0] with { UnitPrice = unit, PriceDecimals = unit < 1 ? 4 : decimals, Amount = sum };

        var text = Whole(await PdfAsync(Document([item]) with { Currency = currency, Decimals = decimals, Total = sum, VatPercent = null, VatAmount = null, TotalWithVat = sum }));

        text.ShouldContain(price);
        text.ShouldContain(amount);
        text.ShouldContain($"Amount ({currency})");
    }

    // ---- whatever was typed --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_a_person_typed_stays_text_and_an_odd_character_cannot_break_a_file()
    {
        var odd = Document([Example[0] with { Description = "=SUM(A1:A9) & <b>bold</b> \"quoted\"", Specification = "line one\r\nline two\u0001 hidden\u0007 bell", Manufacturer = "Müller & Söhne", PartNumber = "٣٤٥ عربي" }]) with
        {
            Terms = [new ProposalTermText("=1+1", "<script>alert(1)</script>\n+cmd|'/c calc'!A0")],
        };

        var sheet = await ExcelAsync(odd);
        var top = HeadingsOf(sheet);
        sheet.Cell(top + 1, 3).Text.ShouldBe("=SUM(A1:A9) & <b>bold</b> \"quoted\"", "text that starts with = is kept as text, not made a formula");
        sheet.Cell(top + 1, 4).Text.ShouldBe("line one\nline two  hidden  bell");
        sheet.Cell(top + 1, 5).Text.ShouldBe("Müller & Söhne");
        TextOf(sheet).ShouldContain("+cmd|'/c calc'!A0");
        Parts(Writer.Xlsx(odd)).Values.ShouldAllBe(part => !part.Contains("<f>", StringComparison.Ordinal) && !part.Contains("<script>", StringComparison.Ordinal), "no formula, and nothing that is not the file's own");
        (await PdfAsync(odd)).Pages.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_very_long_specification_runs_on_over_the_pages_and_nothing_of_it_is_lost()
    {
        var specification = string.Join('\n', Enumerable.Range(1, 220).Select(line => $"Requirement {line:D3}: the flange faces are machined to the finish that the standard names"));
        var document = Document([Example[0] with { Specification = specification }, Example[1]]);

        var pdf = await PdfAsync(document);

        pdf.Pages.Count.ShouldBeGreaterThan(3);
        var text = Whole(pdf);
        for (var line = 1; line <= 220; line++)
        {
            text.ShouldContain($"Requirement {line:D3}");
        }

        pdf.Pages[0].Lines.ShouldContain(line => line.Contains("Requirement 010", StringComparison.Ordinal), "it begins on the first page, under whom it is for");

        text.ShouldContain("Make: Flexitallic, part number: CGI-150-4");
        text.ShouldContain("VALVE, BALL");
        pdf.Pages.Take(3).ShouldAllBe(page => page.Lines.Any(line => line.Contains("Description", StringComparison.Ordinal)), "the headings are repeated on every page of the items");
        pdf.Pages[^1].Lines.ShouldContain(line => line.Contains($"Page {pdf.Pages.Count} of {pdf.Pages.Count}", StringComparison.Ordinal));

        var sheet = await ExcelAsync(document);
        sheet.Cell(HeadingsOf(sheet) + 1, 4).Text.ShouldBe(specification);
    }

    [Fact]
    public async Task Long_terms_are_all_there_in_both()
    {
        var body = string.Join('\n', Enumerable.Range(1, 120).Select(clause => $"{clause}. {string.Join(' ', Enumerable.Repeat($"clause{clause}", 40))}"));
        var one = string.Join(' ', Enumerable.Range(1, 1500).Select(word => $"word{word}"));
        var document = Document() with { Terms = [new ProposalTermText("General", body), new ProposalTermText("In one line", one)] };

        var text = Whole(await PdfAsync(document));
        text.ShouldContain("120. clause120");
        text.ShouldContain("word1500");

        var words = TextOf(await ExcelAsync(document));
        words.ShouldContain(line => line.StartsWith("120. clause120", StringComparison.Ordinal));
        string.Join(' ', words).ShouldContain(one, Case.Sensitive, "a line that is too long for one row goes on in the next, cut between words");
    }

    [Fact]
    public async Task Many_items_run_onto_more_pages_and_the_totals_stay_together()
    {
        var items = Enumerable.Range(1, 90).Select(number => Example[number % 3] with { Number = number, CustomerLine = $"{number * 10:D5}" }).ToArray();

        var pdf = await PdfAsync(Document(items));

        pdf.Pages.Count.ShouldBeGreaterThan(3);
        pdf.Pages.Count(page => page.Lines.Any(line => line.Contains("Total with VAT", StringComparison.Ordinal))).ShouldBe(1);
        var totals = pdf.Pages.Single(page => page.Lines.Any(line => line.Contains("Total with VAT", StringComparison.Ordinal)));
        totals.Lines.ShouldContain(line => line.Contains("Total without VAT", StringComparison.Ordinal));
        totals.Lines.ShouldContain(line => line.Contains("VAT 5%", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_heading_and_every_ordinary_number_is_whole(bool references)
    {
        var item = Example[0] with { CustomerLine = references ? "00010" : null, MaterialNumber = references ? "600015830112" : null, Quantity = 12500m, UnitPrice = 1234567.89m, Amount = 12345678.90m };

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(Writer.Pdf(Document([item])));
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToList();

        foreach (var whole in new[] { "Description", "Quantity", "Delivery", "Amount", "12,500", "1,234,567.89", "12,345,678.90", "3,087.32" }.Concat(references ? ["material", "600015830112", "00010"] : Array.Empty<string>()))
        {
            words.ShouldContain(whole);
        }
    }

    // ---- what they do not say ------------------------------------------------------------------------------------------------

    [Fact]
    public void Neither_file_can_name_a_supplier_a_cost_or_the_companys_own_RFQ_because_there_is_nowhere_to_put_one()
    {
        // The document is made from types that have no field for any of it (docs/adr/0071): this keeps it that way.
        typeof(ProposalDocument).GetProperties().Select(property => property.Name).Order().ToList().ShouldBe(
        [
            "Attention", "CompanyLines", "CompanyName", "Currency", "CustomerLines", "CustomerName", "CustomerRfqNumber", "Date", "Decimals", "DeliveryTerms", "IsDraft", "Items", "Number", "PaymentTerms", "Revision",
            "Terms", "Total", "TotalWithVat", "ValidUntil", "VatAmount", "VatPercent",
        ]);
        typeof(ProposalDocumentItem).GetProperties().Select(property => property.Name).Order().ToList().ShouldBe(
            ["Amount", "CustomerLine", "DeliveryDays", "Description", "Manufacturer", "MaterialNumber", "Number", "PartNumber", "PriceDecimals", "Quantity", "Specification", "Unit", "UnitPrice"]);
    }

    [Fact]
    public void Neither_file_says_who_made_it_or_where()
    {
        var parts = Parts(Writer.Xlsx(Document()));
        parts.Keys.ShouldNotContain(name => name.StartsWith("docProps", StringComparison.OrdinalIgnoreCase));
        string.Join('\n', parts.Values).ShouldNotContain(Environment.UserName, Case.Insensitive);

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(Writer.Pdf(Document()));
        (pdf.Information.Title, pdf.Information.Author).ShouldBe(("Proposal PRP-26-00001", "Stream Energy FZE"));
        (pdf.Information.Subject, pdf.Information.Keywords).ShouldBe((null, null));
        $"{pdf.Information.Creator} {pdf.Information.Producer}".ShouldNotContain(Environment.UserName, Case.Insensitive);
    }

    /// <summary>Every part of a workbook, as text.</summary>
    private static Dictionary<string, string> Parts(byte[] workbook)
    {
        using var zip = new ZipArchive(new MemoryStream(workbook), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        });
    }
}
