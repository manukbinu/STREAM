using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;

namespace CompanyERP.Administration.Tests.Operations.Reading;

/// <summary>
/// The rules that read a customer's SAP RFQ form and Ariba bid sheet, on text built the way those files read (made-up customer, numbers and items): the head that repeats on every page, a
/// block that a page break splits, the answer to "TPI applicable?" after the buyer's name, the columns found by their names, the dates Excel keeps, and the two files merged.
/// </summary>
public sealed class RfqReadersTests
{
    // ---- the SAP RFQ form (a PDF) ----------------------------------------------------------------------------------------------

    private static string[] Head(string number = "5000123456") =>
    [
        "REQUEST FOR QUOTATION",
        "Gulf Gas Operations LLC",
        "Abu Dhabi,United Ara,",
        "Fax:",
        "Email:",
        "DATE: 03.02.2027",
        $"RFQ Number {number}",
    ];

    private static string[] Block(string unit = "EA", string reference = "00010", string material = "500000000101", string quantity = "1", string date = "15.01.2027", string shortText = "VALVE,RELIEF,AIR,36", string maker = "0020000001 -ACME FITTINGS LTD", string part = "AF-36") =>
    [
        $"{reference} {material} {quantity} {unit} 0.00000 0.00 0 {date}",
        $"Short Text :{shortText}",
        "Old Material Number :",
        "PO Material Text :",
        "Basic Data Text:",
        "RELIEF VALVE AF36",
        "TYPE: AIR",
        "FOR USE WITH MINI-X-PURGE",
        "Classification Text:",
        "Class :VALVE,RELIEF",
        "Characteristics :",
        "BODY MATERIAL :STAINLESS STEEL",
        "BELLOW MATERIAL :---",
        "SIZE :36",
        "SIZE :36",
        "MPN Text:",
        $"Manufacturer Part Number :{part}",
        $"Manufacturer number :{maker}",
        "OEM Part Number :",
        "OEM Model Number :POWER TRANSFORMER 45MVA",
        "OEM Serial Number :SER-1 / SER-2",
        "Drawing Number :DRW-100 - PAGE 507, DRW-80",
        "& 54990",
        "Position Number :",
        "Tag Number :TAG-77",
        "Assembly Number :",
        "Agreement / LineNo. Plant Description / Storage Location Description",
        "Gulf Gas - Main Store",
    ];

    private static SourceDocument Form(string total = "3", string number = "5000123456", int lines = 3)
    {
        var second = Block("EA", "00020", "500000000102", "2", "16.01.2027", "GASKET,SPIRAL,4IN", "0020000002 -SEAL WORKS", "SW-4");
        var third = Block("EA", "00030", "500000000103", "1", "17.01.2027", "BREATHER,SILICAGEL", "0020000001 -ACME FITTINGS LTD", "AF-BR");

        return SourceDocument.PdfOfLines(
            "RFQ 5000123456.pdf",
            [.. Head(number), "RFQ DETAILS", "Buyer Details TPI Applicable ?", "Jane Doe NO", "jane.doe@example.test"],
            [
                .. Head(number),
                "Note: Items(s) Certification requirements available in Appendix1",
                $"Total number of line items : {total}",
                "Total Price VAT Delivery",
                "Item Material Number / Description Quantity Unit Unit Price",
                "(VAT Excluded) % Date",
                .. Block(),
                .. second.Take(12),
            ],
            [.. Head(number), .. second.Skip(12), .. (lines >= 3 ? third : []), "COMMENTS OR SPECIAL INSTRUCTION(PO LONG TEXT) :"],
            [.. Head(number), "INSPECTION/TESTING AND CERTIFICATION REQUIREMENTS", "Requirements Applies to RFQ Lines"]);
    }

    [Fact]
    public void The_form_is_recognised_by_what_it_says_and_nothing_else_is_taken_for_it()
    {
        var reader = new SapRfqFormReader();

        reader.Recognizes(Form()).ShouldBeTrue();
        reader.Recognizes(SourceDocument.PdfOfLines("something.pdf", ["Invoice", "Total 100"])).ShouldBeFalse();
        reader.Recognizes(SourceDocument.Workbook("form.xlsx", [SourceSheet.OfText("a", [["RFQ Number", "1"]])])).ShouldBeFalse();
        RfqLayoutReaders.For(Form())!.Name.ShouldBe("SAP RFQ form");
    }

    [Fact]
    public void The_form_gives_its_number_its_date_and_the_buyer_without_the_answer_to_TPI()
    {
        var reading = new SapRfqFormReader().Read(Form());

        reading.Reader.ShouldBe("SAP RFQ form");
        reading.Header.CustomerRfqNumber.ShouldBe("5000123456");
        reading.Header.RfqDate.ShouldBe(new DateOnly(2027, 2, 3));
        reading.Header.BuyerName.ShouldBe("Jane Doe");
        reading.Header.BuyerEmail.ShouldBe("jane.doe@example.test");
        reading.ExpectedLines.ShouldBe(3);
        reading.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Every_line_is_read_whole_even_where_a_page_break_splits_it_and_the_head_that_repeats_is_not_part_of_it()
    {
        var lines = new SapRfqFormReader().Read(Form()).Lines;

        lines.Select(line => line.LineReference).ShouldBe(["00010", "00020", "00030"]);
        lines.Select(line => line.MaterialNumber).ShouldBe(["500000000101", "500000000102", "500000000103"]);
        lines.Select(line => line.Quantity).ShouldBe([1m, 2m, 1m]);
        lines.Select(line => line.UnitText).ShouldBe(["EA", "EA", "EA"]);
        lines.Select(line => line.RequiredDate).ShouldBe([new DateOnly(2027, 1, 15), new DateOnly(2027, 1, 16), new DateOnly(2027, 1, 17)]);
        lines.Select(line => line.Description).ShouldBe(["VALVE,RELIEF,AIR,36", "GASKET,SPIRAL,4IN", "BREATHER,SILICAGEL"]);

        // The second line is the one the break splits, in the middle of its characteristics.
        lines[1].PartNumber.ShouldBe("SW-4");
        lines[1].ManufacturerName.ShouldBe("SEAL WORKS");
        lines.ShouldAllBe(line => line.Specification != null && !line.Specification.Contains("REQUEST FOR QUOTATION", StringComparison.Ordinal) && !line.Specification.Contains("RFQ Number", StringComparison.Ordinal));
    }

    [Fact]
    public void The_text_of_a_line_becomes_a_specification_a_manufacturer_a_part_number_and_the_facts_that_have_no_column()
    {
        var line = new SapRfqFormReader().Read(Form()).Lines[0];

        // The material's own words, the class, and the characteristics that say something (once each): SAP writes --- where one says nothing.
        line.Specification.ShouldBe("RELIEF VALVE AF36\nTYPE: AIR\nFOR USE WITH MINI-X-PURGE\nClass: VALVE,RELIEF\nBODY MATERIAL: STAINLESS STEEL\nSIZE: 36");
        line.ManufacturerName.ShouldBe("ACME FITTINGS LTD");
        line.PartNumber.ShouldBe("AF-36");

        // What is left is kept with its label, in the order it was written: a value that a page break wrapped is joined, and a blank one is left out.
        line.Extras!.Select(extra => (extra.Label, extra.Value)).ShouldBe(
        [
            ("Manufacturer number", "0020000001 -ACME FITTINGS LTD"),
            ("OEM Model Number", "POWER TRANSFORMER 45MVA"),
            ("OEM Serial Number", "SER-1 / SER-2"),
            ("Drawing Number", "DRW-100 - PAGE 507, DRW-80 & 54990"),
            ("Tag Number", "TAG-77"),
            ("Plant", "Gulf Gas - Main Store"),
        ]);
    }

    [Fact]
    public void A_form_that_says_more_lines_than_were_found_says_so()
    {
        var reading = new SapRfqFormReader().Read(Form(total: "4"));

        reading.Lines.Count.ShouldBe(3);
        var warning = reading.Warnings.ShouldHaveSingleItem();
        (warning.Code, warning.Severity).ShouldBe(("rfq_read.line_count", ReadSeverity.Warning));
        warning.Message.ShouldContain("4 lines");
        warning.Message.ShouldContain("3 were read");
    }

    [Fact]
    public void A_line_with_no_short_text_is_still_a_line_and_says_so()
    {
        var document = SourceDocument.PdfOfLines(
            "form.pdf",
            [.. Head(), "00010 500000000101 5 EA 0.0 0.0 0 15.01.2027", "Old Material Number :", "Basic Data Text:", "PIPE, 2 IN"]);

        var reading = new SapRfqFormReader().Read(document);

        reading.Lines.ShouldHaveSingleItem().Description.ShouldBe("PIPE, 2 IN");
        document = SourceDocument.PdfOfLines("form.pdf", [.. Head(), "00010 500000000101 5 EA 0.0 0.0 0 15.01.2027", "Old Material Number :"]);
        reading = new SapRfqFormReader().Read(document);
        reading.Lines.ShouldHaveSingleItem().Description.ShouldBe("500000000101");
        reading.Warnings.ShouldContain(warning => warning.Code == "rfq_read.no_description" && warning.Line == 1);
    }

    // ---- the Ariba bid sheet (a workbook) --------------------------------------------------------------------------------------

    private static readonly string[] AribaHeader =
    [
        "Number", "Name", "Answer", "Description", "Intend To Respond", "Reason for not bidding", "Currency", "Unit of Measure",
        "* Deviation in Specification", "* Price", "Quantity", "* Manufacturer Name", "* Manufacturer Part Number:", "Discount Amount", "Surcharge Amount",
        "Supplier Part Id", "* Country Of Origin", "* Delivery (In Calendar Days)", "Requested Delivery Date", "Ship To", "InternalNote",
    ];

    private static SourceCell[] Row(params (int Column, SourceCell Cell)[] cells)
    {
        var row = new SourceCell[AribaHeader.Length];
        Array.Fill(row, SourceCell.Empty);
        foreach (var (column, cell) in cells)
        {
            row[column] = cell;
        }

        return row;
    }

    private static IReadOnlyList<SourceCell> Texts(params string[] values) => [.. values.Select(value => new SourceCell(value))];

    private static SourceCell[] Item(string number, string name, decimal quantity, string unit, DateOnly delivery, string note) => Row(
        (0, new SourceCell(number)),
        (1, new SourceCell(name)),
        (3, new SourceCell(name)),
        (6, new SourceCell("usd")),
        (7, new SourceCell(unit)),
        (10, new SourceCell(quantity.ToString(System.Globalization.CultureInfo.InvariantCulture), Number: quantity)),
        (18, new SourceCell($"{delivery:MM/dd/yyyy} 02:55:00", Date: delivery)),
        (19, new SourceCell("MAIN SITE | Abu Dhabi |  |  | United Arab Emirates (AE)")),
        (20, new SourceCell(note)));

    private static SourceDocument Sheet(string fileName = "RFQ 5000123456-VALVES - RFQ.xls") => SourceDocument.Workbook(
        fileName,
        [
            SourceSheet.OfText("Instructions", [["Required Action"], ["Submit the answers"]]),
            new SourceSheet("3 Techno Commercial Envelope",
            [
                Texts(AribaHeader),
                Texts("Help And Options. Click on the + sign"),
                Texts("3.3", "Attach the corresponding Technical Bid details", "RFQ 5000123456.pdf"),
                Texts("3.13.1", "Inco Term", "DDU"),
                Texts("3.13.2", "Inco Term Location", "Main Store"),
                Texts("3.13.3", "Mode of shipment"),
                Item("3.13.5", "VALVE,RELIEF,AIR,36", 1, "Pieces", new DateOnly(2027, 1, 15), "Basic Data Text: \nRELIEF VALVE AF36 \nTYPE: AIR \nFOR USE WITH MINI-X-PURGE \nClassification Text: \nClass :VALVE,RELIEF \nCharacteristics : \nBODY MATERIAL :STAINLESS STEEL \nBELLOW MATERIAL :--- \nSIZE :36 \nMPN Text: \nManufacturer Part Number :AF-36 \nManufacturer number :0020000001 -ACME FITTINGS LTD \nTag Number :TAG-77 \n"),
                Item("3.13.6", "GASKET,SPIRAL,4IN", 2, "Pieces", new DateOnly(2027, 1, 16), string.Empty),
                Row((0, new SourceCell("3.13.7")), (1, new SourceCell("A heading with no quantity"))),
            ]),
        ]);

    [Fact]
    public void The_bid_sheet_is_recognised_by_its_header_row_wherever_its_columns_are_and_whatever_the_customer_is()
    {
        var reader = new SapAribaBidSheetReader();

        reader.Recognizes(Sheet()).ShouldBeTrue();
        reader.Recognizes(SourceDocument.Workbook("other.xlsx", [SourceSheet.OfText("Prices", [["Item", "Qty", "Price"], ["Pump", "1", "10"]])])).ShouldBeFalse();
        reader.Recognizes(SourceDocument.PdfOfLines("form.pdf", ["Number Name Quantity"])).ShouldBeFalse();

        // The same columns in another order are found all the same.
        var shuffled = new SourceSheet("Items", [Texts("Quantity", "Unit of Measure", "Number", "Description", "Name"), Texts("3", "Pieces", "3.13.5", "Pump", "Pump")]);
        reader.Recognizes(SourceDocument.Workbook("shuffled.xlsx", [shuffled])).ShouldBeTrue();
        var line = reader.Read(SourceDocument.Workbook("shuffled.xlsx", [shuffled])).Lines.ShouldHaveSingleItem();
        (line.Description, line.Quantity, line.UnitText).ShouldBe(("Pump", 3m, "Pieces"));
    }

    [Fact]
    public void The_items_are_the_rows_that_have_a_quantity_and_the_delivery_terms_are_the_rows_above_them()
    {
        var reading = new SapAribaBidSheetReader().Read(Sheet());

        reading.Reader.ShouldBe("SAP Ariba bid sheet");
        reading.Lines.Select(line => (line.Description, line.Quantity, line.UnitText, line.RequiredDate)).ShouldBe(
        [
            ("VALVE,RELIEF,AIR,36", 1m, "Pieces", new DateOnly(2027, 1, 15)),
            ("GASKET,SPIRAL,4IN", 2m, "Pieces", new DateOnly(2027, 1, 16)),
        ]);
        reading.Header.Incoterm.ShouldBe("DDU");
        reading.Header.IncotermPlace.ShouldBe("Main Store");
        reading.Header.Currency.ShouldBe("USD");
        reading.Header.ShipTo.ShouldBe("MAIN SITE, Abu Dhabi, United Arab Emirates (AE)");
    }

    [Fact]
    public void The_notes_of_a_line_give_the_same_specification_manufacturer_and_part_number_as_the_form_does()
    {
        var line = new SapAribaBidSheetReader().Read(Sheet()).Lines[0];

        line.Specification.ShouldBe("RELIEF VALVE AF36\nTYPE: AIR\nFOR USE WITH MINI-X-PURGE\nClass: VALVE,RELIEF\nBODY MATERIAL: STAINLESS STEEL\nSIZE: 36");
        line.ManufacturerName.ShouldBe("ACME FITTINGS LTD");
        line.PartNumber.ShouldBe("AF-36");
        line.MaterialNumber.ShouldBeNull("the sheet does not give the customer's material numbers");
        line.Extras!.Select(extra => (extra.Label, extra.Value)).ShouldBe([("Ariba item", "3.13.5"), ("Manufacturer number", "0020000001 -ACME FITTINGS LTD"), ("Tag Number", "TAG-77")]);
    }

    [Fact]
    public void The_number_and_the_title_the_sheet_does_not_say_come_from_the_attachment_or_the_file_name_and_are_to_be_checked()
    {
        var reading = new SapAribaBidSheetReader().Read(Sheet());

        reading.Header.CustomerRfqNumber.ShouldBe("5000123456");
        reading.Header.Title.ShouldBe("VALVES");
        reading.Warnings.ShouldContain(warning => warning.Code == "rfq_read.number_from_name" && warning.Severity == ReadSeverity.Check);

        var unnamed = new SapAribaBidSheetReader().Read(Sheet("bids.xls"));
        unnamed.Header.CustomerRfqNumber.ShouldBe("5000123456", "the attachment the sheet names says it");
        new SapAribaBidSheetReader().Read(SourceDocument.Workbook("bids.xls", [new SourceSheet("Items", [Texts(AribaHeader), Item("3.13.5", "Pump", 1, "EA", new DateOnly(2027, 1, 1), string.Empty)])]))
            .Header.CustomerRfqNumber.ShouldBeNull();
    }

    [Theory]
    [InlineData("RFQ 6000158172", "6000158172", null)]
    [InlineData("RFQ 6000158172.pdf", "6000158172", null)]
    [InlineData("RFQ 6000158172-TRANSFORMERS - RFQ.xls", "6000158172", "TRANSFORMERS")]
    [InlineData("RFQ 6000158172-TRANSFORMERS.xls", "6000158172", "TRANSFORMERS")]
    [InlineData("rfq_5000123456_valves and pumps.xlsx", "5000123456", "valves and pumps")]
    [InlineData("prices.xls", null, null)]
    [InlineData("RFQ 12.xls", null, null)]
    public void A_file_name_says_the_number_and_what_it_is_about(string fileName, string? number, string? title) =>
        RfqFileNames.Parse(fileName).ShouldBe((number, title));

    // ---- the two files together ------------------------------------------------------------------------------------------------

    [Fact]
    public void The_form_and_the_sheet_are_one_RFQ_with_the_fields_of_both_and_no_warning_when_they_agree()
    {
        var merged = RfqReadingMerger.Merge(new SapRfqFormReader().Read(Form(total: "2", lines: 2)), new SapAribaBidSheetReader().Read(Sheet()));

        merged.Reader.ShouldBe("SAP RFQ form + SAP Ariba bid sheet");
        merged.Lines.Count.ShouldBe(2);

        // From the form: the number, the date, the buyer, the customer's numbers. From the sheet: the terms and the currency.
        merged.Header.CustomerRfqNumber.ShouldBe("5000123456");
        merged.Header.RfqDate.ShouldBe(new DateOnly(2027, 2, 3));
        merged.Header.BuyerName.ShouldBe("Jane Doe");
        merged.Header.Incoterm.ShouldBe("DDU");
        merged.Header.IncotermPlace.ShouldBe("Main Store");
        merged.Header.Currency.ShouldBe("USD");
        merged.Header.ShipTo.ShouldBe("MAIN SITE, Abu Dhabi, United Arab Emirates (AE)");
        merged.Header.Title.ShouldBe("VALVES");

        var first = merged.Lines[0];
        (first.LineReference, first.MaterialNumber, first.UnitText).ShouldBe(("00010", "500000000101", "EA"));
        first.Extras!.Select(extra => extra.Label).ShouldContain("Ariba item");
        first.Extras!.Select(extra => extra.Label).ShouldContain("Plant");

        // Nothing disagrees, and the number the sheet took from its name is no longer in doubt; only the title still is.
        merged.Warnings.Select(warning => warning.Code).ShouldBe(["rfq_read.title_from_name"]);
    }

    [Fact]
    public void Where_the_two_files_disagree_the_form_is_used_and_the_warning_says_what_the_sheet_said()
    {
        var sheet = SourceDocument.Workbook(
            "RFQ 5000123456.xls",
            [new SourceSheet("Items", [Texts(AribaHeader), Item("3.13.5", "VALVE,RELIEF,AIR,36", 3, "Pieces", new DateOnly(2027, 1, 20), string.Empty), Item("3.13.6", "GASKET,SPIRAL,4IN", 2, "Pieces", new DateOnly(2027, 1, 16), string.Empty)])]);

        var merged = RfqReadingMerger.Merge(new SapRfqFormReader().Read(Form(total: "2", lines: 2)), new SapAribaBidSheetReader().Read(sheet));

        merged.Lines[0].Quantity.ShouldBe(1m);
        merged.Lines[0].RequiredDate.ShouldBe(new DateOnly(2027, 1, 15));
        var messages = merged.Warnings.Where(warning => warning.Code == "rfq_read.disagree").Select(warning => warning.Message).ToList();
        messages.ShouldContain(message => message.Contains("Line 1: the quantity is 1 in the SAP RFQ form and 3 in the SAP Ariba bid sheet", StringComparison.Ordinal));
        messages.ShouldContain(message => message.Contains("delivery date is 15.01.2027", StringComparison.Ordinal) && message.Contains("20.01.2027", StringComparison.Ordinal));
        merged.Warnings.Where(warning => warning.Code == "rfq_read.disagree").ShouldAllBe(warning => warning.Line == 1);
    }

    [Fact]
    public void A_line_only_one_file_has_is_kept_and_said_and_a_specification_that_differs_only_in_its_signs_keeps_the_sheets_signs()
    {
        var withSign = new SourceSheet("Items", [Texts(AribaHeader), Item("3.13.5", "VALVE,RELIEF,AIR,36", 1, "Pieces", new DateOnly(2027, 1, 15), "Basic Data Text: \nRELIEF VALVE AF36+AF36-LC \n"), Item("3.13.9", "PUMP, DOSING", 1, "Pieces", new DateOnly(2027, 1, 15), string.Empty)]);
        var form = new SapRfqFormReader().Read(SourceDocument.PdfOfLines("f.pdf", [.. Head(), "Total number of line items : 1", .. Block(shortText: "VALVE,RELIEF,AIR,36")]));
        // The form lost the plus sign (as the text of a PDF can); the sheet kept it.
        form = form with { Lines = [form.Lines[0] with { Specification = "RELIEF VALVE AF36 AF36-LC" }] };

        var merged = RfqReadingMerger.Merge(form, new SapAribaBidSheetReader().Read(SourceDocument.Workbook("RFQ 5000123456.xls", [withSign])));

        merged.Lines.Count.ShouldBe(2);
        merged.Lines[0].Specification.ShouldBe("RELIEF VALVE AF36+AF36-LC");
        merged.Lines[1].Description.ShouldBe("PUMP, DOSING");
        var missing = merged.Warnings.Single(warning => warning.Code == "rfq_read.line_in_one_file");
        (missing.Line, missing.Message).ShouldBe((2, "Line 2 ('PUMP, DOSING') is in the SAP Ariba bid sheet and not in the SAP RFQ form."));
        merged.Warnings.ShouldNotContain(warning => warning.Code == "rfq_read.disagree", "the same words in other signs are not a disagreement");
    }

    [Fact]
    public void A_part_number_the_form_wrote_without_a_sign_the_sheet_kept_is_the_sheets_and_is_not_a_disagreement()
    {
        var form = new SapRfqFormReader().Read(SourceDocument.PdfOfLines("f.pdf", [.. Head(), .. Block(part: "MINI-X-PURGE 2XLC/SS/ET/PA RLV36-LC")]));
        var sheet = SourceDocument.Workbook(
            "RFQ 5000123456.xls",
            [new SourceSheet("Items", [Texts(AribaHeader), Item("3.13.5", "VALVE,RELIEF,AIR,36", 1, "Pieces", new DateOnly(2027, 1, 15), "MPN Text: \nManufacturer Part Number :MINI-X-PURGE 2XLC/SS/ET/PA+RLV36-LC \n")])]);

        var merged = RfqReadingMerger.Merge(form, new SapAribaBidSheetReader().Read(sheet));

        merged.Lines.ShouldHaveSingleItem().PartNumber.ShouldBe("MINI-X-PURGE 2XLC/SS/ET/PA+RLV36-LC");
        merged.Warnings.ShouldNotContain(warning => warning.Code == "rfq_read.disagree");
    }

    [Fact]
    public void A_line_the_two_files_word_differently_is_paired_by_its_place_and_quantity_and_the_difference_is_said()
    {
        var form = SourceDocument.PdfOfLines("f.pdf", [.. Head(), .. Block(shortText: "VALVE, PRESSURE RELIEF", quantity: "4")]);
        var sheet = SourceDocument.Workbook("RFQ 5000123456.xls", [new SourceSheet("Items", [Texts(AribaHeader), Item("3.13.5", "RELIEF VALVE", 4, "Pieces", new DateOnly(2027, 1, 15), string.Empty)])]);

        var merged = RfqReadingMerger.Merge(new SapRfqFormReader().Read(form), new SapAribaBidSheetReader().Read(sheet));

        merged.Lines.ShouldHaveSingleItem().Description.ShouldBe("VALVE, PRESSURE RELIEF");
        merged.Warnings.ShouldContain(warning => warning.Code == "rfq_read.disagree" && warning.Message.Contains("description", StringComparison.Ordinal));
    }
}
