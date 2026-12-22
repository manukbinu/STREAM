using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>What a revision asks differently: the words for the window, the supplier's sheet and the log, and the same changes made to what another supplier was asked (docs/adr/0067).</summary>
public sealed class QuotationChangesTests
{
    private static QuotationLineAsked Line(int number, long? rfqLine, string description = "Pump", decimal quantity = 10, long? item = null) =>
        new(number, rfqLine, item, null, description, null, null, null, quantity, 7, "EA", null);

    [Fact]
    public void An_item_that_is_asked_as_before_has_nothing_to_say() => QuotationChanges.Of(Line(1, 5), Line(1, 5, " Pump ")).ShouldBeNull();

    [Fact]
    public void Every_part_that_is_asked_differently_is_named_with_what_it_was()
    {
        var before = Line(3, 5) with { RequiredDate = new DateOnly(2027, 3, 1), ManufacturerName = "Example Works" };
        var now = before with
        {
            Quantity = 12.5m, UnitCode = "SET", RequiredDate = null, Description = "Pump with motor", Specification = "Flanged", ManufacturerName = null, PartNumber = "P-1",
        };

        var change = QuotationChanges.Of(before, now).ShouldNotBeNull();

        (change.Number, change.IsNew).ShouldBe((3, false));
        change.Words.ShouldBe(["Quantity was 10", "Unit was EA", "Needed by was 1 Mar 2027", "Description changed", "Specification changed", "Manufacturer was Example Works", "Part number was not said"]);
    }

    [Fact]
    public void What_is_new_and_what_is_left_out_is_told_by_the_numbers_which_stay_the_items_own()
    {
        QuotationLineAsked[] before = [Line(1, 5), Line(2, 6), Line(3, 7)];
        QuotationLineAsked[] now = [Line(1, 5, quantity: 4), Line(3, 7), Line(4, null, "Gasket")];

        var changed = QuotationChanges.Between(before, now);
        changed.Keys.Order().ShouldBe([1, 4]);
        changed[4].ShouldSatisfyAllConditions(change => change.IsNew.ShouldBeTrue(), change => change.Words.ShouldBe(["New item"]));
        QuotationChanges.LeftOut(before, now).ShouldBe([2]);

        QuotationChanges.Summary(changed, [2], ["Currency was USD"]).ShouldBe(["Currency was USD", "Item 1: Quantity was 10", "Item 4: New item", "Item 2: left out"]);
    }

    [Fact]
    public void The_terms_are_told_and_the_message_is_not_among_them()
    {
        var before = new QuotationAsked("Subject", "Message", new DateOnly(2027, 1, 12), "USD", null);

        QuotationChanges.Terms(before, before with { Subject = "Another", Body = "Another" }).ShouldBeEmpty();
        QuotationChanges.Terms(before, new QuotationAsked(null, null, null, "EUR", "FCA")).ShouldBe(["Reply by was 12 Jan 2027", "Currency was USD", "Delivery terms were not said"]);
    }

    /// <summary>A revision may take out the very words that named the customer: the sheet that marks the change must not bring them back.</summary>
    [Fact]
    public void Earlier_words_that_are_not_to_be_repeated_are_only_said_to_have_changed()
    {
        static bool Untold(string words) => words.Contains("Gulf Gas", StringComparison.Ordinal);
        var before = Line(1, 5) with { ManufacturerName = "Made for Gulf Gas", PartNumber = "Gulf Gas 12" };
        var now = before with { ManufacturerName = "Example Works", PartNumber = "P-1", Quantity = 12 };

        QuotationChanges.Of(before, now, Untold).ShouldNotBeNull().Words.ShouldBe(["Quantity was 10", "Manufacturer changed", "Part number changed"]);
        QuotationChanges.Between([before], [now], Untold)[1].Words.ShouldBe(["Quantity was 10", "Manufacturer changed", "Part number changed"]);
        QuotationChanges.Of(before, now)!.Words.ShouldContain("Manufacturer was Made for Gulf Gas", "the company's own people are told");

        // Words that say nothing of it are told, and so is that there were none.
        QuotationChanges.Of(now with { PartNumber = null }, before, Untold)!.Words.ShouldBe(["Quantity was 12", "Manufacturer was Example Works", "Part number was not said"]);

        var asked = new QuotationAsked("Subject", "Message", null, "USD", "DDU, Gulf Gas site");
        QuotationChanges.Terms(asked, asked with { DeliveryTerms = "DDU" }, Untold).ShouldBe(["Delivery terms changed"]);
        QuotationChanges.Terms(asked with { DeliveryTerms = "FCA" }, asked, Untold).ShouldBe(["Delivery terms were FCA"]);
    }

    [Fact]
    public void Another_supplier_gets_only_what_is_changed_on_the_items_it_was_asked_about_under_its_own_numbers()
    {
        // The first supplier was asked for lines 5, 6 and 7 of the RFQ. The other was asked for 7 and 5, in that order, for more of 5, and for 8, which the first never was.
        QuotationLineAsked[] before = [Line(1, 5), Line(2, 6), Line(3, 7)];
        QuotationLineAsked[] after = [Line(1, 5, "Pump with motor"), Line(4, null, "Gasket", 2)];
        QuotationLineAsked[] theirs = [Line(1, 7), Line(2, 5, quantity: 50), Line(3, 8, "Valve")];

        var now = QuotationChanges.CarryOver(before, after, theirs, nextNumber: 6);

        // 7 is left out for both; 5 has its new words and keeps this supplier's own quantity; 8 is as it was; what is added has the next number this supplier's sheet never used.
        now.ShouldBe([Line(2, 5, "Pump with motor", 50), Line(3, 8, "Valve"), Line(6, null, "Gasket", 2)]);
    }

    [Fact]
    public void Something_only_revisions_asked_for_is_the_same_when_it_is_the_same_item_or_the_same_words()
    {
        QuotationLineAsked[] before = [Line(4, null, "Gasket", 2), Line(5, null, "Bolt", 8, item: 77)];
        QuotationLineAsked[] after = [Line(4, null, "Gasket", 3), Line(5, null, "Bolt M8", 8, item: 77)];
        QuotationLineAsked[] theirs = [Line(9, null, "gasket", 2), Line(10, null, " Gasket ", 2), Line(11, null, "Any words", 8, item: 77)];

        QuotationChanges.CarryOver(before, after, theirs, nextNumber: 12).ShouldBe([Line(9, null, "gasket", 2), Line(10, null, " Gasket ", 3), Line(11, null, "Bolt M8", 8, item: 77)]);
    }

    [Fact]
    public void What_is_new_to_the_first_supplier_only_is_not_asked_of_the_other_a_second_time()
    {
        // The other was asked for the valve and the bolts from the start; the first is asked for them only now, and for a gasket that neither had.
        QuotationLineAsked[] before = [Line(1, 5)];
        QuotationLineAsked[] after = [Line(1, 5), Line(2, null, "Valve", 3, item: 8), Line(3, null, "Bolts", 6), Line(4, null, "Gasket", 2)];
        QuotationLineAsked[] theirs = [Line(1, 5), Line(2, 8, "Valve, relief", 4, item: 8), Line(3, 9, " Bolts ", 12)];

        QuotationChanges.CarryOver(before, after, theirs, nextNumber: 4).ShouldBe([.. theirs, Line(4, null, "Gasket", 2)]);
    }

    [Fact]
    public void A_second_line_for_what_the_first_supplier_was_asked_about_already_is_a_second_line_for_the_other_too()
    {
        QuotationLineAsked[] before = [Line(1, 5, item: 9), Line(2, 6, "Bolts")];
        QuotationLineAsked[] after = [.. before, Line(3, null, "Pump, spare", 5, item: 9), Line(4, null, "Bolts", 5)];
        QuotationLineAsked[] theirs = [Line(1, 6, "Bolts"), Line(2, 5, item: 9)];

        QuotationChanges.CarryOver(before, after, theirs, nextNumber: 3).ShouldBe([.. theirs, Line(3, null, "Pump, spare", 5, item: 9), Line(4, null, "Bolts", 5)]);
    }

    // ---- the words a revision starts from --------------------------------------------------------------------------------------

    [Fact]
    public void The_mail_of_a_revision_names_the_revision_the_RFQ_and_the_day()
    {
        EnquiryTexts.RevisionSubject("RFQ-26-00012", 2).ShouldBe("Revision 2 of our request for quotation RFQ-26-00012");
        EnquiryTexts.RevisionBody("RFQ-26-00012", 2, new DateOnly(2027, 2, 5)).ShouldContain("Please send us your revised quotation by 5 February 2027, and mention RFQ-26-00012 in it.");
        EnquiryTexts.RevisionBody("RFQ-26-00012", 2, null).ShouldContain("(Revision 2) lists every item");
    }

    [Theory]
    [InlineData("Revision 1 of our request", 1, 2, "Revision 2 of our request")]
    [InlineData("REVISION 1, then revision 1", 1, 3, "REVISION 3, then revision 3")]
    [InlineData("Revision 10 and Revision 1", 1, 2, "Revision 10 and Revision 2")]
    [InlineData("Revision 1.", 1, 1, "Revision 1.")]
    [InlineData("Pump revision 4", 1, 2, "Pump revision 4")]
    public void The_same_words_name_another_suppliers_own_revision(string text, int written, int own, string expected) => EnquiryTexts.ForRevision(text, written, own).ShouldBe(expected);
}
