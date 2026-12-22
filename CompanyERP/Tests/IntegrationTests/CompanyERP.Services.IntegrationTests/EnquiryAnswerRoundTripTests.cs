using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The sheet the application really writes for a supplier (docs/adr/0049, 0067), filled in and opened again with the library that opens any file a person sends: the one that writes it and the one that reads
/// the answers cannot drift apart without one of these tests failing.
/// </summary>
public sealed class EnquiryAnswerRoundTripTests
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly EnquirySheetWriter Writer = new();
    private static readonly SourceDocumentLoader Loader = new();

    private static EnquirySheetLine Line(int number, IReadOnlyList<EnquirySheetCertificate>? certificates = null, string? changed = null) =>
        new(number, $"ITM-{number:D4}", $"VALVE, NUMBER {number}", "As drawn\nand painted", "COMEM", $"PN-{number}", number, "EA", new DateOnly(2027, 1, 15), certificates, changed);

    private static byte[] Sheet(IReadOnlyList<EnquirySheetLine> lines, int revision = 0, IReadOnlyList<string>? changes = null) => Writer.Xlsx(new EnquirySheet(
        "Stream Energy FZE",
        ["Office 12, Example Tower", "Tel: +971 4 000 0000"],
        "RFQ-26-00012",
        new DateOnly(2026, 12, 12),
        "SED-S001",
        "Example Trading LLC",
        new DateOnly(2026, 12, 20),
        "USD",
        "DDU",
        lines,
        revision,
        changes));

    private static async Task<AnsweredSheet> ReadAsync(byte[] file)
    {
        var loaded = await Loader.LoadAsync("Whatever they call it.xlsx", Xlsx, file, Ct);
        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        return EnquiryAnswerReader.Read(loaded.Value).ShouldNotBeNull();
    }

    private static IReadOnlyList<QuotationLineAsked> Asked(params int[] numbers) =>
        [.. numbers.Select(number => new QuotationLineAsked(number, number + 100, number + 200, $"ITM-{number:D4}", $"VALVE, NUMBER {number}", null, null, null, number, null, "EA", null))];

    [Fact]
    public async Task The_sheet_is_known_as_ours_before_anything_is_written_in_it()
    {
        var sheet = await ReadAsync(Sheet([Line(1), Line(2)]));

        (sheet.RfqNumber, sheet.SupplierCode, sheet.Revision, sheet.HasPrices).ShouldBe(("RFQ-26-00012", "SED-S001", 0, false));
        sheet.Rows.Where(row => row.Number is not null).Select(row => (row.Number, row.ItemCode)).ShouldBe([(1, "ITM-0001"), (2, "ITM-0002")]);
        EnquiryAnswerReader.Fit(sheet, Asked(1, 2), "USD").ByNumber.ShouldBeEmpty();
    }

    [Fact]
    public async Task Everything_a_supplier_can_fill_in_comes_back_as_it_was_written()
    {
        var filled = FilledSheet.Of(Sheet([Line(1), Line(2)]), new Dictionary<int, Dictionary<string, object?>>
        {
            [1] = new()
            {
                [EnquirySheetNames.UnitPrice] = 1234.5m,
                [EnquirySheetNames.Currency] = "eur",
                [EnquirySheetNames.DeliveryDays] = 45,
                [EnquirySheetNames.CountryOfOrigin] = "Italy",
                [EnquirySheetNames.OfferedManufacturer] = "COMEM S.p.A.",
                [EnquirySheetNames.OfferedPartNumber] = "PN-1/B",
                [EnquirySheetNames.Remarks] = "Painted grey",
            },
            [2] = new() { [EnquirySheetNames.UnitPrice] = "2500.00", [EnquirySheetNames.Currency] = "USD" },
        });

        var answers = EnquiryAnswerReader.Fit(await ReadAsync(filled), Asked(1, 2), "USD");

        answers.Notes.ShouldBeEmpty();
        var one = answers.ByNumber[1];
        (one.UnitPrice, one.Currency, one.DeliveryDays, one.CountryOfOrigin, one.OfferedManufacturer, one.OfferedPartNumber, one.Remarks).ShouldBe((1234.5m, "EUR", 45, "Italy", "COMEM S.p.A.", "PN-1/B", "Painted grey"));
        (answers.ByNumber[2].UnitPrice, answers.ByNumber[2].Currency).ShouldBe((2500m, "USD"));
    }

    [Fact]
    public async Task A_currency_or_a_percent_sign_that_was_typed_into_the_price_is_not_lost()
    {
        // Excel makes a number of what a person types, and keeps the sign as the way to show it.
        var filled = FilledSheet.Of(Sheet([.. Enumerable.Range(1, 8).Select(number => Line(number))]), new Dictionary<int, Dictionary<string, object?>>
        {
            [1] = new() { [EnquirySheetNames.UnitPrice] = new FilledSheet.Shown(12.5m, "[$€-2]\\ #,##0.00") },
            [2] = new() { [EnquirySheetNames.UnitPrice] = new FilledSheet.Shown(0.15m, null, OwnFormat: 9) },
            [3] = new() { [EnquirySheetNames.UnitPrice] = new FilledSheet.Shown(99m, null, OwnFormat: 44) },
            [4] = new() { [EnquirySheetNames.UnitPrice] = new FilledSheet.Shown(7m, "_-[$£-809]* #,##0.00_-;\\-[$£-809]* #,##0.00_-"), [EnquirySheetNames.Currency] = "USD" },
            [5] = new() { [EnquirySheetNames.UnitPrice] = new FilledSheet.Shown(8m, "\"$\"#,##0.00_);[Red]\\(\"$\"#,##0.00\\)"), [EnquirySheetNames.Currency] = "USD" },
            [6] = new() { [EnquirySheetNames.UnitPrice] = new FilledSheet.Shown(1250m, null, OwnFormat: 4) },
            [7] = new() { [EnquirySheetNames.UnitPrice] = new FilledSheet.Shown(1250m, "[$AED]\\ #,##0.00") },
            [8] = new() { [EnquirySheetNames.UnitPrice] = new FilledSheet.Shown(1250m, null, OwnFormat: 43) },
        });

        var answers = EnquiryAnswerReader.Fit(await ReadAsync(filled), Asked(1, 2, 3, 4, 5, 6, 7, 8), "USD");

        answers.ByNumber.Select(answer => (answer.Key, answer.Value.UnitPrice, answer.Value.Currency))
            .ShouldBe([(1, 12.5m, "EUR"), (3, 99m, null), (4, 7m, null), (5, 8m, "USD"), (6, 1250m, "USD"), (7, 1250m, "AED"), (8, 1250m, "USD")]);
        answers.Notes.Select(note => note.Code).ShouldBe([QuotationNoteCodes.PriceNotANumber, QuotationNoteCodes.CurrencyUnknown, QuotationNoteCodes.CurrencyUnclear, QuotationNoteCodes.CurrencyAssumed]);
        answers.Notes.Select(note => note.Message[(note.Message.LastIndexOf(": ", StringComparison.Ordinal) + 2)..]).ShouldBe(["item 2 ('15%').", "item 3 ('$').", "item 4 ('£ 7' and 'USD').", "item 6, item 8."]);
    }

    [Fact]
    public async Task The_columns_that_only_some_sheets_have_do_not_move_the_answers()
    {
        // Certificates are asked for and the sheet is a revision's, so it has both of the columns that others lack, and lines above the table that say what changed.
        var sheet = Sheet(
            [Line(1, [new EnquirySheetCertificate("CE", "CE marking", null)], "Quantity: 12 (was 10)"), Line(3, changed: "New item")],
            revision: 2,
            changes: ["Reply by: 1 February 2027 (was 20 December 2026)", "No longer asked for: item 2"]);

        var read = await ReadAsync(FilledSheet.Priced(sheet, [10m, 20m]));

        (read.RfqNumber, read.SupplierCode, read.Revision).ShouldBe(("RFQ-26-00012", "SED-S001", 2));
        var answers = EnquiryAnswerReader.Fit(read, Asked(1, 3), "USD");
        answers.Notes.ShouldBeEmpty();
        answers.ByNumber.Select(answer => (answer.Key, answer.Value.UnitPrice, answer.Value.Currency)).ShouldBe([(1, 10m, "USD"), (3, 20m, "USD")]);
    }

    [Fact]
    public async Task Saved_by_a_spreadsheet_program_sorted_and_shortened_each_price_is_still_on_its_own_item()
    {
        var filled = FilledSheet.Priced(Sheet([Line(1), Line(2), Line(3), Line(4)]), [10m, 20m, 30m, 40m], currency: null);

        var answers = EnquiryAnswerReader.Fit(await ReadAsync(FilledSheet.SavedAgain(filled, 3, 0, 2)), Asked(1, 2, 3, 4), "AED");

        answers.ByNumber.OrderBy(answer => answer.Key).Select(answer => (answer.Key, answer.Value.UnitPrice, answer.Value.Currency)).ShouldBe([(1, 10m, "AED"), (3, 30m, "AED"), (4, 40m, "AED")]);
        answers.Notes.ShouldHaveSingleItem().Code.ShouldBe(QuotationNoteCodes.CurrencyAssumed);
    }

    [Fact]
    public async Task The_sheet_of_one_RFQ_does_not_fit_the_items_of_another()
    {
        var read = await ReadAsync(FilledSheet.Priced(Sheet([Line(1), Line(2)]), [10m, 20m]));

        var answers = EnquiryAnswerReader.Fit(read, [Asked(1)[0] with { ItemCode = "ITM-9999" }], "USD");

        answers.ByNumber.ShouldBeEmpty();
        answers.Notes.ShouldHaveSingleItem().Code.ShouldBe(QuotationNoteCodes.RowNotAsked);
    }
}
