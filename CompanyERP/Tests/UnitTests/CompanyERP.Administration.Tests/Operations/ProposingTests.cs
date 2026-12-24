using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>What the customer reads (docs/adr/0071): the approved prices unchanged, what people put in words of their own, the VAT, and how long it holds. The example is the plan's.</summary>
public sealed class ProposingTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    private static readonly ProposalBasisItem Gasket = new("rfq-101", 1, "00010", "6000001", "Spiral gasket", "ASME B16.20", "Flexitallic", "CGI-150-4", 10, "EA", 14, true, 15.73m, 157.30m, null);
    private static readonly ProposalBasisItem Valve = new("rfq-102", 2, "00020", "6000002", "Ball valve 2\"", null, "Kitz", "150UTDZM", 2, "EA", 30, true, 1331m, 2662m, null);
    private static readonly ProposalBasisItem Bolt = new("rfq-103", 3, "00030", null, "Stud bolt M16", null, null, null, 50, "EA", 7, true, 2.42m, 121m, null);

    private static readonly ProposalOffering Usual = new(30, 5, []);

    private static ProposalBasis Basis(params ProposalBasisItem[] items) => new(IsApproved: true, "USD", items.Length == 0 ? [Gasket, Valve, Bolt] : items);

    private static ProposalResult Work(ProposalBasis? basis = null, ProposalOffering? offering = null) => Proposing.Work(basis ?? Basis(), offering ?? Usual, Today);

    private static ProposalOffering Saying(params ProposalItemWords[] words) => Usual with { Words = words };

    private static string[] Codes(IReadOnlyList<ProposalNote> notes) => [.. notes.Select(note => note.Code)];

    // ---- the figures -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_example_of_the_plan_comes_with_its_prices_unchanged_and_the_VAT_on_top()
    {
        var result = Work();

        result.Items.Select(item => (item.Number, item.CustomerLineReference, item.UnitPrice, item.Amount)).ShouldBe([(1, "00010", 15.73m, 157.30m), (2, "00020", 1331m, 2662m), (3, "00030", 2.42m, 121m)]);
        (result.Total, result.VatPercent, result.VatAmount, result.TotalWithVat).ShouldBe((2940.30m, 5m, 147.02m, 3087.32m));
        (result.Day, result.ValidityDays, result.ValidUntil, result.OfferedCount, result.Currency).ShouldBe((Today, 30, new DateOnly(2027, 1, 22), 3, "USD"));
        (Codes(result.Problems), Codes(result.Warnings), Codes(result.Notes)).ShouldBe(([], [], []), new SameCodes());
    }

    [Theory]
    [InlineData("USD", 5, 0.10, 0.01)] // Half a cent is rounded up, as everybody does by hand.
    [InlineData("JPY", 10, 1005, 101)]
    [InlineData("KWD", 5, 10.01, 0.501)]
    [InlineData("USD", 0, 100, 0)] // Zero rated is something else than no VAT line.
    public void The_VAT_has_the_decimals_of_the_currency(string currency, int percent, double amount, double vat)
    {
        var item = Gasket with { Quantity = 1, UnitPrice = (decimal)amount, Amount = (decimal)amount };

        var result = Work(Basis(item) with { Currency = currency }, Usual with { VatPercent = percent });

        result.VatAmount.ShouldBe((decimal)vat);
        result.TotalWithVat.ShouldBe((decimal)amount + (decimal)vat);
    }

    [Fact]
    public void Without_a_VAT_line_the_total_is_what_the_customer_pays()
    {
        var result = Work(offering: Usual with { VatPercent = null });

        (result.Total, result.VatPercent, result.VatAmount, result.TotalWithVat).ShouldBe((2940.30m, null, null, 2940.30m));
    }

    [Fact]
    public void An_item_without_a_price_is_shown_as_not_quoted_and_the_others_go_ahead()
    {
        var result = Work(Basis(Gasket, Valve with { IsOffered = false, UnitPrice = null, Amount = null, DeliveryDays = null }, Bolt with { DeliveryDays = null }));

        (result.Items.Count, result.OfferedCount, result.Total).ShouldBe((3, 2, 278.30m));
        (result.Items[1].IsOffered, result.Items[1].UnitPrice, result.Items[1].Amount).ShouldBe((false, null, null));
        result.Problems.ShouldBeEmpty();
        result.Notes.ShouldBe(
        [
            new ProposalNote("not_quoted", "There is no price for item 2: the customer reads \"Not quoted\" there."),
            new ProposalNote("no_delivery_time", "No delivery time is given for item 3."),
        ]);
    }

    [Fact]
    public void There_are_no_prices_until_the_cost_sheet_is_approved()
    {
        var result = Work(new ProposalBasis(IsApproved: false, "USD", [Gasket with { UnitPrice = null, Amount = null }, Valve with { UnitPrice = null, Amount = null }]));

        (result.Total, result.VatAmount, result.TotalWithVat).ShouldBe((null, null, null));
        result.Problems.ShouldBe([new ProposalNote("cost_sheet_open", "The cost sheet is not approved. Its prices come here as soon as it is.")]);
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Nothing_is_offered_when_no_item_has_a_price()
    {
        var result = Work(Basis(Gasket with { IsOffered = false, UnitPrice = null, Amount = null }));

        (result.Total, result.TotalWithVat).ShouldBe((null, null));
        Codes(result.Problems).ShouldBe(["nothing_offered"]);
    }

    // ---- what somebody has to read ---------------------------------------------------------------------------------------------

    [Fact]
    public void It_is_pointed_out_when_it_holds_longer_than_a_supplier_s_price()
    {
        var (soon, later) = (new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 15));

        Work(Basis(Gasket with { HoldsUntil = later }, Valve with { HoldsUntil = soon }, Bolt with { HoldsUntil = soon })).Warnings.ShouldBe(
        [
            new ProposalNote("holds_shorter", "The proposal is valid until 22 January 2027, but the suppliers' prices for items 2 and 3 only until 10 January 2027."),
            new ProposalNote("holds_shorter", "The proposal is valid until 22 January 2027, but the supplier's price for item 1 only until 15 January 2027."),
        ]);

        // The same day is long enough; and what is not offered costs nothing.
        Work(Basis(Gasket with { HoldsUntil = new DateOnly(2027, 1, 22) }, Valve with { HoldsUntil = soon, IsOffered = false, UnitPrice = null, Amount = null })).Warnings.ShouldBeEmpty();
        Work(Basis(Gasket with { HoldsUntil = soon }), Usual with { ValidityDays = 5 }).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_proposal_that_does_not_say_how_long_it_holds_and_a_price_of_nothing_are_pointed_out()
    {
        var result = Work(Basis(Gasket with { UnitPrice = 0, Amount = 0, HoldsUntil = Today }, Bolt), Usual with { ValidityDays = null });

        (result.ValidityDays, result.ValidUntil).ShouldBe((null, null));
        result.Warnings.ShouldBe([new ProposalNote("no_validity", "The proposal does not say how long it is valid."), new ProposalNote("zero_price", "The price of item 1 is 0.")]);
    }

    // ---- words of people's own -------------------------------------------------------------------------------------------------

    [Fact]
    public void Everything_of_an_item_but_its_price_and_quantity_can_be_put_in_other_words()
    {
        ProposalItemWords[] words =
        [
            new("rfq-101", ProposalItemField.Description, "Spiral wound gasket", "Spiral gasket"),
            new("rfq-101", ProposalItemField.Specification, null, "ASME B16.20"),
            new("rfq-101", ProposalItemField.Manufacturer, null, "Flexitallic"),
            new("rfq-101", ProposalItemField.PartNumber, null, "CGI-150-4"),
            new("rfq-101", ProposalItemField.DeliveryDays, "21", "14"),
            new("rfq-103", ProposalItemField.Specification, "ASTM A193 B7", null),
        ];

        var result = Work(offering: Saying(words));

        var gasket = result.Items[0];
        (gasket.Description, gasket.Specification, gasket.Manufacturer, gasket.PartNumber, gasket.DeliveryDays).ShouldBe(("Spiral wound gasket", null, null, null, 21));
        (gasket.UnitPrice, gasket.Amount, gasket.Quantity, gasket.CustomerLineReference, gasket.MaterialNumber).ShouldBe((15.73m, 157.30m, 10m, "00010", "6000001"));
        result.Items[2].Specification.ShouldBe("ASTM A193 B7");
        result.Words.ShouldBe(words);
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Words_hold_only_as_long_as_what_they_were_typed_for_stands_there()
    {
        ProposalItemWords[] words =
        [
            new("rfq-101", ProposalItemField.Manufacturer, "Flexitallic (France)", "Flexitallic"),
            new("rfq-102", ProposalItemField.Manufacturer, null, "Neway"),
            new("rfq-102", ProposalItemField.DeliveryDays, "3", "2"),
            new("rfq-103", ProposalItemField.Manufacturer, "Any make", "Acme"),
            new("rfq-999", ProposalItemField.Description, "An item that is gone", "Gone"),
        ];

        var result = Work(offering: Saying(words));

        // Another supplier was taken for items 2 and 3 since: a make that was typed for the first must not be promised with the second.
        result.Items.Select(item => (item.Manufacturer, item.DeliveryDays)).ShouldBe([("Flexitallic (France)", 14), ("Kitz", 30), (null, 7)]);
        result.Words.ShouldBe([words[0]]);
        result.Warnings.ShouldBe(
        [
            new ProposalNote("words_not_used", "The make that was typed for items 2 and 3 was for another offer, so it is not used any more. Look at what stands there now."),
            new ProposalNote("words_not_used", "The delivery time that was typed for item 2 was for another offer, so it is not used any more. Look at what stands there now."),
        ]);
    }

    [Theory]
    [InlineData("Flexitallic", "CGI-150-4", null, null, "Flexitallic", "CGI-150-4")] // The supplier says nothing: what was asked for.
    [InlineData("Flexitallic", "CGI-150-4", "FLEXITALLIC", null, "FLEXITALLIC", "CGI-150-4")]
    [InlineData("Flexitallic", "CGI-150-4", "Lamons", null, "Lamons", null)] // The part number that was asked for is of the other make.
    [InlineData("Flexitallic", "CGI-150-4", "Lamons", "L-77", "Lamons", "L-77")]
    [InlineData("Flexitallic", "CGI-150-4", null, "CGI-150-4B", "Flexitallic", "CGI-150-4B")]
    [InlineData(null, "CGI-150-4", "Lamons", null, "Lamons", "CGI-150-4")]
    [InlineData(" ", null, " ", "", null, null)]
    public void The_make_and_the_part_number_offered_belong_together(string? askedMake, string? askedPart, string? offeredMake, string? offeredPart, string? make, string? part) =>
        Proposing.Offered(askedMake, askedPart, offeredMake, offeredPart).ShouldBe((make, part));

    // ---- what somebody has seen ------------------------------------------------------------------------------------------------

    [Fact]
    public void The_stamp_is_another_one_when_the_customer_would_read_something_else_and_not_otherwise()
    {
        var stamp = Work().Stamp;

        // The words and the terms are the person's own, and the order in which the items came says nothing.
        Work(offering: new ProposalOffering(60, null, [new ProposalItemWords("rfq-101", ProposalItemField.Description, "Gasket", "Spiral gasket")])).Stamp.ShouldBe(stamp);
        Work(Basis(Bolt, Gasket, Valve)).Stamp.ShouldBe(stamp);
        Work(Basis(Gasket with { UnitPrice = 15.7300m, HoldsUntil = Today }, Valve, Bolt)).Stamp.ShouldBe(stamp);

        ProposalBasis[] others =
        [
            Basis(Gasket with { UnitPrice = 15.74m }, Valve, Bolt),
            Basis(Gasket with { Amount = 157.31m }, Valve, Bolt),
            Basis(Gasket with { Quantity = 11 }, Valve, Bolt),
            Basis(Gasket with { Manufacturer = "Lamons" }, Valve, Bolt),
            Basis(Gasket with { DeliveryDays = 15 }, Valve, Bolt),
            Basis(Gasket, Valve),
            Basis() with { Currency = "EUR" },
            Basis() with { IsApproved = false },
        ];
        others.Select(basis => Work(basis).Stamp).Append(stamp).Distinct().Count().ShouldBe(others.Length + 1);
    }

    private sealed class SameCodes : IEqualityComparer<(string[], string[], string[])>
    {
        public bool Equals((string[], string[], string[]) x, (string[], string[], string[]) y) => x.Item1.SequenceEqual(y.Item1) && x.Item2.SequenceEqual(y.Item2) && x.Item3.SequenceEqual(y.Item3);

        public int GetHashCode((string[], string[], string[]) obj) => obj.Item1.Length;
    }
}
