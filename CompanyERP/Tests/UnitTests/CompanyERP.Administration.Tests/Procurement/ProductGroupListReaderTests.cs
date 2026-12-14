using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Administration.Domain.Procurement.Reading;

namespace CompanyERP.Administration.Tests.Procurement;

/// <summary>
/// Reading a customer's list of product groups from a sheet: the layout is known by its header row, whatever the order of the columns; each row is one entry, and one that cannot be used
/// is left out with a remark while the rest are read. The sheets are built here, with made-up groups.
/// </summary>
public sealed class ProductGroupListReaderTests
{
    private static readonly string[] Header = ["MG", "SG", "PG No.", "PG DESCRIPTION", "PG"];

    private static SourceDocument Sheet(params string[][] rows) => SourceDocument.Workbook("list.xlsx", [SourceSheet.OfText("Sheet1", rows)]);

    private static string[] Row(string mainGroup, string subGroup, string number, string description, string kind) => [mainGroup, subGroup, number, description, kind];

    [Fact]
    public void The_two_kinds_of_row_are_read_with_their_numbers_their_descriptions_and_where_they_say_they_sit()
    {
        var reading = ProductGroupListReader.Read(Sheet(
            Header,
            Row("10", "", "10", "Hand tools", "MG"),
            Row("10", "1010", "1010", "Wrenches", "SG"),
            Row("11", "", "11", "Power tools", "MG")))!;

        reading.RowsRead.ShouldBe(3);
        (reading.Main, reading.Sub, reading.Product, reading.Refused).ShouldBe((2, 1, 0, 0));
        reading.Remarks.ShouldBeEmpty();
        reading.Rows.Select(row => (row.Row, row.Level, row.Number, row.Description, row.MainGroupNumber, row.SubGroupNumber)).ShouldBe(
        [
            (2, ProductGroupLevel.Main, "10", "Hand tools", "10", null),
            (3, ProductGroupLevel.Sub, "1010", "Wrenches", "10", "1010"),
            (4, ProductGroupLevel.Main, "11", "Power tools", "11", null),
        ]);
        reading.Numbers.ShouldBe(["10", "1010", "11"], ignoreOrder: true);
    }

    [Fact]
    public void The_columns_are_found_by_their_header_text_in_any_order_and_under_other_titles_above_them()
    {
        var reading = ProductGroupListReader.Read(Sheet(
            ["Product groups of a customer", "", "", "", ""],
            ["", "", "", "", ""],
            ["Description", "Type", "Main group", "Number", "Sub group"],
            ["Wrenches", "sg", "10", "1010", ""],
            ["Power tools", "main", "11", "11", ""]))!;

        reading.Rows.Select(row => (row.Row, row.Level, row.Number, row.MainGroupNumber, row.SubGroupNumber)).ShouldBe(
        [
            (4, ProductGroupLevel.Sub, "1010", "10", null),
            (5, ProductGroupLevel.Main, "11", "11", null),
        ]);
    }

    [Fact]
    public void A_description_is_tidied_to_one_space_between_words_and_a_kind_with_a_stray_space_is_read()
    {
        var reading = ProductGroupListReader.Read(Sheet(
            Header,
            Row("10", "", "10", "  Hand  tools \t", "MG "),
            Row("10", "1010", "1010", "Wrenches", " sg")))!;

        reading.Rows.Select(row => row.Description).ShouldBe(["Hand tools", "Wrenches"]);
        reading.Rows.Select(row => row.Level).ShouldBe([ProductGroupLevel.Main, ProductGroupLevel.Sub]);
    }

    [Fact]
    public void A_number_that_is_a_number_cell_is_read_as_the_digits_it_shows()
    {
        var sheet = new SourceSheet(
            "Sheet1",
            [
                [new SourceCell("MG"), new SourceCell("SG"), new SourceCell("PG No."), new SourceCell("PG DESCRIPTION"), new SourceCell("PG")],
                [new SourceCell("10", 10m), SourceCell.Empty, new SourceCell("10"), new SourceCell("Hand tools"), new SourceCell("MG")],
                [new SourceCell("10", 10m), new SourceCell("1010", 1010m), new SourceCell("1010"), new SourceCell("Wrenches"), new SourceCell("SG")],
            ]);

        var reading = ProductGroupListReader.Read(SourceDocument.Workbook("list.xlsx", [sheet]))!;

        reading.Rows.Select(row => (row.Number, row.MainGroupNumber, row.SubGroupNumber)).ShouldBe([("10", "10", null), ("1010", "10", "1010")]);
    }

    [Fact]
    public void Blank_rows_are_skipped_and_do_not_count()
    {
        var reading = ProductGroupListReader.Read(Sheet(
            Header,
            Row("10", "", "10", "Hand tools", "MG"),
            ["", "", "", "", ""],
            ["  ", "", "", "", ""],
            Row("10", "1010", "1010", "Wrenches", "SG")))!;

        reading.RowsRead.ShouldBe(2);
        reading.Rows.Select(row => row.Row).ShouldBe([2, 5]);
    }

    [Fact]
    public void A_row_that_cannot_be_used_is_left_out_with_a_remark_and_the_others_are_read()
    {
        var reading = ProductGroupListReader.Read(Sheet(
            Header,
            Row("10", "", "10", "Hand tools", "MG"),
            Row("10", "", "11", "No kind", ""),
            Row("10", "", "12", "Another kind", "XX"),
            Row("10", "", "", "No number", "MG"),
            Row("10", "", new string('9', 21), "Number too long", "MG"),
            Row("10", "", "13", "", "MG"),
            Row("10", "", "14", new string('x', 501), "MG"),
            Row("10", "", "15", "Fine", "MG")))!;

        reading.RowsRead.ShouldBe(8);
        reading.Refused.ShouldBe(6);
        reading.Rows.Select(row => row.Number).ShouldBe(["10", "15"]);
        reading.Remarks.Select(remark => (remark.Row, remark.Code, remark.Severity)).ShouldBe(
        [
            (3, "row_unknown_kind", ReadSeverity.Warning),
            (4, "row_unknown_kind", ReadSeverity.Warning),
            (5, "row_no_number", ReadSeverity.Warning),
            (6, "row_number_too_long", ReadSeverity.Warning),
            (7, "row_no_description", ReadSeverity.Warning),
            (8, "row_description_too_long", ReadSeverity.Warning),
        ]);
        reading.Remarks[1].Message.ShouldContain("'XX'");
        reading.Numbers.ShouldContain("11", "a row that is left out still names its number: the group is not 'missing from the list'");
    }

    [Theory]
    [InlineData("PG")]
    [InlineData("PRODUCT")]
    [InlineData("Product group")]
    public void A_row_of_the_old_third_level_is_left_out_with_a_remark_and_the_others_are_read(string kind)
    {
        var reading = ProductGroupListReader.Read(Sheet(
            Header,
            Row("10", "", "10", "Hand tools", "MG"),
            Row("10", "1010", "101010", "Spanners", kind),
            Row("10", "1010", "1010", "Wrenches", "SG")))!;

        reading.RowsRead.ShouldBe(3);
        (reading.Main, reading.Sub, reading.Product, reading.Refused).ShouldBe((1, 1, 0, 1));
        reading.Rows.Select(row => row.Number).ShouldBe(["10", "1010"]);
        var remark = reading.Remarks.ShouldHaveSingleItem();
        (remark.Row, remark.Code, remark.Severity).ShouldBe((3, "row_unknown_kind", ReadSeverity.Warning));
        remark.Message.ShouldContain("is not MG or SG");
        reading.Numbers.ShouldContain("101010");
    }

    [Fact]
    public void Rows_are_counted_by_kind_whatever_else_is_wrong_with_them()
    {
        var reading = ProductGroupListReader.Read(Sheet(Header, Row("10", "", "10", "", "MG"), Row("10", "1010", "1010", "Wrenches", "SG")))!;

        (reading.Main, reading.Sub, reading.Product).ShouldBe((1, 1, 0));
        reading.Refused.ShouldBe(1);
    }

    [Fact]
    public void A_sheet_without_all_five_columns_is_not_a_list_of_product_groups()
    {
        ProductGroupListReader.Read(Sheet(["MG", "SG", "PG No.", "PG DESCRIPTION"], Row("10", "", "10", "Hand tools", "MG"))).ShouldBeNull();
        ProductGroupListReader.Read(Sheet(["Item", "Quantity", "Unit"], ["Valve", "1", "EA"])).ShouldBeNull();
        ProductGroupListReader.Read(SourceDocument.Workbook("list.xlsx", [])).ShouldBeNull();
    }

    [Fact]
    public void A_pdf_is_not_a_list_of_product_groups()
    {
        ProductGroupListReader.Read(SourceDocument.PdfOfLines("list.pdf", ["MG SG PG No. PG DESCRIPTION PG"])).ShouldBeNull();
    }

    [Fact]
    public void The_first_sheet_that_has_the_columns_is_the_one_that_is_read()
    {
        var document = SourceDocument.Workbook(
            "list.xlsx",
            [
                SourceSheet.OfText("Notes", [["Prepared for a customer"]]),
                SourceSheet.OfText("Groups", [Header, Row("10", "", "10", "Hand tools", "MG")]),
            ]);

        ProductGroupListReader.Read(document)!.Rows.ShouldHaveSingleItem().Number.ShouldBe("10");
    }
}
