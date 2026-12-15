using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Opening a customer's PDF or Excel file with the libraries that read them, on real files built in code: what comes out is the neutral form the readers work from, and a file that is
/// too big, damaged, or not one of the kinds that are read comes out as a refusal with a code, never as an exception.
/// </summary>
public sealed class SourceDocumentLoaderTests
{
    private const string Pdf = "application/pdf";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly SourceDocumentLoader Loader = new();

    [Fact]
    public async Task A_PDF_comes_out_as_its_pages_of_lines_read_top_to_bottom()
    {
        var content = SampleFiles.Pdf([["REQUEST FOR QUOTATION", "RFQ Number 5000123456", "00010 500000000101 1 EA 0.0 0.0 0 15.01.2027"], ["Short Text :VALVE (RELIEF) \\ AIR", "Class :VALVE"]]);

        var loaded = await Loader.LoadAsync("rfq.pdf", Pdf, content, Ct);

        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        loaded.Value.Kind.ShouldBe(SourceKind.Pdf);
        loaded.Value.FileName.ShouldBe("rfq.pdf");
        loaded.Value.Pages.Select(page => page.Lines).ShouldBe(
        [
            (IReadOnlyList<string>)["REQUEST FOR QUOTATION", "RFQ Number 5000123456", "00010 500000000101 1 EA 0.0 0.0 0 15.01.2027"],
            ["Short Text :VALVE (RELIEF) \\ AIR", "Class :VALVE"],
        ]);
    }

    [Fact]
    public async Task A_workbook_comes_out_as_its_sheets_of_rows_with_the_numbers_as_numbers_and_empty_cells_empty()
    {
        var content = SampleFiles.Xlsx(("First", [["Name", "Quantity"], ["Pump & motor", 2.5], [null, 7]]), ("Second", [["x"]]));

        var loaded = await Loader.LoadAsync("rfq.xlsx", Xlsx, content, Ct);

        loaded.IsSuccess.ShouldBeTrue();
        loaded.Value.Kind.ShouldBe(SourceKind.Workbook);
        loaded.Value.Sheets.Select(sheet => sheet.Name).ShouldBe(["First", "Second"]);
        var first = loaded.Value.Sheets[0];
        first.Cell(0, 0).Text.ShouldBe("Name");
        first.Cell(1, 0).Text.ShouldBe("Pump & motor");
        first.Cell(1, 1).Number.ShouldBe(2.5m);
        first.Cell(1, 1).Text.ShouldBe("2.5");
        first.Cell(2, 0).IsEmpty.ShouldBeTrue();
        first.Cell(2, 1).Number.ShouldBe(7m);
        first.Cell(9, 9).IsEmpty.ShouldBeTrue("a cell that is not there is empty");
    }

    [Fact]
    public async Task Anything_that_is_not_a_PDF_or_an_Excel_file_is_refused()
    {
        var loaded = await Loader.LoadAsync("picture.png", "image/png", [1, 2, 3], Ct);

        loaded.IsFailure.ShouldBeTrue();
        loaded.Error.Code.ShouldBe("rfq_import.unsupported_file");
    }

    [Theory]
    [InlineData(Pdf)]
    [InlineData(Xlsx)]
    [InlineData("application/vnd.ms-excel")]
    public async Task A_file_that_is_damaged_is_refused_with_the_same_words_whatever_is_wrong_with_it(string contentType)
    {
        var loaded = await Loader.LoadAsync("damaged", contentType, "this is not that kind of file"u8.ToArray(), Ct);

        loaded.IsFailure.ShouldBeTrue();
        loaded.Error.Code.ShouldBe("rfq_import.unreadable_file");
        loaded.Error.Message.ShouldContain("damaged");
    }

    [Fact]
    public async Task A_PDF_of_more_pages_than_an_RFQ_has_is_refused()
    {
        var pages = Enumerable.Range(0, SourceDocumentLoader.MaxPages + 1).Select(page => (IReadOnlyList<string>)[$"Page {page}"]).ToList();

        var loaded = await Loader.LoadAsync("big.pdf", Pdf, SampleFiles.Pdf(pages), Ct);

        loaded.IsFailure.ShouldBeTrue();
        loaded.Error.Code.ShouldBe("rfq_import.file_too_large");
    }

    [Fact]
    public async Task A_workbook_of_more_rows_or_more_sheets_than_an_RFQ_has_is_refused()
    {
        var rows = Enumerable.Range(0, SourceDocumentLoader.MaxRows + 1).Select(row => (IReadOnlyList<object?>)[$"row {row}"]).ToList();
        var tall = await Loader.LoadAsync("tall.xlsx", Xlsx, SampleFiles.Xlsx(("Rows", rows)), Ct);
        tall.Error.Code.ShouldBe("rfq_import.file_too_large");

        var sheets = Enumerable.Range(0, SourceDocumentLoader.MaxSheets + 1).Select(index => ($"Sheet {index}", (IReadOnlyList<IReadOnlyList<object?>>)[["x"]])).ToArray();
        var many = await Loader.LoadAsync("many.xlsx", Xlsx, SampleFiles.Xlsx(sheets), Ct);
        many.Error.Code.ShouldBe("rfq_import.file_too_large");

        // Right at the limit is fine.
        var atTheLimit = Enumerable.Range(0, SourceDocumentLoader.MaxRows).Select(row => (IReadOnlyList<object?>)[$"row {row}"]).ToList();
        (await Loader.LoadAsync("limit.xlsx", Xlsx, SampleFiles.Xlsx(("Rows", atTheLimit)), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_list_of_vendors_may_be_far_longer_than_an_RFQ_and_is_read_inside_limits_of_its_own()
    {
        // The limits an RFQ is read inside are written once more in SourceLimits.Rfq, which is what the loader uses when none is given.
        (SourceLimits.Rfq.MaxRows, SourceLimits.Rfq.MaxColumns, SourceLimits.Rfq.MaxCells).ShouldBe((SourceDocumentLoader.MaxRows, SourceDocumentLoader.MaxColumns, SourceDocumentLoader.MaxCells));

        var rows = Enumerable.Range(0, SourceDocumentLoader.MaxRows + 1).Select(row => (IReadOnlyList<object?>)[$"row {row}", "x"]).ToList();
        var content = SampleFiles.Xlsx(("Vendors", rows));

        (await Loader.LoadAsync("vendors.xlsx", Xlsx, content, Ct)).Error.Code.ShouldBe("rfq_import.file_too_large");
        var loaded = await Loader.LoadAsync("vendors.xlsx", Xlsx, content, SourceLimits.MasterList, Ct);
        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        loaded.Value.Sheets.Single().Rows.Count.ShouldBe(SourceDocumentLoader.MaxRows + 1);

        // A list is as long as the limits say and no longer.
        var past = Enumerable.Range(0, SourceLimits.MasterList.MaxRows + 1).Select(row => (IReadOnlyList<object?>)[$"row {row}"]).ToList();
        (await Loader.LoadAsync("past.xlsx", Xlsx, SampleFiles.Xlsx(("Vendors", past)), SourceLimits.MasterList, Ct)).Error.Code.ShouldBe("rfq_import.file_too_large");
    }

    [Fact]
    public async Task Columns_past_the_limit_are_not_read_and_the_time_a_file_may_take_is_the_limits()
    {
        var wide = Enumerable.Range(0, 30).Select(column => (object?)$"c{column}").ToList();
        var loaded = await Loader.LoadAsync("wide.xlsx", Xlsx, SampleFiles.Xlsx(("Vendors", [wide])), SourceLimits.MasterList, Ct);

        loaded.Value.Sheets.Single().Rows.Single().Count.ShouldBe(SourceLimits.MasterList.MaxColumns);
        SourceLimits.MasterList.TimeLimit.ShouldBeGreaterThan(SourceLimits.Rfq.TimeLimit);
    }
}
