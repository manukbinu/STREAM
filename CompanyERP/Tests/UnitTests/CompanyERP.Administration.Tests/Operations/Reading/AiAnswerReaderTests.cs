using System.Text.Json;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;

namespace CompanyERP.Administration.Tests.Operations.Reading;

/// <summary>What the AI reader answered is data to be judged, not believed (docs/adr/0051): every identifier is looked for in the text of the file, and what is not there is left out and said.</summary>
public sealed class AiAnswerReaderTests
{
    private static SourceDocument Sheet() => SourceDocument.Workbook("customer.xlsx",
    [
        SourceSheet.OfText("Enquiry", [["Enquiry no", "ENQ-778"], ["Contact", "buyer@customer.example"], ["S/N", "Particulars", "Qty", "UOM", "Item code"], ["1", "Gate valve 2 inch", "4", "Nos", "GV-200"], ["2", "Pressure gauge 0-10 bar", "2", "Nos", "PG 10"]]),
    ]);

    private static object Line(string material = "GV-200", string description = "Gate valve 2 inch", object? quantity = null, string part = "", string date = "", object[]? details = null) => new
    {
        lineReference = "1",
        materialNumber = material,
        description,
        quantity = quantity ?? 4,
        unit = "Nos",
        requiredDate = date,
        specification = string.Empty,
        manufacturer = string.Empty,
        partNumber = part,
        details = details ?? [],
    };

    private static string Answer(object[]? lines = null, string number = "ENQ-778", string email = "buyer@customer.example", string[]? notes = null) => JsonSerializer.Serialize(new
    {
        customerRfqNumber = number,
        rfqDate = "2027-02-03",
        title = "Valves",
        buyerName = "A Buyer",
        buyerEmail = email,
        currency = "usd",
        incoterm = "DDU",
        incotermPlace = string.Empty,
        shipTo = string.Empty,
        lines = lines ?? [Line()],
        notes = notes ?? [],
    });

    [Fact]
    public void A_good_answer_becomes_a_reading_that_always_asks_to_be_checked()
    {
        var result = AiAnswerReader.Read(Answer(), [Sheet()]);
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        var reading = result.Value;

        reading.Reader.ShouldBe(AiAnswerReader.ReaderName);
        reading.Header.CustomerRfqNumber.ShouldBe("ENQ-778");
        reading.Header.RfqDate.ShouldBe(new DateOnly(2027, 2, 3));
        reading.Header.Currency.ShouldBe("USD");
        reading.Header.BuyerEmail.ShouldBe("buyer@customer.example");
        var line = reading.Lines.ShouldHaveSingleItem();
        (line.Description, line.Quantity, line.MaterialNumber, line.UnitText).ShouldBe(("Gate valve 2 inch", 4m, "GV-200", "Nos"));
        reading.Warnings.ShouldContain(warning => warning.Code == AiAnswerReader.Codes.Reader && warning.Severity == ReadSeverity.Check, "an AI reading is never relied on until a person has looked at it");
        reading.Warnings.Count.ShouldBe(1, "nothing else is wrong with it");
    }

    [Fact]
    public void An_identifier_that_is_not_in_the_file_is_left_out_and_said_and_one_that_is_there_with_other_spacing_is_kept()
    {
        var answer = Answer([Line(material: "ZZ-999", part: "ZZ-1"), Line(material: "PG10", description: "Pressure gauge 0-10 bar", quantity: 2)], number: "ENQ-999", email: "someone@else.example");

        var reading = AiAnswerReader.Read(answer, [Sheet()]).Value;

        reading.Header.CustomerRfqNumber.ShouldBeNull("an RFQ number the file does not hold is not made up");
        reading.Header.BuyerEmail.ShouldBeNull();
        reading.Lines[0].MaterialNumber.ShouldBeNull();
        reading.Lines[0].PartNumber.ShouldBeNull();
        reading.Lines[1].MaterialNumber.ShouldBe("PG10", "the file says 'PG 10': the same identifier with a space in it is found");
        reading.Warnings.Where(warning => warning.Code == AiAnswerReader.Codes.NotInFile).Select(warning => warning.Line).ShouldBe([null, null, 1, 1]);
        reading.Warnings.Where(warning => warning.Code == AiAnswerReader.Codes.NotInFile).ShouldAllBe(warning => warning.Severity == ReadSeverity.Check);
    }

    [Fact]
    public void A_quantity_the_file_does_not_hold_and_a_description_in_other_words_are_marked_for_checking()
    {
        var answer = Answer([Line(material: string.Empty, description: "A completely different thing nobody wrote anywhere", quantity: 17)]);

        var reading = AiAnswerReader.Read(answer, [Sheet()]).Value;

        reading.Warnings.ShouldContain(warning => warning.Code == AiAnswerReader.Codes.NotInFile && warning.Line == 1 && warning.Message.Contains("quantity 17", StringComparison.Ordinal));
        reading.Warnings.ShouldContain(warning => warning.Code == AiAnswerReader.Codes.Wording && warning.Line == 1);
        reading.Lines.Single().Quantity.ShouldBe(17m, "the line is kept, for the person to put right");
    }

    [Fact]
    public void A_number_is_found_as_a_number_and_not_as_a_part_of_a_longer_one()
    {
        var document = SourceDocument.PdfOfLines("x.pdf", ["Item 1 qty 12 EA", "Reference 2145"]);

        var reading = AiAnswerReader.Read(Answer([Line(material: string.Empty, description: "Item", quantity: 2)], number: "2145", email: string.Empty), [document]).Value;

        reading.Warnings.ShouldContain(warning => warning.Code == AiAnswerReader.Codes.NotInFile && warning.Line == 1, "2 is in '2145' and in '12', but not as a number of its own");
    }

    [Fact]
    public void An_answer_that_is_not_the_expected_shape_or_holds_no_line_is_refused_in_words()
    {
        foreach (var bad in new[] { "not json", "[]", """{"lines": "none"}""", """{"lines": []}""", """{"lines": [{"description": "", "quantity": 1}]}""" })
        {
            var result = AiAnswerReader.Read(bad, [Sheet()]);

            result.IsFailure.ShouldBeTrue(bad);
            result.Error.Code.ShouldBe(AiAnswerReader.Codes.Unusable);
            result.Error.Message.ShouldContain("by hand");
        }
    }

    [Fact]
    public void The_extra_facts_dates_and_notes_come_through_and_more_than_five_hundred_lines_are_cut_and_said()
    {
        var line = Line(material: string.Empty, quantity: "4", date: "15.01.2027", details: [new { label = "Tag", value = "T-100" }, new { label = string.Empty, value = "ignored" }]);
        var answer = Answer([.. Enumerable.Repeat(line, 503)], notes: ["Page 2 was blurred"]);

        var reading = AiAnswerReader.Read(answer, [Sheet()]).Value;

        reading.Lines.Count.ShouldBe(AiAnswerReader.MostLines);
        reading.Lines[0].RequiredDate.ShouldBe(new DateOnly(2027, 1, 15));
        reading.Lines[0].Quantity.ShouldBe(4m, "a quantity written as text is read");
        reading.Lines[0].Extras.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(new RfqLineExtra("Tag", "T-100"));
        reading.Warnings.ShouldContain(warning => warning.Code == AiAnswerReader.Codes.TooManyLines);
        reading.Warnings.ShouldContain(warning => warning.Code == AiAnswerReader.Codes.Note && warning.Message.Contains("Page 2 was blurred", StringComparison.Ordinal));
    }
}
