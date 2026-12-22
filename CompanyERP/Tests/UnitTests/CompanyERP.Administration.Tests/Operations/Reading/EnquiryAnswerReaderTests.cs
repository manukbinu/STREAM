using System.Globalization;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;

namespace CompanyERP.Administration.Tests.Operations.Reading;

/// <summary>
/// Our own sheet when a supplier sends it back (docs/adr/0067): how it is known, which row is which item, and that nothing is taken that is not certain. The sheet the application really writes, filled in and
/// opened again, is read in the integration tests; here the cells are written by the tests, so that every odd thing a supplier can do has its place.
/// </summary>
public sealed class EnquiryAnswerReaderTests
{
    private static readonly string[] Asked =
    [
        EnquirySheetNames.Number, EnquirySheetNames.ItemId, EnquirySheetNames.Description, EnquirySheetNames.Specification, EnquirySheetNames.Manufacturer, EnquirySheetNames.PartNumber,
        EnquirySheetNames.Quantity, EnquirySheetNames.Unit, EnquirySheetNames.NeededBy,
    ];

    private static readonly string[] Answers =
    [
        EnquirySheetNames.UnitPrice, EnquirySheetNames.Currency, EnquirySheetNames.DeliveryDays, EnquirySheetNames.CountryOfOrigin, EnquirySheetNames.OfferedManufacturer, EnquirySheetNames.OfferedPartNumber,
        EnquirySheetNames.Remarks,
    ];

    /// <summary>What the supplier wrote in one row: a number stays a number, as Excel keeps it.</summary>
    private sealed record Row(object? Number, string? Item, object? Price = null, object? Currency = null, object? Days = null, object? Country = null, object? Maker = null, object? Part = null, object? Remarks = null);

    private static SourceCell Cell(object? value) => value switch
    {
        null => SourceCell.Empty,
        int number => new SourceCell(number.ToString(CultureInfo.InvariantCulture), number),
        decimal number => new SourceCell(number.ToString(CultureInfo.InvariantCulture), number),
        SourceCell cell => cell,
        DateOnly date => new SourceCell(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " 00:00:00", Date: date),
        _ => new SourceCell((string)value),
    };

    private static IReadOnlyList<SourceCell> Cells(params object?[] values) => [.. values.Select(Cell)];

    private static SourceSheet Sheet(object? revision, params Row[] rows) => new(
        "Enquiry",
        [
            Cells("The company"),
            Cells("P.O. Box 1, Abu Dhabi"),
            Cells(),
            Cells(revision is null ? "REQUEST FOR QUOTATION" : "REQUEST FOR QUOTATION, REVISION"),
            Cells(EnquirySheetNames.RfqNumber, null, "RFQ-26-00012"),
            .. revision is null ? Array.Empty<IReadOnlyList<SourceCell>>() : [Cells(EnquirySheetNames.Revision, null, revision)],
            Cells("Date", null, new DateOnly(2026, 12, 1)),
            Cells(EnquirySheetNames.SupplierId, null, "SUP-7"),
            Cells("Supplier", null, "A supplier"),
            Cells(EnquirySheetNames.QuotePricesIn, null, "USD"),
            Cells(),
            Cells([.. Asked, .. Answers]),
            .. rows.Select(row => Cells(row.Number, row.Item, "What it is", null, null, null, 2, "PCS", null, row.Price, row.Currency, row.Days, row.Country, row.Maker, row.Part, row.Remarks)),
            Cells(),
            Cells("Please fill in the shaded columns, and send this file back quoting the RFQ number."),
        ]);

    private static AnsweredSheet Read(params Row[] rows) => EnquiryAnswerReader.Read(SourceDocument.Workbook("anything.xlsx", [Sheet(null, rows)])).ShouldNotBeNull();

    private static QuotationLineAsked Line(int number, string? item) => new(number, number + 100, number + 200, item, "What it is", null, null, null, 2, null, "PCS", null);

    /// <summary>Two items were asked for, 1 and 2, in dollars.</summary>
    private static SheetAnswers Fit(AnsweredSheet sheet, string? currency = "USD") => EnquiryAnswerReader.Fit(sheet, [Line(1, "ITM-1"), Line(2, "ITM-2")], currency);

    private static QuotationNote Only(SheetAnswers answers, string code)
    {
        var note = answers.Notes.ShouldHaveSingleItem();
        note.Code.ShouldBe(code);
        return note;
    }

    // --- how it is known ---

    [Fact]
    public void It_is_known_by_its_headings_and_says_what_it_was_made_for()
    {
        var sheet = Read(new Row(1, "ITM-1", 12.5m), new Row(2, "ITM-2"));

        (sheet.RfqNumber, sheet.SupplierCode, sheet.Revision, sheet.HasPrices).ShouldBe(("RFQ-26-00012", "SUP-7", 0, true));
        sheet.Rows.Select(row => (row.Number, row.ItemCode)).ShouldBe([(1, "ITM-1"), (2, "ITM-2")]);
        sheet.Rows[0].Row.ShouldBe(12, "as Excel counts them");
    }

    [Theory]
    [InlineData(3)]
    [InlineData("3")]
    public void The_sheet_of_a_revision_says_which(object revision) =>
        EnquiryAnswerReader.Read(SourceDocument.Workbook("a.xlsx", [Sheet(revision, new Row(1, "ITM-1"))])).ShouldNotBeNull().Revision.ShouldBe(3);

    [Fact]
    public void Another_workbook_a_PDF_and_a_sheet_without_our_number_are_not_ours()
    {
        EnquiryAnswerReader.Read(SourceDocument.Workbook("prices.xlsx", [SourceSheet.OfText("Prices", [["Item", "Unit price"], ["A", "1"]])])).ShouldBeNull();
        EnquiryAnswerReader.Read(SourceDocument.Workbook("empty.xlsx", [])).ShouldBeNull();
        EnquiryAnswerReader.Read(SourceDocument.PdfOfLines("offer.pdf", ["RFQ number RFQ-26-00012"])).ShouldBeNull();

        var headless = SourceSheet.OfText("Enquiry", [[.. Asked, .. Answers], ["1", "ITM-1"]]);
        EnquiryAnswerReader.Read(SourceDocument.Workbook("table only.xlsx", [headless])).ShouldBeNull();
    }

    [Fact]
    public void Columns_that_moved_headings_that_were_wrapped_and_a_label_that_moved_are_still_found()
    {
        var sheet = new SourceSheet("Sheet1",
        [
            Cells(null, "rfq number:", "RFQ-26-00012"),
            Cells(null, "Supplier ID", null, null, "SUP-7"),
            Cells("Unit\n price ", "Remark of ours", "#", " our item id", "CURRENCY"),
            Cells(7.25m, "x", 1, "itm-1 ", "eur"),
        ]);

        var read = EnquiryAnswerReader.Read(SourceDocument.Workbook("moved.xlsx", [sheet])).ShouldNotBeNull();

        (read.RfqNumber, read.SupplierCode).ShouldBe(("RFQ-26-00012", "SUP-7"));
        var answers = Fit(read);
        answers.ByNumber.Keys.ShouldBe([1]);
        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(7.25m, "EUR"));
        answers.Notes.ShouldBeEmpty();
    }

    [Fact]
    public void Of_a_copy_and_the_sheet_the_one_with_prices_is_taken()
    {
        var read = EnquiryAnswerReader.Read(SourceDocument.Workbook("two.xlsx", [Sheet(null, new Row(1, "ITM-1")), Sheet(2, new Row(1, "ITM-1", 5))]));

        read.ShouldNotBeNull().Revision.ShouldBe(2);
        EnquiryAnswerReader.Read(SourceDocument.Workbook("empty one.xlsx", [Sheet(1, new Row(1, "ITM-1"))])).ShouldNotBeNull().HasPrices.ShouldBeFalse();
    }

    // --- what is taken ---

    [Fact]
    public void Everything_the_supplier_filled_in_is_taken_in_whatever_order_the_rows_are()
    {
        var answers = Fit(Read(
            new Row(2, "ITM-2", "0.5", "AED", "30 days", "Italy", "Another maker", 4012345678901m, "Packing included\r\nNo returns"),
            new Row(1, "ITM-1", 1250.75m, "usd", 14, "Germany")));

        answers.Notes.ShouldBeEmpty();
        answers.PricedCount.ShouldBe(2);
        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(1250.75m, "USD", 14, "Germany"));
        answers.ByNumber[2].ShouldBe(new QuotationLineAnswer(0.5m, "AED", 30, "Italy", "Another maker", "4012345678901", "Packing included\nNo returns"));
    }

    [Fact]
    public void An_item_the_supplier_says_nothing_about_has_no_answer_and_is_not_pointed_out()
    {
        var answers = Fit(Read(new Row(1, "ITM-1", 3, "USD"), new Row(2, "ITM-2", Currency: "USD")));

        answers.ByNumber.Keys.ShouldBe([1]);
        answers.Notes.ShouldBeEmpty();
    }

    [Fact]
    public void An_answer_without_a_price_is_an_answer()
    {
        var answers = Fit(Read(new Row(1, "ITM-1", Remarks: "We do not offer this")));

        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(Remarks: "We do not offer this"));
        answers.PricedCount.ShouldBe(0);
        answers.Notes.ShouldBeEmpty();
    }

    // --- prices ---

    [Theory]
    [InlineData("1,250.00")]
    [InlineData("1.250,00")]
    [InlineData("1.250")]
    [InlineData("12.500")]
    [InlineData("12,5")]
    [InlineData("USD 12.50")]
    [InlineData("12.50 / 13.00")]
    [InlineData("on request")]
    [InlineData("-5")]
    [InlineData("1e5")]
    public void A_price_that_is_not_a_plain_number_is_left_empty_and_shown_as_the_supplier_wrote_it(string price)
    {
        var answers = Fit(Read(new Row(1, "ITM-1", price, "USD", 10)));

        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(null, "USD", 10));
        Only(answers, QuotationNoteCodes.PriceNotANumber).Message.ShouldBe($"The price is not a plain number, so it was left empty: item 1 ('{price}').");
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData(" 12.50 ", 12.5)]
    [InlineData("0.125", 0.125)]
    [InlineData("1250.500", 1250.5)]
    [InlineData("0", 0)]
    public void A_price_written_as_a_plain_number_is_one(string price, double expected)
    {
        var answers = Fit(Read(new Row(1, "ITM-1", price, "USD")));

        answers.ByNumber[1].UnitPrice.ShouldBe((decimal)expected);
        answers.Notes.ShouldBeEmpty();
    }

    [Fact]
    public void A_date_a_negative_number_and_an_impossible_one_are_no_prices()
    {
        foreach (var price in new object[] { new DateOnly(2026, 12, 1), -5m, 1_000_000_000_000m })
        {
            var answers = Fit(Read(new Row(1, "ITM-1", price, "USD", 10)));
            answers.ByNumber[1].UnitPrice.ShouldBeNull();
            Only(answers, QuotationNoteCodes.PriceNotANumber);
        }
    }

    [Fact]
    public void A_price_with_more_decimals_than_are_kept_is_rounded_and_says_so()
    {
        var answers = Fit(Read(new Row(1, "ITM-1", 0.012345m, "USD")));

        answers.ByNumber[1].UnitPrice.ShouldBe(0.0123m);
        Only(answers, QuotationNoteCodes.PriceRounded).Message.ShouldContain("item 1 ('0.012345')");
    }

    // --- currencies and delivery ---

    [Fact]
    public void A_missing_currency_is_the_one_that_was_asked_for_and_that_is_pointed_out_once()
    {
        var answers = Fit(Read(new Row(1, "ITM-1", 3), new Row(2, "ITM-2", 4)));

        answers.ByNumber.Values.Select(answer => answer.Currency).ShouldBe(["USD", "USD"]);
        Only(answers, QuotationNoteCodes.CurrencyAssumed).Message.ShouldBe("The supplier gave no currency. USD, which was asked for, was taken: item 1, item 2.");
    }

    [Fact]
    public void Where_none_was_asked_for_either_the_currency_stays_empty()
    {
        var answers = Fit(Read(new Row(1, "ITM-1", 3)), currency: null);

        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(3));
        Only(answers, QuotationNoteCodes.CurrencyMissing);
    }

    [Theory]
    [InlineData("Dhs")]
    [InlineData("Euro")]
    [InlineData("$")]
    public void A_word_for_a_currency_is_not_a_currency_code_and_the_one_asked_for_is_not_put_in_its_place(string currency)
    {
        var answers = Fit(Read(new Row(1, "ITM-1", 3, currency)));

        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(3));
        Only(answers, QuotationNoteCodes.CurrencyUnknown).Message.ShouldContain($"item 1 ('{currency}')");
    }

    /// <summary>A number that Excel shows with something beside it.</summary>
    private static SourceCell Shown(decimal number, string sign) => new(number.ToString(CultureInfo.InvariantCulture), number, Sign: sign);

    [Theory]
    [InlineData("€", "EUR")]
    [InlineData("US$", "USD")]
    [InlineData("AED", "AED")]
    [InlineData("chf", "CHF")]
    [InlineData("د.إ.\u200F", "AED")]
    public void A_currency_that_is_written_into_the_price_is_the_supplier_s_and_not_the_one_asked_for(string sign, string currency)
    {
        var answers = Fit(Read(new Row(1, "ITM-1", Shown(12.5m, sign))), currency: "GBP");

        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(12.5m, currency));
        answers.Notes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("$")]
    [InlineData("£")]
    [InlineData("Dhs")]
    [InlineData("per unit")]
    public void A_sign_that_can_stand_for_several_and_a_word_leave_the_currency_to_a_person(string sign)
    {
        var answers = Fit(Read(new Row(1, "ITM-1", Shown(12.5m, sign))));

        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(12.5m));
        Only(answers, QuotationNoteCodes.CurrencyUnknown).Message.ShouldContain($"item 1 ('{sign}')");
    }

    [Theory]
    [InlineData("$", "USD")]
    [InlineData("$", "AUD")]
    [InlineData("£", "gbp")]
    [InlineData("€", "EUR")]
    [InlineData("per unit", "USD")]
    public void The_column_of_the_currency_counts_where_the_sign_does_not_speak_against_it(string sign, string currency)
    {
        var answers = Fit(Read(new Row(1, "ITM-1", Shown(12.5m, sign), currency)));

        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(12.5m, currency.ToUpperInvariant()));
        answers.Notes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("€", "USD")]
    [InlineData("$", "AED")]
    [InlineData("£", "USD")]
    [InlineData("EUR", "USD")]
    public void A_price_shown_in_another_currency_than_the_one_beside_it_leaves_it_to_a_person(string sign, string currency)
    {
        var answers = Fit(Read(new Row(1, "ITM-1", Shown(12.5m, sign), currency)));

        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(12.5m));
        Only(answers, QuotationNoteCodes.CurrencyUnclear).Message.ShouldEndWith($": item 1 ('{sign} 12.5' and '{currency}').");
    }

    [Fact]
    public void A_percentage_is_no_price_and_is_shown_as_the_supplier_wrote_it()
    {
        var sheet = Read(new Row(1, "ITM-1", Shown(0.155m, SourceCell.Percent), Days: 10));

        sheet.HasPrices.ShouldBeFalse();
        var answers = Fit(sheet);
        answers.ByNumber[1].ShouldBe(new QuotationLineAnswer(DeliveryDays: 10));
        Only(answers, QuotationNoteCodes.PriceNotANumber).Message.ShouldBe("The price is not a plain number, so it was left empty: item 1 ('15.5%').");
    }

    [Theory]
    [InlineData("6-8 weeks")]
    [InlineData("4 weeks")]
    [InlineData("ex stock")]
    [InlineData("9999")]
    public void A_delivery_time_that_is_not_a_number_of_days_is_left_empty(string days)
    {
        var answers = Fit(Read(new Row(1, "ITM-1", 3, "USD", days)));

        answers.ByNumber[1].DeliveryDays.ShouldBeNull();
        Only(answers, QuotationNoteCodes.DeliveryNotANumber).Message.ShouldContain($"item 1 ('{days}')");
    }

    [Fact]
    public void Half_a_day_and_a_date_are_no_number_of_days()
    {
        Fit(Read(new Row(1, "ITM-1", 3, "USD", 10.5m))).ByNumber[1].DeliveryDays.ShouldBeNull();
        Fit(Read(new Row(1, "ITM-1", 3, "USD", new DateOnly(2027, 1, 31)))).ByNumber[1].DeliveryDays.ShouldBeNull();
        Fit(Read(new Row(1, "ITM-1", 3, "USD", 0))).ByNumber[1].DeliveryDays.ShouldBe(0);
    }

    // --- rows that are not certain ---

    [Fact]
    public void A_row_whose_number_and_item_do_not_agree_is_left_out_and_pointed_out()
    {
        var answers = Fit(Read(new Row(1, "ITM-2", 3), new Row(9, "ITM-9", 4), new Row(null, "ITM-1", 5), new Row(2, null, 6)));

        answers.ByNumber.ShouldBeEmpty();
        Only(answers, QuotationNoteCodes.RowNotAsked).Message.ShouldEndWith("row 12 (1, ITM-2), row 13 (9, ITM-9), row 14 (ITM-1), row 15 (2).");
    }

    [Fact]
    public void An_item_without_an_ID_is_known_by_its_number_alone()
    {
        var answers = EnquiryAnswerReader.Fit(Read(new Row(3, null, 8, "USD")), [Line(1, "ITM-1"), Line(3, null)], "USD");

        answers.ByNumber[3].UnitPrice.ShouldBe(8);
        answers.Notes.ShouldBeEmpty();
    }

    [Fact]
    public void An_item_that_is_answered_twice_is_not_answered()
    {
        var answers = Fit(Read(new Row(1, "ITM-1", 3, "USD"), new Row(1, "ITM-1", 2, "USD", Remarks: "Alternative"), new Row(2, "ITM-2", 4, "USD"), new Row(2, "ITM-2")));

        answers.ByNumber.Keys.ShouldBe([2], "the second row of item 2 is empty, so there is only one answer");
        Only(answers, QuotationNoteCodes.ItemTwice).Message.ShouldEndWith(": item 1.");
    }

    [Fact]
    public void Prices_that_belong_to_no_item_are_pointed_out()
    {
        var sheet = Sheet(null, new Row(1, "ITM-1", 3, "USD"));
        var freight = Cells(null, null, "Freight charges", null, null, null, null, null, null, 250, "USD");
        var read = EnquiryAnswerReader.Read(SourceDocument.Workbook("a.xlsx", [sheet with { Rows = [.. sheet.Rows, freight] }])).ShouldNotBeNull();

        var answers = Fit(read);

        answers.ByNumber.Keys.ShouldBe([1]);
        Only(answers, QuotationNoteCodes.RowWithoutItem).Message.ShouldContain("('Freight charges')");
    }

    [Fact]
    public void Many_of_a_kind_are_one_remark()
    {
        var asked = Enumerable.Range(1, 30).Select(number => Line(number, $"ITM-{number}")).ToList();
        var read = Read([.. asked.Select(line => new Row(line.Number, line.ItemCode, "TBA", "USD"))]);

        var note = Only(EnquiryAnswerReader.Fit(read, asked, "USD"), QuotationNoteCodes.PriceNotANumber);

        note.Message.ShouldEndWith("item 8 ('TBA') and 22 more.");
    }

    [Fact]
    public void A_text_that_is_too_long_is_cut_and_says_so()
    {
        var answers = Fit(Read(new Row(1, "ITM-1", 3, "USD", Country: new string('x', SupplierQuotationLine.MaxCountryOfOrigin + 1))));

        answers.ByNumber[1].CountryOfOrigin!.Length.ShouldBe(SupplierQuotationLine.MaxCountryOfOrigin);
        Only(answers, QuotationNoteCodes.TextCut);
    }

    [Fact]
    public void Whatever_is_taken_can_be_kept()
    {
        var long4000 = new string('y', 4000);
        var answers = Fit(Read(new Row(1, "ITM-1", 999_999_999_999.9999m, "usd", 3650, long4000, long4000, long4000, long4000)));
        var quotation = SupplierQuotationLine.Create(Revision(), Line(1, "ITM-1"));

        quotation.Answer(answers.ByNumber[1]).ShouldBeTrue();
        quotation.Answered().ShouldBe(answers.ByNumber[1]);
    }

    private static SupplierQuotationRevision Revision()
    {
        var rfq = (Rfq)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Rfq));
        return SupplierQuotationRevision.FirstOf(SupplierQuotation.ByMail("SQ-26-00001", rfq, 7), new QuotationAsked(null, null, null, null, null), null);
    }

    [Theory]
    [InlineData("USD", true)]
    [InlineData(" aed ", true)]
    [InlineData("DHS", false)]
    [InlineData("XXX", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_currency_there_is_is_known(string? code, bool known) => Currencies.IsKnown(code).ShouldBe(known);
}
