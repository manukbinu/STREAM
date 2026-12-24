using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>The suppliers' prices side by side (docs/adr/0069): which price counts, what it is in one currency, which is the lowest, which is selected, and what a person is told.</summary>
public sealed class PriceComparingTests
{
    private const long Each = 7;
    private const long Metre = 8;

    private const long A = 11;
    private const long B = 12;
    private const long C = 13;

    private static readonly DateOnly Today = new(2026, 12, 23);

    private static readonly QuotationLineAsked Gasket = new(1, 101, 201, "ITM-201", "Spiral gasket", "DN50 PN16", null, null, 10, Each, "EA", null);
    private static readonly QuotationLineAsked Valve = new(2, 102, 202, "ITM-202", "Ball valve 2\"", null, "Acme Valves", "BV-2", 2, Each, "EA", null);
    private static readonly QuotationLineAsked Bolt = new(3, 103, 203, "ITM-203", "Stud bolt M16", null, null, null, 50, Each, "EA", null);

    private static readonly QuotationLineAsked[] Rfq = [Gasket, Valve, Bolt];

    private static QuotedItem Priced(QuotationLineAsked asked, decimal? price, string? currency = "USD", int? days = null) => new(asked, new QuotationLineAnswer(price, currency, days));

    private static QuotedVersion Original(params QuotedItem[] items) => new(0, null, "FCA", items);

    private static QuotedBy Of(long supplier, params QuotedVersion[] versions) => new(supplier, Code(supplier), supplier * 100, $"SQ-26-{supplier:D5}", IsChecked: true, versions);

    private static string Code(long supplier) => $"SED-V0{supplier}";

    private static ComparisonTerms Terms(string? currency = "USD", params (string Currency, decimal Rate)[] rates) => new(currency, rates.ToDictionary(rate => rate.Currency, rate => rate.Rate), Today);

    private static List<ComparedLine> Lines(IReadOnlyList<QuotedBy> quotations, params QuotationLineAsked[] rfq) =>
        [.. PriceComparing.ItemsOf(rfq.Length == 0 ? Rfq : rfq, quotations).Select((item, position) => new ComparedLine(
            position + 1, item.Key, item.Asked.Description, item.Asked.Specification, item.Asked.ManufacturerName, item.Asked.PartNumber, item.Asked.Quantity, item.Asked.UnitId, item.Asked.UnitCode))];

    private static ComparisonResult Compare(IReadOnlyList<QuotedBy> quotations, ComparisonTerms? terms = null, IReadOnlyList<ComparedLine>? lines = null, params string[] toChoose) =>
        PriceComparing.Compare(terms ?? Terms(), lines ?? Lines(quotations), quotations, toChoose);

    private static List<string> Codes(IEnumerable<ComparisonNote> notes) => [.. notes.Select(note => note.Code)];

    /// <summary>Three suppliers and three items: each is the cheapest for something, one answers in euros and one says nothing about the valve.</summary>
    private static QuotedBy[] Example() =>
    [
        Of(C, Original(Priced(Gasket, 12.80m, "EUR"), Priced(Valve, null), Priced(Bolt, 2.00m))),
        Of(A, Original(Priced(Gasket, 13.00m), Priced(Valve, 1_180.00m), Priced(Bolt, 2.10m))),
        Of(B, Original(Priced(Gasket, 14.20m), Priced(Valve, 1_100.00m), Priced(Bolt, 2.35m))),
    ];

    // ---- the lowest price ------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_lowest_price_of_every_item_is_selected_whoever_it_is_from()
    {
        var result = Compare(Example(), Terms("USD", ("EUR", 1.0859m)));

        result.Suppliers.Select(supplier => (supplier.SupplierId, supplier.ItemsPriced, supplier.Total)).ShouldBe([(A, 3, 2_595.00m), (B, 3, 2_459.50m), (C, 2, 239.00m)]);
        result.Items.Select(item => (item.SelectedSupplierId, item.Outcome, item.Selected!.Amount)).ShouldBe(
            [(A, ComparisonOutcome.Offered, 130.00m), (B, ComparisonOutcome.Offered, 2_200.00m), (C, ComparisonOutcome.Offered, 100.00m)]);
        (result.ItemCount, result.OfferedCount, result.SelectedTotal).ShouldBe((3, 3, 2_430.00m));
        result.Items[0].Offers.Select(offer => offer.IsLowest).ShouldBe([true, false, false]);
        result.Problems.ShouldBeEmpty();
        result.ToConfirm.ShouldBeEmpty();
    }

    [Fact]
    public void A_price_in_another_currency_is_converted_and_the_amount_is_rounded_once()
    {
        var offer = Compare(Example(), Terms("USD", ("EUR", 1.0859m))).Items[0].Offers.Single(candidate => candidate.SupplierId == C);

        (offer.UnitPrice, offer.Currency, offer.Rate).ShouldBe((12.80m, "EUR", 1.0859m));
        offer.Price.ShouldBe(13.89952m);
        offer.Amount.ShouldBe(139.00m);
    }

    [Theory]
    [InlineData("USD", 0.0135, 1000, 13.50)]
    [InlineData("USD", 2.345, 1, 2.35)]
    [InlineData("JPY", 10.5, 3, 32)]
    [InlineData("KWD", 0.0015, 1, 0.002)]
    public void An_amount_has_the_decimals_of_its_currency_and_a_half_is_rounded_up(string currency, decimal price, decimal quantity, decimal amount)
    {
        var asked = Gasket with { Quantity = quantity };
        QuotedBy[] quotations = [Of(A, Original(Priced(asked, price, currency)))];

        Compare(quotations, Terms(currency), Lines(quotations, asked)).SelectedTotal.ShouldBe(amount);
    }

    [Fact]
    public void Of_equal_prices_the_quicker_delivery_is_selected_and_then_the_first_id_and_both_are_the_lowest()
    {
        QuotedBy[] quotations =
        [
            Of(A, Original(Priced(Gasket, 13m, days: 30), Priced(Valve, 5m), Priced(Bolt, 2m, days: 10))),
            Of(B, Original(Priced(Gasket, 13m, days: 14), Priced(Valve, 5m), Priced(Bolt, 2m))),
        ];

        var result = Compare(quotations);

        result.Items.Select(item => item.SelectedSupplierId).ShouldBe([B, A, A]);
        result.Items[0].Offers.ShouldAllBe(offer => offer.IsLowest);
    }

    [Fact]
    public void Another_supplier_at_the_same_price_needs_no_reason_and_a_dearer_one_does()
    {
        QuotedBy[] quotations = [Of(A, Original(Priced(Gasket, 13m), Priced(Valve, 5m), Priced(Bolt, 2m))), Of(B, Original(Priced(Gasket, 13m), Priced(Valve, 6m), Priced(Bolt, 3m)))];
        var lines = Lines(quotations).ConvertAll(line => line with { Choice = ComparisonChoice.Supplier, ChosenSupplierId = B });

        var result = Compare(quotations, lines: lines);

        result.Items.Select(item => item.NeedsReason).ShouldBe([false, true, true]);
        result.Problems.Single().ShouldBe(new ComparisonNote("reason", "Say why the lowest price is not selected for items 2 and 3."));
        result.Items.Select(item => item.SelectedSupplierId).ShouldBe([B, B, B]);

        var explained = lines.ConvertAll(line => line.Number == 1 ? line : line with { Reason = "Delivers in time" });
        Compare(quotations, lines: explained).Problems.ShouldBeEmpty();
    }

    // ---- prices that are not simply compared -----------------------------------------------------------------------------------

    [Fact]
    public void A_price_of_zero_is_never_selected_by_itself_and_is_pointed_out_when_a_person_selects_it()
    {
        QuotedBy[] quotations = [Of(A, Original(Priced(Gasket, 0m), Priced(Valve, 0m), Priced(Bolt, 2m))), Of(B, Original(Priced(Gasket, 14.20m), Priced(Valve, null), Priced(Bolt, 3m)))];

        var result = Compare(quotations);
        result.Items[0].SelectedSupplierId.ShouldBe(B);
        result.Items[0].Offers.Single(offer => offer.SupplierId == A).IsLowest.ShouldBeFalse();
        (result.Items[1].SelectedSupplierId, result.Items[1].Outcome).ShouldBe((null, null));
        result.Problems.Single().Message.ShouldBe("Decide on item 2: no price above 0 can be compared. Select a supplier, or say Not quoted or Left out for it.");

        var free = Compare(quotations, lines: Lines(quotations).ConvertAll(line => line.Number == 3 ? line : line with { Choice = ComparisonChoice.Supplier, ChosenSupplierId = A }));
        free.Problems.ShouldBeEmpty();
        free.Items[0].NeedsReason.ShouldBeFalse();
        free.ToConfirm.Single().ShouldBe(new ComparisonNote("zero_price", $"Supplier {Code(A)} gives a price of 0 for items 1 and 2."));
    }

    [Fact]
    public void Without_a_rate_a_currency_or_the_same_unit_a_price_is_not_compared_and_it_says_why()
    {
        QuotedBy[] quotations =
        [
            Of(A, Original(Priced(Gasket, 1m, "GBP"), Priced(Valve, 1m, null), Priced(Bolt with { UnitId = Metre, UnitCode = "M" }, 1m))),
            Of(B, Original(Priced(Gasket, 14.20m), Priced(Valve, 1_100m), Priced(Bolt, 2.35m))),
        ];

        var result = Compare(quotations);

        var theirs = result.Items.Select(item => item.Offers.Single(offer => offer.SupplierId == A)).ToList();
        theirs.Select(offer => offer.Notes.Single().Message).ShouldBe(
            ["There is no exchange rate for GBP.", "The quotation does not say in which currency this price is.", "The price is per M, not per EA."]);
        theirs.ShouldAllBe(offer => !offer.CanBeSelected && !offer.IsLowest);
        result.Items.Select(item => item.SelectedSupplierId).ShouldBe([B, B, B]);
        (result.Suppliers[0].ItemsPriced, result.Suppliers[0].Total).ShouldBe((0, 0m));

        // It could be the lowest, so it is said once more before the comparison is completed.
        result.ToConfirm.Single().ShouldBe(new ComparisonNote("not_compared", $"The price of supplier {Code(A)} for items 1, 2 and 3 is not compared."));

        var chosen = Compare(quotations, lines: Lines(quotations).ConvertAll(line => line.Number == 1 ? line with { Choice = ComparisonChoice.Supplier, ChosenSupplierId = A } : line));
        (chosen.Items[0].SelectedSupplierId, chosen.Items[0].Outcome).ShouldBe((null, null));
        chosen.Problems.Single().Code.ShouldBe("chosen_unavailable");
    }

    [Fact]
    public void Until_the_currency_is_chosen_nothing_is_compared_and_that_is_all_that_is_asked()
    {
        var result = Compare(Example(), Terms(null));

        result.SelectedTotal.ShouldBeNull();
        result.OfferedCount.ShouldBe(0);
        result.Problems.Single().ShouldBe(new ComparisonNote("currency", "Choose the currency of the comparison."));
    }

    [Fact]
    public void An_amount_that_cannot_be_kept_is_not_compared_and_stops_nothing()
    {
        var many = Gasket with { Quantity = RfqLine.MaxQuantity };
        QuotedBy[] quotations = [Of(A, Original(Priced(many, SupplierQuotationLine.MaxUnitPrice, "KWD"))), Of(B, Original(Priced(many, 0.01m)))];

        var result = Compare(quotations, Terms("VND", ("KWD", 85_000m), ("USD", 0.0001m)), Lines(quotations, many));

        result.Items[0].Offers[0].Notes.Single().Code.ShouldBe("too_large");
        result.Items[0].SelectedSupplierId.ShouldBe(B);
    }

    // ---- which price counts ----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_latest_version_that_has_prices_counts_and_a_later_one_without_any_is_pointed_out()
    {
        var quotation = Of(
            A,
            Original(Priced(Gasket, 15m), Priced(Valve, 1_200m), Priced(Bolt, 2.50m)),
            new QuotedVersion(1, null, "DDP Abu Dhabi", [Priced(Gasket, 13m), Priced(Valve, 1_180m), Priced(Bolt, 2.10m)], "EXW Hamburg, packing extra"),
            new QuotedVersion(2, null, "DDP Abu Dhabi", [Priced(Gasket, null), Priced(Valve, null), Priced(Bolt, null)]));

        var result = Compare([quotation]);

        result.SelectedTotal.ShouldBe(2_595.00m);
        (result.Suppliers[0].Version, result.Suppliers[0].DeliveryTerms, result.Suppliers[0].Remarks).ShouldBe((1, "DDP Abu Dhabi", "EXW Hamburg, packing extra"));
        result.Suppliers[0].Notes.Single().ShouldBe(new ComparisonNote("later_unanswered", "Revision 2 has no prices yet."));
        result.ToConfirm.Single().Message.ShouldBe($"Supplier {Code(A)}, quotation SQ-26-00011: Revision 2 has no prices yet.");
    }

    [Fact]
    public void An_item_that_is_still_asked_for_and_has_no_new_price_keeps_its_last_one_and_that_is_pointed_out()
    {
        var quotation = Of(
            A,
            new QuotedVersion(0, new DateOnly(2026, 12, 1), null, [Priced(Gasket, 15m, days: 20), Priced(Valve, 1_200m), Priced(Bolt, 2.50m)]),
            new QuotedVersion(1, new DateOnly(2027, 1, 31), null, [Priced(Gasket, null, days: 5), Priced(Valve, 1_180m), Priced(Bolt, 2.10m)]));

        var result = Compare([quotation]);

        var gasket = result.Items[0].Offers.Single();
        (gasket.Version, gasket.UnitPrice, gasket.DeliveryDays, gasket.ValidUntil).ShouldBe((0, 15m, 20, new DateOnly(2026, 12, 1)));
        gasket.Notes.Select(note => note.Message).ShouldBe(["The price is of the original: Revision 1 gives none for this item.", "It was valid until 1 Dec 2026."]);
        result.Items[1].Offers.Single().Version.ShouldBe(1);
        Codes(result.ToConfirm).ShouldBe(["earlier_price", "earlier_price_expired"]);
        result.ToConfirm[0].Message.ShouldBe($"Supplier {Code(A)} gives no price for item 1 in its latest version, so an earlier one is used.");
    }

    [Fact]
    public void An_earlier_price_goes_with_what_was_asked_for_it()
    {
        // It was asked per piece then, and per metre now: the old price is not one per metre.
        var quotation = Of(
            A,
            Original(Priced(Bolt, 2.50m)),
            new QuotedVersion(1, null, null, [Priced(Bolt with { UnitId = Metre, UnitCode = "M" }, null), Priced(Gasket with { Number = 4 }, 13m)]));
        QuotedBy[] quotations = [quotation];

        var perPiece = Compare(quotations, lines: Lines(quotations, Bolt)).Items[0].Offers.Single();
        perPiece.CanBeSelected.ShouldBeTrue();

        var perMetre = Compare(quotations, lines: Lines(quotations, Bolt with { UnitId = Metre, UnitCode = "M" })).Items[0].Offers.Single();
        Codes(perMetre.Notes).ShouldContain("other_unit");
    }

    [Fact]
    public void An_item_that_was_taken_out_of_the_version_that_counts_has_no_offer()
    {
        var quotation = Of(A, Original(Priced(Gasket, 13m), Priced(Valve, 1_180m), Priced(Bolt, 2.10m)), new QuotedVersion(1, null, null, [Priced(Gasket, 12m), Priced(Bolt, 2m)]));

        var result = Compare([quotation, Of(B, Original(Priced(Valve, 1_300m)))]);

        result.Items[1].Offers.Select(offer => offer.SupplierId).ShouldBe([B]);
        result.Items[1].SelectedSupplierId.ShouldBe(B);
        result.Items[0].Offers.Select(offer => offer.SupplierId).ShouldBe([A]);
    }

    [Fact]
    public void A_supplier_that_was_asked_and_gave_no_price_stands_there_without_one()
    {
        var result = Compare(Example(), Terms("USD", ("EUR", 1.0859m)));

        var valve = result.Items[1].Offers.Single(offer => offer.SupplierId == C);
        (valve.UnitPrice, valve.Currency, valve.CanBeSelected).ShouldBe((null, null, false));
        valve.Notes.ShouldBeEmpty();
    }

    // ---- which item is which ---------------------------------------------------------------------------------------------------

    [Fact]
    public void What_only_a_revision_asks_for_is_added_once_and_found_by_its_item_or_by_the_same_words()
    {
        var flange = new QuotationLineAsked(4, null, 204, "ITM-204", "Flange", null, null, null, 4, Each, "EA", null);
        var cable = new QuotationLineAsked(5, null, null, null, "Cable gland", null, "Acme", "CG-20", 6, Each, "EA", null);
        QuotedBy[] quotations =
        [
            Of(A, Original(Priced(Gasket, 13m)), new QuotedVersion(1, null, null, [Priced(Gasket, 13m), Priced(flange, 40m), Priced(cable, 9m)])),
            Of(B, Original(Priced(Gasket, 14m), Priced(cable with { Number = 7, Specification = "Brass" }, 8m), Priced(flange with { Number = 9, Description = "Flange DN50" }, 41m), Priced(cable with { Number = 10, PartNumber = "CG-25" }, 1m))),
        ];

        var items = PriceComparing.ItemsOf(Rfq, quotations);
        items.Select(item => item.Asked.Description).ShouldBe(["Spiral gasket", "Ball valve 2\"", "Stud bolt M16", "Flange", "Cable gland", "Cable gland"]);
        items.Select(item => item.Key).Distinct().Count().ShouldBe(6);
        items.ShouldAllBe(item => item.Key.Length <= ComparisonKeys.MaxLength);

        var result = Compare(quotations);
        result.Items[3].Offers.Select(offer => (offer.SupplierId, offer.LineNumber)).ShouldBe([(A, 4), (B, 9)]);
        result.Items[4].Offers.Select(offer => (offer.SupplierId, offer.LineNumber)).ShouldBe([(A, 5), (B, 7)]);
        result.Items[4].SelectedSupplierId.ShouldBe(B);
        result.Items[4].Offers[1].Notes.Single().Message.ShouldBe("Asked for with another specification.");

        // Another part number is another thing, however alike the words are.
        result.Items[5].Offers.Select(offer => offer.SupplierId).ShouldBe([B]);
    }

    [Fact]
    public void The_same_thing_asked_for_twice_stands_twice_and_the_second_is_the_second_of_everybody()
    {
        var first = new QuotationLineAsked(4, null, 204, "ITM-204", "Flange", null, null, null, 4, Each, "EA", null);
        var second = first with { Number = 5, Quantity = 9 };
        QuotedBy[] quotations = [Of(A, Original(Priced(first, 40m), Priced(second, 38m))), Of(B, Original(Priced(first with { Number = 6 }, 41m), Priced(second with { Number = 8 }, 37m)))];

        var result = Compare(quotations, lines: Lines(quotations));

        result.Items.Skip(3).Select(item => (item.Line.Quantity, item.SelectedSupplierId)).ShouldBe([(4m, A), (9m, B)]);
    }

    [Fact]
    public void An_item_of_the_rfq_and_the_same_item_added_by_a_revision_are_two()
    {
        QuotedBy[] quotations = [Of(A, Original(Priced(Gasket, 13m), Priced(Gasket with { Number = 4, RfqLineId = null, Quantity = 5 }, 12m)))];

        Compare(quotations).Items.Select(item => (item.Line.Number, item.Selected?.UnitPrice)).ShouldBe([(1, 13m), (2, null), (3, null), (4, 12m)]);
    }

    [Fact]
    public void Two_items_are_told_to_be_the_same_as_a_revision_for_several_suppliers_tells_it()
    {
        var before = new QuotationLineAsked(1, 101, 201, "ITM-201", "Spiral gasket", null, null, null, 10, Each, "EA", null);
        QuotationLineAsked[] added =
        [
            new(2, null, 204, "ITM-204", "Flange", null, null, null, 4, Each, "EA", null),
            new(3, null, null, null, "Cable gland", "Brass", "Acme", "CG-20", 6, Each, "EA", null),
        ];

        // What the other supplier is sent of a revision has the keys of the first supplier's.
        var theirs = QuotationChanges.CarryOver([before], [before, .. added], [before with { Number = 7 }], nextNumber: 12);

        theirs.Select(line => line.Number).ShouldBe([7, 12, 13]);
        ComparisonKeys.Of(theirs).ShouldBe(ComparisonKeys.Of([before, .. added]));
    }

    // ---- what a person decides -------------------------------------------------------------------------------------------------

    [Fact]
    public void An_item_nobody_gave_a_price_for_is_not_quoted_and_the_others_go_ahead()
    {
        QuotedBy[] quotations = [Of(A, Original(Priced(Gasket, 13m), Priced(Valve, null)))];

        var result = Compare(quotations);

        result.Items.Select(item => item.Outcome).ShouldBe([ComparisonOutcome.Offered, ComparisonOutcome.NotQuoted, ComparisonOutcome.NotQuoted]);
        (result.ItemCount, result.OfferedCount, result.SelectedTotal).ShouldBe((3, 1, 130m));
        result.Problems.ShouldBeEmpty();
        result.ToConfirm.Single().ShouldBe(new ComparisonNote("nobody_quoted", "Nobody has given a price for items 2 and 3. They are shown as Not quoted."));
    }

    [Fact]
    public void An_item_can_be_left_out_or_not_quoted_although_there_are_prices()
    {
        var quotations = Example();
        var lines = Lines(quotations);
        lines[0] = lines[0] with { Choice = ComparisonChoice.LeftOut };
        lines[1] = lines[1] with { Choice = ComparisonChoice.NotQuoted };

        var result = Compare(quotations, Terms("USD", ("EUR", 1.0859m)), lines);

        result.Items.Select(item => (item.Outcome, item.SelectedSupplierId)).ShouldBe(
            [(ComparisonOutcome.LeftOut, null), (ComparisonOutcome.NotQuoted, null), (ComparisonOutcome.Offered, C)]);
        (result.ItemCount, result.OfferedCount, result.SelectedTotal).ShouldBe((2, 1, 100m));
        result.Suppliers.Select(supplier => (supplier.ItemsPriced, supplier.Total)).ShouldBe([(2, 2_465.00m), (2, 2_317.50m), (1, 100.00m)]);
        result.Problems.ShouldBeEmpty();
    }

    [Fact]
    public void Something_has_to_be_selected()
    {
        var quotations = Example();

        var result = Compare(quotations, lines: Lines(quotations).ConvertAll(line => line with { Choice = ComparisonChoice.LeftOut }));
        result.Problems.Single().Code.ShouldBe("nothing_selected");

        Compare([Of(A, Original(Priced(Gasket, null)))]).Problems.Single().ShouldBe(new ComparisonNote("no_prices", "No supplier has given a price yet."));
    }

    [Fact]
    public void What_is_unusual_about_the_selected_prices_is_pointed_out_once_for_a_supplier()
    {
        QuotedBy[] quotations =
        [
            new(A, Code(A), 1100, "SQ-26-00011", IsChecked: false, [new QuotedVersion(0, new DateOnly(2026, 12, 22), null, [Priced(Gasket with { Quantity = 8 }, 13m), Priced(Valve, 5m), Priced(Bolt with { Quantity = 40 }, 2m)])]),
            new(B, Code(B), 1200, "SQ-26-00012", IsChecked: false, [new QuotedVersion(0, null, null, [Priced(Gasket, 99m), Priced(Valve, 99m), Priced(Bolt, 99m)])]),
        ];

        var result = Compare(quotations, null, null, "SQ-26-00020");

        result.Items[0].Offers[0].Notes.Single().Message.ShouldBe("Asked for 8 EA, not 10.");
        result.ToConfirm.Select(note => note.Message).ShouldBe(
        [
            $"Supplier {Code(A)}, quotation SQ-26-00011: Not checked yet.",
            $"Supplier {Code(A)}, quotation SQ-26-00011: Valid until 22 Dec 2026, which has passed.",
            $"Supplier {Code(A)} was asked for another quantity of items 1 and 3.",
            "The supplier of quotation SQ-26-00020 is still to be chosen, so its prices are not compared.",
        ]);

        // The day itself is still within the validity, and nothing of a supplier that is not selected is asked about.
        Codes(PriceComparing.Compare(Terms() with { Today = new DateOnly(2026, 12, 22) }, Lines(quotations), quotations, []).Suppliers[0].Notes).ShouldBe(["not_checked"]);
    }

    [Fact]
    public void A_quantity_in_a_note_is_written_as_everywhere_else()
    {
        var cable = Gasket with { Quantity = 1_012.5m };
        QuotedBy[] quotations = [Of(A, Original(Priced(cable with { Quantity = 1_000 }, 13m)))];

        Compare(quotations, lines: Lines(quotations, cable)).Items[0].Offers[0].Notes.Single().Message.ShouldBe("Asked for 1,000 EA, not 1,012.5.");
    }

    [Fact]
    public void A_long_list_of_items_is_cut_in_words()
    {
        var rfq = Enumerable.Range(1, 30).Select(number => Gasket with { Number = number, RfqLineId = number, ItemId = number }).ToArray();
        QuotedBy[] quotations = [Of(A, Original(Priced(rfq[0], 1m)))];

        Compare(quotations, lines: Lines(quotations, rfq)).ToConfirm.Single().Message.ShouldBe("Nobody has given a price for items 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 and 18 more. They are shown as Not quoted.");
    }

    // ---- the stamp -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_stamp_follows_the_prices_and_not_what_a_person_chooses()
    {
        var quotations = Example();
        var terms = Terms("USD", ("EUR", 1.0859m));
        var stamp = Compare(quotations, terms).Stamp;
        stamp.Length.ShouldBe(32);

        // The same again, with numbers as the database writes them, and with other choices.
        Compare(quotations, Terms("USD", ("EUR", 1.085900m)), Lines(quotations).ConvertAll(line => line with { Quantity = line.Quantity + 0.000m })).Stamp.ShouldBe(stamp);
        Compare(quotations, terms, Lines(quotations).ConvertAll(line => line with { Choice = ComparisonChoice.Supplier, ChosenSupplierId = B, Reason = "In stock" })).Stamp.ShouldBe(stamp);

        // Another rate, another quantity, another price of anybody, another day, another quotation.
        Compare(quotations, Terms("USD", ("EUR", 1.09m))).Stamp.ShouldNotBe(stamp);
        Compare(quotations, terms, Lines(quotations).ConvertAll(line => line with { Quantity = 9 })).Stamp.ShouldNotBe(stamp);
        Compare([quotations[0], quotations[1], Of(B, Original(Priced(Gasket, 14.21m), Priced(Valve, 1_100.00m), Priced(Bolt, 2.35m)))], terms).Stamp.ShouldNotBe(stamp);
        Compare([quotations[0] with { IsChecked = false }, quotations[1], quotations[2]], terms).Stamp.ShouldNotBe(stamp);
        Compare([quotations[0] with { Versions = [.. quotations[0].Versions.Select(version => version with { Remarks = "EXW Hamburg" })] }, quotations[1], quotations[2]], terms).Stamp.ShouldNotBe(stamp);
        Compare(quotations, terms, null, "SQ-26-00020").Stamp.ShouldNotBe(stamp);
        Compare(quotations[..2], terms).Stamp.ShouldNotBe(stamp);
    }

    // ---- rates and decimals ----------------------------------------------------------------------------------------------------

    [Fact]
    public void A_rate_between_two_currencies_comes_from_what_each_is_worth_in_a_third()
    {
        PriceComparing.RateBetween(3.988m, 3.6725m).ShouldBe(1.085909m);
        PriceComparing.RateBetween(3.6725m, 3.6725m).ShouldBe(1m);
        PriceComparing.RateBetween(1m, 3.6725m).ShouldBe(0.272294m);

        // A weak currency keeps six digits that say something.
        PriceComparing.RateBetween(0.0001408m, 3.6725m).ShouldBe(0.0000383390m);
        PriceComparing.RateBetween(0m, 3.6725m).ShouldBeNull();
        PriceComparing.RateBetween(3.6725m, 0m).ShouldBeNull();
    }

    [Theory]
    [InlineData("USD", 2)]
    [InlineData("AED", 2)]
    [InlineData("jpy", 0)]
    [InlineData("KWD", 3)]
    [InlineData(" OMR ", 3)]
    [InlineData(null, 2)]
    public void A_currency_has_its_own_decimals(string? currency, int decimals) => Currencies.DecimalsOf(currency).ShouldBe(decimals);
}
