using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>A printed or exported page (docs/adr/0050), written as Excel and as PDF and read back: the words of the cells, numbers as numbers, the facts above the table, and a long list over several pages.</summary>
public sealed class TableDocumentWriterTests
{
    private const string Pdf = "application/pdf";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly TableDocumentWriter Writer = new();
    private static readonly SourceDocumentLoader Loader = new();

    private static TableDocument Document(IReadOnlyList<IReadOnlyList<string>>? rows = null, IReadOnlyList<TableFact>? facts = null) => new(
        "RFQs",
        "Stream Energy FZE",
        ["Office 12, Example Tower", "Tel: +971 4 000 0000"],
        facts ?? [],
        ["Search: valve", "2 rows"],
        [new TableColumn("RFQ number", 1.3), new TableColumn("Title", 2), new TableColumn("Lines", 0.6, IsNumber: true), new TableColumn("Status", 1.2)],
        rows ?? [["RFQ-26-00001", "Transformers", "9", "Approved"], ["RFQ-26-00002", "=1+1 & <valves>", "2.5", "Draft"]],
        "Ada Lovelace",
        new DateOnly(2026, 12, 12));

    private static async Task<SourceDocument> LoadAsync(string name, string type, byte[] content)
    {
        var loaded = await Loader.LoadAsync(name, type, content, Ct);
        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        return loaded.Value;
    }

    [Fact]
    public async Task The_Excel_file_has_the_letterhead_the_notes_the_headings_and_a_row_for_each_row_with_numbers_as_numbers()
    {
        var sheet = (await LoadAsync("x.xlsx", Xlsx, Writer.Xlsx(Document()))).Sheets.ShouldHaveSingleItem();

        sheet.Name.ShouldBe("RFQs");
        var text = sheet.Rows.SelectMany(row => row.Select(cell => cell.Text)).Where(value => !string.IsNullOrEmpty(value)).ToList();
        text.ShouldContain("Stream Energy FZE");
        text.ShouldContain("Office 12, Example Tower");
        text.ShouldContain("Search: valve");
        text.ShouldContain("Prepared by Ada Lovelace on 12 Dec 2026");

        var header = sheet.Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == "RFQ number");
        header.ShouldBeGreaterThan(0);
        sheet.Rows[header].Select(cell => cell.Text).Take(4).ShouldBe(["RFQ number", "Title", "Lines", "Status"]);
        sheet.Cell(header + 1, 0).Text.ShouldBe("RFQ-26-00001");
        sheet.Cell(header + 1, 2).Number.ShouldBe(9m);
        sheet.Cell(header + 2, 1).Text.ShouldBe("=1+1 & <valves>", "text that starts with = stays text");
        sheet.Cell(header + 2, 2).Number.ShouldBe(2.5m);
    }

    [Fact]
    public async Task The_PDF_has_the_same_words_and_the_facts_of_a_single_document_above_the_table()
    {
        var facts = new List<TableFact> { new("RFQ number", "RFQ-26-00001"), new("Customer", "GG-1 - Gulf Gas Operations") };

        var pdf = await LoadAsync("x.pdf", Pdf, Writer.Pdf(Document(facts: facts)));

        var text = string.Join('\n', pdf.Pages.SelectMany(page => page.Lines));
        foreach (var expected in new[] { "Stream Energy FZE", "RFQs", "Search: valve", "Prepared by Ada Lovelace", "RFQ number", "GG-1 - Gulf Gas Operations", "Transformers", "RFQ-26-00002", "Approved", "Page 1 of 1" })
        {
            text.ShouldContain(expected);
        }
    }

    [Fact]
    public async Task A_long_table_runs_over_pages_with_its_headings_on_each_and_every_row_is_in_the_Excel_file()
    {
        var rows = Enumerable.Range(1, 150).Select(number => (IReadOnlyList<string>)[$"RFQ-26-{number:D5}", $"A title that is long enough to want a line of its own, number {number}", number.ToString(CultureInfo.InvariantCulture), "Draft"]).ToList();

        var pdf = await LoadAsync("x.pdf", Pdf, Writer.Pdf(Document(rows)));
        var excel = (await LoadAsync("x.xlsx", Xlsx, Writer.Xlsx(Document(rows)))).Sheets[0];

        pdf.Pages.Count.ShouldBeGreaterThan(2);
        pdf.Pages.ShouldAllBe(page => page.Lines.Any(line => line.Contains("RFQ number", StringComparison.Ordinal)), "the headings are repeated on every page");
        excel.Rows.SelectMany(row => row.Select(cell => cell.Text)).Count(value => value is { } text && text.StartsWith("RFQ-26-", StringComparison.Ordinal)).ShouldBe(150);
    }

    [Fact]
    public void Numbers_words_and_headings_are_whole_wherever_the_column_has_room_for_them()
    {
        // Found on a printed list: words were cut by how many letters they have, so a number was in two pieces ("RFQ-26-0041" and "2") in a column with room to spare.
        var document = Document() with
        {
            Columns =
            [
                new("Quotation", 1.2), new("RFQ", 1.2), new("Supplier", 2.4), new("Version", 0.9), new("Received", 1), new("Items", 0.6, IsNumber: true), new("With a price", 0.8, IsNumber: true),
                new("Total", 1.8), new("Status", 1.1), new("Manufacturer", 0.4), new("Quantity", 0.3, IsNumber: true),
            ],
            Rows = [["SQ-26-00001", "RFQ-26-00412", "SUP-2077 · Northwind Valves FZE", "Revision 12", "22 Dec 2026", "3", "2", "1,116,535.00 USD", "Supplier to choose", "WEG", "10"]],
        };

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(Writer.Pdf(document));
        var words = pdf.GetPage(1).GetWords().Select(word => word.Text).ToList();

        foreach (var whole in new[] { "SQ-26-00001", "RFQ-26-00412", "SUP-2077", "Northwind", "Revision", "1,116,535.00", "Supplier", "choose", "Quotation", "Received", "Manufacturer", "Quantity" })
        {
            words.ShouldContain(whole);
        }
    }

    [Fact]
    public void A_word_that_is_wider_than_its_column_is_cut_and_stays_inside_it_and_a_column_is_never_narrower_than_its_heading()
    {
        var wide = new string('W', 40);
        var document = Document() with
        {
            Columns = [new("ID", 1), new("Manufacturer", 0.1), new("Title", 3), new("Next", 3)],
            Rows = [[wide, "", "ITM-" + new string('m', 200), "NEXT"]],
        };

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(Writer.Pdf(document));
        var words = pdf.GetPage(1).GetWords().ToList();

        UglyToad.PdfPig.Core.PdfRectangle Heading(string text) => words.First(word => word.Text == text).BoundingBox;
        var (maker, title, next) = (Heading("Manufacturer"), Heading("Title"), Heading("Next"));
        var ids = words.Where(word => word.Text.Contains("WW", StringComparison.Ordinal)).ToList();
        var titles = words.Where(word => word.Text.Contains("mm", StringComparison.Ordinal)).ToList();
        string.Concat(ids.Select(word => word.Text)).ShouldBe(wide, "nothing of it is lost");
        string.Concat(titles.Select(word => word.Text)).Count(letter => letter == 'm').ShouldBe(200);
        ids.ShouldAllBe(word => word.BoundingBox.Right <= maker.Left);
        titles.ShouldAllBe(word => word.BoundingBox.Right <= next.Left);
        maker.Right.ShouldBeLessThan(title.Left);
    }

    [Fact]
    public async Task A_title_that_cannot_be_a_sheet_name_is_made_into_one()
    {
        var document = Document() with { Title = "RFQ: a/b [c] ? * a name that is far too long to be the name of a sheet in Excel" };

        var sheet = (await LoadAsync("x.xlsx", Xlsx, Writer.Xlsx(document))).Sheets.ShouldHaveSingleItem();

        sheet.Name.Length.ShouldBeLessThanOrEqualTo(31);
        sheet.Name.IndexOfAny([':', '\\', '/', '?', '*', '[', ']']).ShouldBe(-1);
    }
}
