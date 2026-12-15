using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Procurement.Reading;

namespace CompanyERP.Administration.Tests.Procurement;

/// <summary>
/// Reading a customer's approved vendor list from a sheet: the layout is known by its header row whatever the order and the spelling of the columns; each row says that a vendor is approved for
/// an item, and for which manufacturer (one it names, or local manufacture); a row that cannot be used is left out with a remark while the rest are read. The sheets are built here, with
/// made-up vendors and manufacturers.
/// </summary>
public sealed class ApprovedVendorListReaderTests
{
    private static readonly string[] Header =
        ["Product Group Number", "Product Group Description", "Vendor Number", "Vendor Name", "Manufacture Number", "Manufacture name", "Manufacture Country", "Remarks"];

    private static SourceDocument Sheet(params string[][] rows) => SourceDocument.Workbook("list.xlsx", [SourceSheet.OfText("Sheet1", rows)]);

    private static string[] Line(
        string item = "160508",
        string description = "PIPES - CS",
        string vendor = "91000020",
        string vendorName = "ACME VALVES LLC",
        string manufacturer = "29010420",
        string manufacturerName = "NORTHWIND FLOW",
        string country = "Germany",
        string remarks = "") => [item, description, vendor, vendorName, manufacturer, manufacturerName, country, remarks];

    private static VendorListReading Read(params string[][] rows) => ApprovedVendorListReader.Read(Sheet([Header, .. rows]))!;

    public static TheoryData<string[]> HeaderSpellings => new()
    {
        { ["PRODUCT GROUP NO.", "Product Group Description", "Vendor No.", "Vendor Name", "Manufacturer No.", "Manufacturer Name", "Manufacturer Country", "Remark"] },
        { ["product group number", "product group description", "vendor #", "vendor name", "manufacture(r) number", "manufacture(r) name", "manufacture(r) country", "remarks"] },
        { ["Product_Group_Number", "Product-Group-Description", "VendorNum", "VENDOR  NAME", "Manufacturer Num", "Manufacture Name", "Manufacture Country", "REMARKS:"] },
        { ["  Product Group Number  ", "Product Group Description", "Vendor Number ", " Vendor Name", "Manufacture Number", "Manufacture name", "Manufacture Country", "Remarks"] },
        { ["Product Group No", "Product Group Description", "Vendor No", "Vendor Name", "Manufacture No", "Manufacture name", "Manufacture Country", "Remarks"] },
    };

    [Fact]
    public void A_row_is_read_with_its_numbers_names_country_and_remark()
    {
        var reading = Read(Line(remarks: "Migrated"));

        reading.RowsRead.ShouldBe(1);
        reading.Refused.ShouldBe(0);
        reading.Remarks.ShouldBeEmpty();
        reading.Rows.ShouldHaveSingleItem().ShouldBe(new VendorListRow(2, "160508", "PIPES - CS", "91000020", "ACME VALVES LLC", "29010420", "NORTHWIND FLOW", "Germany", false, "Migrated"));
    }

    [Fact]
    public void The_rows_are_numbered_as_the_sheet_shows_them_with_the_header_as_row_one()
    {
        var reading = Read(Line(vendor: "91000020"), Line(vendor: "91000021"), Line(vendor: "91000022"));

        reading.Rows.Select(row => (row.Row, row.VendorNumber)).ShouldBe([(2, "91000020"), (3, "91000021"), (4, "91000022")]);
    }

    [Fact]
    public void The_columns_are_found_by_their_header_text_in_any_order()
    {
        var reading = ApprovedVendorListReader.Read(Sheet(
            ["Remarks", "Manufacture Country", "Vendor Name", "Manufacture name", "Product Group Number", "Vendor Number", "Manufacture Number", "Product Group Description"],
            ["Approved", "Italy", "ACME VALVES LLC", "NORTHWIND FLOW", "160508", "91000020", "29010420", "PIPES - CS"]))!;

        reading.Rows.ShouldHaveSingleItem().ShouldBe(new VendorListRow(2, "160508", "PIPES - CS", "91000020", "ACME VALVES LLC", "29010420", "NORTHWIND FLOW", "Italy", false, "Approved"));
    }

    [Theory]
    [MemberData(nameof(HeaderSpellings))]
    public void The_header_is_known_whatever_its_case_spacing_and_punctuation_and_the_plain_variants_of_its_words(string[] header)
    {
        var reading = ApprovedVendorListReader.Read(Sheet(header, Line(remarks: "Migrated")))!;

        reading.Rows.ShouldHaveSingleItem().ShouldBe(new VendorListRow(2, "160508", "PIPES - CS", "91000020", "ACME VALVES LLC", "29010420", "NORTHWIND FLOW", "Germany", false, "Migrated"));
    }

    [Fact]
    public void Only_the_item_vendor_number_and_vendor_name_columns_are_needed()
    {
        var reading = ApprovedVendorListReader.Read(Sheet(["Vendor Name", "Vendor Number", "Product Group Number"], ["ACME VALVES LLC", "91000020", "160508"]))!;

        var row = reading.Rows.ShouldHaveSingleItem();
        (row.ItemNumber, row.VendorNumber, row.VendorName).ShouldBe(("160508", "91000020", "ACME VALVES LLC"));
        (row.ItemDescription, row.ManufacturerNumber, row.ManufacturerName, row.CountryText, row.Remarks).ShouldBe((null, null, null, null, null));
        row.IsLocal.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Product Group Number")]
    [InlineData("Vendor Number")]
    [InlineData("Vendor Name")]
    public void A_sheet_without_one_of_the_three_needed_columns_is_not_an_approved_vendor_list(string missing)
    {
        var header = Header.Where(title => title != missing).ToArray();

        ApprovedVendorListReader.Read(Sheet(header, header.Select(_ => "x").ToArray())).ShouldBeNull();
    }

    [Fact]
    public void A_sheet_of_another_layout_is_not_an_approved_vendor_list()
    {
        ApprovedVendorListReader.Read(Sheet(["Item", "Quantity", "Unit"], ["Valve", "1", "EA"])).ShouldBeNull();
        ApprovedVendorListReader.Read(Sheet(["MG", "SG", "PG No.", "PG DESCRIPTION", "PG"], ["10", "", "10", "Hand tools", "MG"])).ShouldBeNull();
        ApprovedVendorListReader.Read(Sheet(["Vendor Number", "Vendor Name", "Manufacture Number"], ["1", "A", "2"])).ShouldBeNull();
    }

    [Fact]
    public void A_pdf_or_a_workbook_without_sheets_is_not_an_approved_vendor_list()
    {
        ApprovedVendorListReader.Read(SourceDocument.PdfOfLines("list.pdf", ["Product Group Number Vendor Number Vendor Name"])).ShouldBeNull();
        ApprovedVendorListReader.Read(SourceDocument.Workbook("list.xlsx", [])).ShouldBeNull();
        ApprovedVendorListReader.Read(SourceDocument.Workbook("list.xlsx", [SourceSheet.OfText("Empty", [])])).ShouldBeNull();
    }

    [Fact]
    public void A_missing_document_is_refused_loudly()
    {
        Should.Throw<ArgumentNullException>(() => ApprovedVendorListReader.Read(null!));
    }

    [Fact]
    public void A_sheet_with_a_header_and_no_rows_is_a_list_without_rows()
    {
        var reading = ApprovedVendorListReader.Read(Sheet(Header))!;

        (reading.Rows.Count, reading.Remarks.Count, reading.RowsRead, reading.Refused).ShouldBe((0, 0, 0, 0));
    }

    [Fact]
    public void The_header_may_have_other_rows_above_it_and_the_rows_are_numbered_from_the_top_of_the_sheet()
    {
        var reading = ApprovedVendorListReader.Read(Sheet(
            ["Approved vendor list of a customer", "", "", "", "", "", "", ""],
            ["", "", "", "", "", "", "", ""],
            Header,
            Line(vendor: "91000020"),
            Line(vendor: "91000021")))!;

        reading.Rows.Select(row => (row.Row, row.VendorNumber)).ShouldBe([(4, "91000020"), (5, "91000021")]);
    }

    [Fact]
    public void The_header_is_looked_for_in_the_first_twenty_five_rows_only()
    {
        var filler = Enumerable.Range(0, 24).Select(_ => new[] { "note" }).ToArray();

        ApprovedVendorListReader.Read(Sheet([.. filler, Header, Line()]))!.Rows.ShouldHaveSingleItem().Row.ShouldBe(26);
        ApprovedVendorListReader.Read(Sheet([.. filler, ["one more note"], Header, Line()])).ShouldBeNull();
    }

    [Fact]
    public void The_first_sheet_that_has_the_columns_is_the_one_that_is_read()
    {
        var document = SourceDocument.Workbook(
            "list.xlsx",
            [
                SourceSheet.OfText("Notes", [["Prepared for a customer"]]),
                SourceSheet.OfText("Vendors", [Header, Line(vendor: "91000020")]),
                SourceSheet.OfText("Old", [Header, Line(vendor: "91000099")]),
            ]);

        ApprovedVendorListReader.Read(document)!.Rows.ShouldHaveSingleItem().VendorNumber.ShouldBe("91000020");
    }

    [Fact]
    public void Wholly_blank_rows_are_skipped_without_a_word_and_do_not_count()
    {
        var reading = Read(
            Line(vendor: "91000020"),
            ["", "", "", "", "", "", "", ""],
            ["   ", " ", "", "", "", "", "", ""],
            [],
            ["only", "one", "cell", "", "", "", "", ""],
            Line(vendor: "91000021"));

        reading.RowsRead.ShouldBe(3, "the row that has only some cells is not blank, and is refused");
        reading.Rows.Select(row => row.Row).ShouldBe([2, 7]);
        reading.Refused.ShouldBe(1);
    }

    [Fact]
    public void A_row_that_is_short_is_read_with_the_cells_it_has()
    {
        var reading = Read(["160508", "PIPES - CS", "91000020", "ACME VALVES LLC"]);

        var row = reading.Rows.ShouldHaveSingleItem();
        (row.ItemNumber, row.VendorName, row.ManufacturerNumber, row.ManufacturerName, row.CountryText, row.Remarks).ShouldBe(("160508", "ACME VALVES LLC", null, null, null, null));
    }

    [Fact]
    public void Numbers_are_written_one_way_without_the_zeros_in_front_and_in_capitals()
    {
        var reading = Read(
            Line(item: "0160508", vendor: "0091000020", manufacturer: "0029010420"),
            Line(item: " sed-i-1 ", vendor: "sed-v001", manufacturer: "mk_7"),
            Line(item: "A0160508", vendor: "V 0010", manufacturer: "00X"));

        // "V 0010" has a space inside, so it is not an ID: that row is refused, the other two are read.
        reading.Rows.Select(row => (row.ItemNumber, row.VendorNumber, row.ManufacturerNumber)).ShouldBe(
        [
            ("160508", "91000020", "29010420"),
            ("SED-I-1", "SED-V001", "MK_7"),
        ]);
        reading.Remarks.Single().Code.ShouldBe("row_vendor_number_invalid");
    }

    [Fact]
    public void A_number_that_is_a_number_cell_is_read_as_the_digits_it_shows()
    {
        var sheet = new SourceSheet(
            "Sheet1",
            [
                Header.Select(title => new SourceCell(title)).ToArray(),
                [
                    new SourceCell("160508", 160508m),
                    new SourceCell("PIPES - CS"),
                    new SourceCell("91000020", 91000020m),
                    new SourceCell("ACME VALVES LLC"),
                    new SourceCell("29019327", 29019327m),
                    new SourceCell("NORTHWIND FLOW"),
                    SourceCell.Empty,
                    SourceCell.Empty,
                ],
            ]);

        var reading = ApprovedVendorListReader.Read(SourceDocument.Workbook("list.xlsx", [sheet]))!;

        reading.Rows.ShouldHaveSingleItem().ShouldBe(new VendorListRow(2, "160508", "PIPES - CS", "91000020", "ACME VALVES LLC", "29019327", "NORTHWIND FLOW", null, false, null));
    }

    [Fact]
    public void A_number_that_is_text_with_zeros_in_front_and_the_same_number_as_a_number_cell_are_one_vendor()
    {
        var textual = Read(Line(vendor: "0091000020")).Rows.Single().VendorNumber;
        var numeric = VendorListNumbers.Key("91000020");

        textual.ShouldBe(numeric);
    }

    [Fact]
    public void A_name_is_tidied_to_one_space_between_words_whatever_kind_of_space_the_file_used()
    {
        var reading = Read(Line(vendorName: "  FLOW  LINE CONTROLS\tOIL   FIELD ", manufacturerName: "NORTH   WIND  FLOW", description: "PIPES  -  CS ", remarks: "  Approved   as validation "));

        var row = reading.Rows.ShouldHaveSingleItem();
        (row.VendorName, row.ManufacturerName, row.ItemDescription, row.Remarks).ShouldBe(("FLOW LINE CONTROLS OIL FIELD", "NORTH WIND FLOW", "PIPES - CS", "Approved as validation"));
    }

    [Fact]
    public void Text_that_was_damaged_in_the_file_is_mended_in_every_column_that_holds_text()
    {
        var reading = Read(Line(description: "COMPRESSORS â€“ OTHER", vendorName: "SÃ©curitÃ© ACME", manufacturerName: "OVA Â® CHEM", country: "C\u00C3\u00B4te d'Ivoire", remarks: "Approved â€“ migrated"));

        var row = reading.Rows.ShouldHaveSingleItem();
        (row.ItemDescription, row.VendorName, row.ManufacturerName, row.CountryText, row.Remarks).ShouldBe(("COMPRESSORS – OTHER", "Sécurité ACME", "OVA ® CHEM", "Côte d'Ivoire", "Approved – migrated"));
        reading.Remarks.ShouldBeEmpty("nothing is lost when the character is still in the file");
    }

    [Fact]
    public void A_character_the_file_has_lost_is_a_question_mark_and_one_remark_for_each_text_however_many_rows_repeat_it()
    {
        var reading = Read(
            Line(item: "160508", vendor: "91000020", manufacturerName: "ï¿½ï¿½ï¿½LFLEX CABLES", manufacturer: "29010420"),
            Line(item: "160509", vendor: "91000020", manufacturerName: "ï¿½ï¿½ï¿½LFLEX CABLES", manufacturer: "29010420"),
            Line(item: "160510", vendor: "91000021", manufacturerName: "ï¿½ï¿½ï¿½LFLEX CABLES", manufacturer: "29010421"),
            Line(item: "160511", vendor: "91000022", vendorName: "NOï¿½L TRADERS", description: "RED ï¿½ BLUE", remarks: "from ï¿½"));

        reading.Rows.Select(row => row.ManufacturerName).Take(3).ShouldAllBe(name => name == "?LFLEX CABLES");
        reading.Rows[3].VendorName.ShouldBe("NO?L TRADERS");

        var lost = reading.Remarks.Where(remark => remark.Code == "text_lost").ToList();
        lost.Select(remark => (remark.Row, remark.Number, remark.Severity)).ShouldBe(
        [
            (2, "29010420", ReadSeverity.Check),
            (4, "29010421", ReadSeverity.Check),
            (5, "160511", ReadSeverity.Check),
            (5, "91000022", ReadSeverity.Check),
            (5, "91000022", ReadSeverity.Check),
        ]);
        lost[0].Message.ShouldContain("manufacturer name");
        lost[0].Message.ShouldContain("?LFLEX CABLES");
        lost.Skip(2).Select(remark => remark.Message).ShouldContain(message => message.Contains("item description"));
        lost.Skip(2).Select(remark => remark.Message).ShouldContain(message => message.Contains("vendor name"));
        lost.Skip(2).Select(remark => remark.Message).ShouldContain(message => message.Contains("remark"));
    }

    [Fact]
    public void A_lost_character_in_a_row_that_is_left_out_is_not_remarked_on_twice()
    {
        var reading = Read(Line(vendorName: "", manufacturerName: "ï¿½X"));

        reading.Remarks.ShouldHaveSingleItem().Code.ShouldBe("row_no_vendor_name");
    }

    [Fact]
    public void A_country_is_kept_as_the_file_says_it_tidied_and_is_nothing_when_blank()
    {
        var reading = Read(Line(country: "  Republic  of Turkiye "), Line(item: "160509", country: ""), Line(item: "160510", country: "   "));

        reading.Rows.Select(row => row.CountryText).ShouldBe(["Republic of Turkiye", null, null]);
    }

    [Theory]
    [InlineData("( LOCAL MANUFACTURE )")]
    [InlineData("(LOCAL MANUFACTURE)")]
    [InlineData("( local manufacture )")]
    [InlineData("( Local Manufacture )")]
    [InlineData("( LOCAL   MANUFACTURE )")]
    [InlineData("( LOCAL MANUFACTURE )")]
    [InlineData("  ( LOCAL MANUFACTURE )  ")]
    [InlineData("(LOCALMANUFACTURE)")]
    [InlineData("LOCAL MANUFACTURE")]
    public void Local_manufacture_is_known_by_the_manufacturer_cell_in_any_case_and_spacing(string cell)
    {
        var reading = Read(Line(manufacturer: "", manufacturerName: cell, country: "", remarks: "Approved"));

        var row = reading.Rows.ShouldHaveSingleItem();
        (row.IsLocal, row.ManufacturerNumber, row.ManufacturerName, row.CountryText, row.Remarks).ShouldBe((true, null, null, null, "Approved"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("00000000")]
    [InlineData("29099999")]
    [InlineData("!!")]
    public void Local_manufacture_has_no_manufacturer_whatever_number_stands_next_to_it(string number)
    {
        var reading = Read(Line(manufacturer: number, manufacturerName: "( LOCAL MANUFACTURE )"));

        reading.Refused.ShouldBe(0);
        var row = reading.Rows.ShouldHaveSingleItem();
        (row.IsLocal, row.ManufacturerNumber, row.ManufacturerName).ShouldBe((true, null, null));
    }

    [Theory]
    [InlineData("LOCAL MANUFACTURE LLC")]
    [InlineData("LOCAL MANUFACTURER")]
    [InlineData("( LOCAL )")]
    [InlineData("MANUFACTURE")]
    [InlineData("LOCAL")]
    [InlineData("NOT A LOCAL MANUFACTURE")]
    public void A_manufacturer_that_only_has_the_words_in_its_name_is_not_local_manufacture(string name)
    {
        var row = Read(Line(manufacturerName: name)).Rows.ShouldHaveSingleItem();

        row.IsLocal.ShouldBeFalse();
        row.ManufacturerName.ShouldBe(name);
        row.ManufacturerNumber.ShouldBe("29010420");
    }

    [Fact]
    public void A_manufacturer_number_of_nothing_but_zeros_names_nobody_and_the_name_is_read_without_a_number()
    {
        var reading = Read(Line(manufacturer: "0", manufacturerName: "NORTHWIND FLOW"), Line(item: "160509", manufacturer: "000", manufacturerName: ""));

        reading.Refused.ShouldBe(0);
        reading.Rows.Select(row => (row.ManufacturerNumber, row.ManufacturerName, row.IsLocal)).ShouldBe([(null, "NORTHWIND FLOW", false), (null, null, false)]);
    }

    [Fact]
    public void A_manufacturer_named_without_a_number_is_read_and_left_to_the_importer()
    {
        var reading = Read(Line(manufacturer: "", manufacturerName: "NORTHWIND FLOW"));

        reading.Refused.ShouldBe(0);
        reading.Remarks.ShouldBeEmpty();
        var row = reading.Rows.ShouldHaveSingleItem();
        (row.ManufacturerNumber, row.ManufacturerName, row.IsLocal).ShouldBe((null, "NORTHWIND FLOW", false));
    }

    [Fact]
    public void A_row_that_names_no_manufacturer_at_all_is_read()
    {
        var reading = Read(Line(manufacturer: "", manufacturerName: "", country: ""));

        var row = reading.Rows.ShouldHaveSingleItem();
        (row.ManufacturerNumber, row.ManufacturerName, row.CountryText, row.IsLocal).ShouldBe((null, null, null, false));
    }

    [Theory]
    [InlineData("", "PIPES", "91000020", "ACME", "29010420", "NORTHWIND", "row_no_item_number")]
    [InlineData("160508", "PIPES", "", "ACME", "29010420", "NORTHWIND", "row_no_vendor_number")]
    [InlineData("160508", "PIPES", "91000020", "", "29010420", "NORTHWIND", "row_no_vendor_name")]
    [InlineData("16 05", "PIPES", "91000020", "ACME", "29010420", "NORTHWIND", "row_item_number_invalid")]
    [InlineData("1605.8", "PIPES", "91000020", "ACME", "29010420", "NORTHWIND", "row_item_number_invalid")]
    [InlineData("999999999999999999999999999999X", "PIPES", "91000020", "ACME", "29010420", "NORTHWIND", "row_item_number_invalid")]
    [InlineData("160508", "PIPES", "10 000", "ACME", "29010420", "NORTHWIND", "row_vendor_number_invalid")]
    [InlineData("160508", "PIPES", "10/000", "ACME", "29010420", "NORTHWIND", "row_vendor_number_invalid")]
    [InlineData("160508", "PIPES", "91000020", "ACME", "2901/0420", "NORTHWIND", "row_manufacturer_number_invalid")]
    [InlineData("160508", "PIPES", "91000020", "ACME", "29010420", "", "row_manufacturer_no_name")]
    public void A_row_that_cannot_be_used_is_left_out_with_one_warning_and_the_others_are_read(
        string item,
        string description,
        string vendor,
        string vendorName,
        string manufacturer,
        string manufacturerName,
        string code)
    {
        var reading = Read(
            Line(item: item, description: description, vendor: vendor, vendorName: vendorName, manufacturer: manufacturer, manufacturerName: manufacturerName),
            Line(item: "160509"));

        reading.RowsRead.ShouldBe(2);
        reading.Refused.ShouldBe(1);
        reading.Rows.ShouldHaveSingleItem().ItemNumber.ShouldBe("160509");
        var remark = reading.Remarks.ShouldHaveSingleItem();
        (remark.Row, remark.Code, remark.Severity).ShouldBe((2, code, ReadSeverity.Warning));
        remark.Message.ShouldStartWith("Row 2 is left out");
    }

    [Theory]
    [InlineData("vendor name", 201, "row_vendor_name_too_long")]
    [InlineData("manufacturer name", 201, "row_manufacturer_name_too_long")]
    [InlineData("description", 201, "row_description_too_long")]
    [InlineData("remarks", 501, "row_remarks_too_long")]
    public void A_text_that_is_too_long_for_what_it_becomes_leaves_its_row_out(string which, int length, string code)
    {
        var text = new string('x', length);
        var line = which switch
        {
            "vendor name" => Line(vendorName: text),
            "manufacturer name" => Line(manufacturerName: text),
            "description" => Line(description: text),
            _ => Line(remarks: text),
        };

        var reading = Read(line);

        reading.Rows.ShouldBeEmpty();
        reading.Refused.ShouldBe(1);
        reading.Remarks.ShouldHaveSingleItem().Code.ShouldBe(code);
    }

    [Fact]
    public void A_text_that_is_just_as_long_as_it_may_be_is_read()
    {
        var reading = Read(Line(vendorName: new string('v', 200), manufacturerName: new string('m', 200), description: new string('d', 200), remarks: new string('r', 500), item: new string('1', 30), vendor: new string('V', 30), manufacturer: new string('M', 30)));

        reading.Refused.ShouldBe(0);
        var row = reading.Rows.ShouldHaveSingleItem();
        (row.VendorName.Length, row.ManufacturerName!.Length, row.ItemDescription!.Length, row.Remarks!.Length, row.ItemNumber.Length).ShouldBe((200, 200, 200, 500, 30));
    }

    [Fact]
    public void An_id_of_thirty_one_characters_cannot_be_one_but_a_number_with_zeros_in_front_that_is_shorter_without_them_can()
    {
        var reading = Read(
            Line(item: new string('9', 31)),
            Line(item: "0" + new string('9', 30)));

        reading.Rows.Select(row => row.ItemNumber.Length).ShouldBe([30]);
        reading.Remarks.Single().Code.ShouldBe("row_item_number_invalid");
    }

    [Fact]
    public void The_first_thing_wrong_with_a_row_is_the_one_that_is_said()
    {
        var reading = Read(Line(item: "", vendor: "", vendorName: ""), Line(vendor: "", vendorName: ""), Line(vendorName: "", item: "16 05"));

        reading.Remarks.Select(remark => remark.Code).ShouldBe(["row_no_item_number", "row_no_vendor_number", "row_no_vendor_name"]);
    }

    [Fact]
    public void The_rows_that_are_left_out_are_counted_with_the_rows_that_are_read()
    {
        var reading = Read(Line(), Line(item: ""), Line(item: "160509"), Line(vendor: ""), ["", "", "", "", "", "", "", ""], Line(item: "160510"));

        reading.RowsRead.ShouldBe(5);
        reading.Refused.ShouldBe(2);
        (reading.Rows.Count + reading.Refused).ShouldBe(reading.RowsRead);
        reading.Remarks.Select(remark => remark.Row).ShouldBe([3, 5]);
    }

    [Fact]
    public void A_remark_about_a_row_names_the_number_it_is_about()
    {
        var reading = Read(
            Line(item: "16 05"),
            Line(vendor: "10 000"),
            Line(manufacturer: "20/10"),
            Line(vendorName: ""),
            Line(manufacturer: "29010420", manufacturerName: ""),
            Line(item: ""));

        reading.Remarks.Select(remark => (remark.Code, remark.Number)).ShouldBe(
        [
            ("row_item_number_invalid", "16 05"),
            ("row_vendor_number_invalid", "10 000"),
            ("row_manufacturer_number_invalid", "20/10"),
            ("row_no_vendor_name", "91000020"),
            ("row_manufacturer_no_name", "29010420"),
            ("row_no_item_number", "91000020"),
        ]);
    }

    [Fact]
    public void The_help_for_a_file_of_another_layout_names_the_columns_it_needs()
    {
        ApprovedVendorListReader.HeaderHelp.ShouldContain("Product Group Number");
        ApprovedVendorListReader.HeaderHelp.ShouldContain("Vendor Number");
        ApprovedVendorListReader.HeaderHelp.ShouldContain("Vendor Name");
    }

    [Fact]
    public void The_whole_of_a_big_list_is_read_in_a_blink()
    {
        var rows = Enumerable.Range(0, 25_000)
            .Select(number => Line(item: (100000 + (number % 1200)).ToString(System.Globalization.CultureInfo.InvariantCulture), vendor: (91000000 + (number % 1500)).ToString(System.Globalization.CultureInfo.InvariantCulture), manufacturer: (29000000 + number).ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .ToArray();
        var document = Sheet([Header, .. rows]);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var reading = ApprovedVendorListReader.Read(document)!;

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
        (reading.RowsRead, reading.Rows.Count, reading.Refused).ShouldBe((25_000, 25_000, 0));
    }

    [Theory]
    [InlineData("0029019327", "29019327")]
    [InlineData("29019327", "29019327")]
    [InlineData("000", "0")]
    [InlineData("0", "0")]
    [InlineData("007", "7")]
    [InlineData(" 0010 ", "10")]
    [InlineData("sed-v001", "SED-V001")]
    [InlineData(" ab-12 ", "AB-12")]
    [InlineData("0A1", "0A1")]
    [InlineData("00-1", "00-1")]
    [InlineData("1 0", "1 0")]
    [InlineData("1  0", "1 0")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void A_number_has_one_key_whatever_the_zeros_the_case_and_the_spaces(string number, string key)
    {
        VendorListNumbers.Key(number).ShouldBe(key);
    }

    [Fact]
    public void Nothing_has_the_empty_key()
    {
        VendorListNumbers.Key(null).ShouldBe(string.Empty);
    }

    [Fact]
    public void The_digits_of_other_scripts_are_not_digits_to_a_key()
    {
        // Arabic-Indic digits are digits to people, but not to an ID: the zeros in front of them are not dropped.
        VendorListNumbers.Key("٠١").ShouldBe("٠١");
    }
}
