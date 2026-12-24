using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>What the customer is offered, worked out from what the suppliers ask (docs/adr/0070): the charges and how they are shared, the profit, the unit price, and that everything adds up to the cent.</summary>
public sealed class CostingTests
{
    private const long Shipping = 1;
    private const long Duty = 2;

    private static CostBasisItem Item(int number, decimal quantity, decimal? cost, ComparisonOutcome? outcome = ComparisonOutcome.Offered, bool notLowest = false, string? reason = null) =>
        new(
            Key(number),
            new QuotationLineAsked(number, 100 + number, 200 + number, $"ITM-{number}", $"Item {number}", null, null, null, quantity, 7, "EA", null),
            outcome,
            cost is null ? null : 11,
            cost is { } amount ? amount / quantity : null,
            cost,
            notLowest,
            reason);

    private static string Key(int number) => $"rfq-{100 + number}";

    private static CostBasis Basis(params CostBasisItem[] items) => new("PC-26-00001", IsCompleted: true, "USD", items);

    private static CostTerms Terms(decimal? profit = 10, params CostCharge[] charges) => new(profit, charges, new Dictionary<string, CostItemTerms>(), new Dictionary<string, decimal>());

    private static CostCharge Amount(decimal value, string currency = "USD") => new(Shipping, null, ChargeBasis.Amount, value, currency);

    private static CostCharge Percent(decimal value) => new(Duty, null, ChargeBasis.Percentage, value, null);

    private static CostTerms With(CostTerms terms, int number, decimal? profit, params CostCharge[] charges) =>
        terms with { Items = new Dictionary<string, CostItemTerms>(terms.Items) { [Key(number)] = new(profit, charges) } };

    private static CostTerms At(CostTerms terms, string currency, decimal rate) => terms with { Rates = new Dictionary<string, decimal>(terms.Rates) { [currency] = rate } };

    private static List<string> Codes(IEnumerable<CostNote> notes) => [.. notes.Select(note => note.Code)];

    private static CostBasis Example() => Basis(Item(1, 10, 130.00m), Item(2, 2, 2_200.00m), Item(3, 50, 100.00m));

    // ---- the example of the plan -----------------------------------------------------------------------------------------------

    [Fact]
    public void Shipping_for_the_whole_RFQ_and_ten_per_cent_come_out_as_agreed()
    {
        var result = Costing.Work(Example(), Terms(10, Amount(243.00m)));

        result.Items.Select(item => (item.Price!.Cost, item.Price.Charges, item.Price.Profit, item.Price.Amount, item.Price.UnitPrice)).ShouldBe(
        [
            (130.00m, 13.00m, 14.30m, 157.30m, 15.73m),
            (2_200.00m, 220.00m, 242.00m, 2_662.00m, 1_331.00m),
            (100.00m, 10.00m, 11.00m, 121.00m, 2.42m),
        ]);
        (result.Cost, result.ChargesTotal, result.Profit, result.Total).ShouldBe((2_430.00m, 243.00m, 267.30m, 2_940.30m));
        result.OfferedCount.ShouldBe(3);
        result.Problems.ShouldBeEmpty();
        result.Notes.ShouldBeEmpty();
    }

    // ---- sharing ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_hundred_over_three_equal_items_loses_no_cent()
    {
        Costing.Share(100.00m, [50, 50, 50], 2).ShouldBe([33.34m, 33.33m, 33.33m]);
        Costing.Share(100m, [50, 50, 50], 0).ShouldBe([34m, 33m, 33m]);
        Costing.Share(100.000m, [50, 50, 50], 3).ShouldBe([33.334m, 33.333m, 33.333m]);
    }

    [Fact]
    public void The_cents_that_are_left_over_go_to_the_items_that_cost_most() =>
        Costing.Share(0.05m, [1, 3, 2, 3], 2).ShouldBe([0.00m, 0.02m, 0.01m, 0.02m]);

    [Fact]
    public void An_item_that_costs_nothing_gets_no_share_unless_none_costs_anything()
    {
        Costing.Share(10.00m, [0, 5, 5], 2).ShouldBe([0.00m, 5.00m, 5.00m]);
        Costing.Share(10.00m, [0, 0, 0], 2).ShouldBe([3.34m, 3.33m, 3.33m]);
        Costing.Share(10.00m, [], 2).ShouldBeEmpty();
        Costing.Share(0m, [1, 2], 2).ShouldBe([0m, 0m]);
    }

    [Fact]
    public void The_largest_amounts_there_can_be_are_shared_without_losing_a_digit() =>
        Costing.Share(Costing.MaxAmount, [Costing.MaxAmount, Costing.MaxAmount, 0.001m], 3).Sum().ShouldBe(Costing.MaxAmount);

    // ---- the charges -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_percentage_is_of_what_the_suppliers_ask_and_never_of_other_charges()
    {
        var result = Costing.Work(Example(), Terms(0, Amount(243.00m), Percent(5)));

        result.Charges.Select(charge => charge.Amount).ShouldBe([243.00m, 121.50m]);
        result.Items.Select(item => item.Price!.Charges).ShouldBe([19.50m, 330.00m, 15.00m]);
        result.ChargesTotal.ShouldBe(364.50m);
    }

    [Fact]
    public void A_charge_for_one_item_is_borne_by_that_item_alone_beside_its_share_of_the_others()
    {
        var result = Costing.Work(Example(), With(Terms(10, Amount(243.00m)), 1, null, Amount(7.00m), Percent(10)));

        var gasket = result.Items[0];
        gasket.Charges.Select(charge => charge.Amount).ShouldBe([7.00m, 13.00m]);
        (gasket.Price!.OwnCharges, gasket.Price.SharedCharges, gasket.Price.Charges).ShouldBe((20.00m, 13.00m, 33.00m));
        (gasket.Price.Profit, gasket.Price.Amount, gasket.Price.UnitPrice).ShouldBe((16.30m, 179.30m, 17.93m));
        result.Items[1].Price!.Charges.ShouldBe(220.00m);
        result.ChargesTotal.ShouldBe(263.00m);
    }

    [Fact]
    public void A_charge_in_another_currency_is_converted_at_the_rate_of_the_sheet()
    {
        var result = Costing.Work(Example(), At(Terms(10, Amount(200.00m, "EUR")), "EUR", 1.215m));

        (result.Charges[0].Rate, result.Charges[0].Amount).ShouldBe((1.215m, 243.00m));
        result.Total.ShouldBe(2_940.30m);
    }

    [Fact]
    public void Without_a_rate_the_charge_is_not_counted_and_it_is_said()
    {
        var result = Costing.Work(Example(), With(Terms(10, Amount(200.00m, "EUR"), Amount(5, "GBP")), 2, null, Amount(1, "EUR")));

        result.Charges.ShouldAllBe(charge => charge.Amount == null && charge.Rate == null);
        result.Problems.Single().ShouldBe(new CostNote("rate", "Enter the exchange rates for EUR and GBP."));
        result.ChargesTotal.ShouldBe(0m);
        (result.ChargesAreKnown, result.PricesAreKnown).ShouldBe((false, false), "a part of the charges is never shown as if it were all of them");
    }

    [Fact]
    public void The_currencies_that_need_a_rate_are_named_once_each() =>
        Costing.CurrenciesOf([Amount(1, "USD"), Percent(2), Amount(3, "EUR"), Amount(4, "USD")]).ShouldBe(["EUR", "USD"]);

    // ---- the profit and the unit price -----------------------------------------------------------------------------------------

    [Fact]
    public void An_item_can_have_a_profit_of_its_own_also_none()
    {
        var result = Costing.Work(Example(), With(With(Terms(10), 1, 25), 3, 0));

        result.Items.Select(item => (item.Price!.ProfitPercent, item.Price.Profit)).ShouldBe([(25m, 32.50m), (10m, 220.00m), (0m, 0.00m)]);
        result.Items[0].Price!.UnitPrice.ShouldBe(16.25m);
    }

    [Theory]
    [InlineData("USD", 1000, 13.50, 0, 0.0135, 13.50)]
    [InlineData("USD", 1000, 12.00, 10, 0.0132, 13.20)]
    [InlineData("USD", 3, 2.00, 0, 0.6667, 2.00)]
    [InlineData("USD", 3, 10.00, 0, 3.34, 10.02)]
    [InlineData("USD", 3, 9.99, 0, 3.33, 9.99)]
    [InlineData("USD", 2.5, 39.33, 0, 15.73, 39.33)]
    [InlineData("USD", 2.5, 39.34, 0, 15.74, 39.35)]
    [InlineData("JPY", 3, 100, 10, 37, 111)]
    [InlineData("JPY", 1000, 400, 0, 0.4, 400)]
    [InlineData("KWD", 7, 10.000, 10, 1.571, 10.997)]
    [InlineData("KWD", 8, 1.000, 0, 0.125, 1.000)]
    public void A_unit_price_has_the_decimals_of_its_currency_and_four_below_one(string currency, double quantity, double cost, double profit, double unitPrice, double amount)
    {
        var price = Costing.Work(Basis(Item(1, (decimal)quantity, (decimal)cost)) with { Currency = currency }, Terms((decimal)profit)).Items.Single().Price!;

        (price.UnitPrice, price.Amount).ShouldBe(((decimal)unitPrice, (decimal)amount));
        price.Profit.ShouldBe(price.Amount - (decimal)cost);
    }

    [Fact]
    public void Rounding_a_unit_price_never_eats_into_the_cost()
    {
        // 100.00 for three is 33.33 each, which would bring in 99.99.
        var price = Costing.Work(Basis(Item(1, 3, 100.00m)), Terms(0)).Items.Single().Price!;

        (price.UnitPrice, price.Amount, price.Profit).ShouldBe((33.34m, 100.02m, 0.02m));
    }

    [Fact]
    public void Whatever_is_put_in_every_row_every_share_and_every_total_adds_up()
    {
        var random = new Random(20261223);
        string[] currencies = ["USD", "JPY", "KWD"];
        for (var round = 0; round < 3_000; round++)
        {
            var currency = currencies[random.Next(currencies.Length)];
            var decimals = Currencies.DecimalsOf(currency);
            decimal Money(int most) => decimal.Round((decimal)random.NextDouble() * random.Next(1, most), decimals, MidpointRounding.AwayFromZero);
            CostCharge Any() => random.Next(3) == 0 ? Percent(decimal.Round((decimal)random.NextDouble() * 30, 3)) : Amount(Money(5_000), random.Next(4) == 0 ? "EUR" : currency);

            var items = Enumerable.Range(1, random.Next(1, 12)).Select(number => Item(number, decimal.Round((decimal)random.NextDouble() * 500, random.Next(4)) + 0.001m, random.Next(12) == 0 ? 0 : Money(20_000))).ToArray();
            var terms = At(Terms(decimal.Round((decimal)random.NextDouble() * 40, 2), [.. Enumerable.Range(0, random.Next(4)).Select(_ => Any())]), "EUR", 1.0859m);
            foreach (var item in items.Where(_ => random.Next(3) == 0))
            {
                terms = With(terms, item.What.Number, random.Next(2) == 0 ? null : random.Next(0, 50), [.. Enumerable.Range(0, random.Next(3)).Select(_ => Any())]);
            }

            var result = Costing.Work(Basis(items) with { Currency = currency }, terms);

            var prices = result.Items.Select(item => item.Price!).ToList();
            foreach (var (item, price) in items.Zip(prices))
            {
                (price.Cost + price.Charges + price.Profit).ShouldBe(price.Amount);
                price.Profit.ShouldBeGreaterThanOrEqualTo(0);
                price.Amount.ShouldBe(decimal.Round(price.UnitPrice * item.What.Quantity, decimals, MidpointRounding.AwayFromZero));
                decimal.Round(price.Amount, decimals).ShouldBe(price.Amount);
                decimal.Round(price.UnitPrice, price.UnitPrice < 1 ? 4 : decimals).ShouldBe(price.UnitPrice);
            }

            prices.Sum(price => price.SharedCharges).ShouldBe(result.Charges.Sum(charge => charge.Amount!.Value));
            result.ChargesTotal.ShouldBe(result.Charges.Concat(result.Items.SelectMany(item => item.Charges)).Sum(charge => charge.Amount!.Value));
            (result.Cost + result.ChargesTotal + result.Profit).ShouldBe(result.Total);
            (result.Cost, result.Total).ShouldBe((items.Sum(item => item.Cost!.Value), prices.Sum(price => price.Amount)));
        }
    }

    // ---- items without a price -------------------------------------------------------------------------------------------------

    [Fact]
    public void An_item_nobody_quoted_stays_without_a_price_and_bears_nothing()
    {
        var basis = Basis(Item(1, 10, 130.00m), Item(2, 1, null, ComparisonOutcome.NotQuoted), Item(3, 5, null, ComparisonOutcome.LeftOut), Item(4, 50, 100.00m));

        var result = Costing.Work(basis, With(Terms(10, Amount(23.00m)), 2, 40, Amount(9)));

        result.Items.Select(item => item.Item.What.Number).ShouldBe([1, 2, 4]);
        result.Items[1].Price.ShouldBeNull();
        result.Items[1].Charges.Single().Amount.ShouldBeNull();
        result.OfferedCount.ShouldBe(2);
        (result.ChargesTotal, result.Total).ShouldBe((23.00m, 278.30m));
        result.Problems.ShouldBeEmpty();
        result.Notes.ShouldBe(
        [
            new CostNote("not_quoted", "There is no price for item 2: it is shown to the customer as Not quoted."),
            new CostNote("left_out", "The comparison leaves out item 3, so it is not offered."),
            new CostNote("not_counted", "The charges and profit set for item 2 are not counted, because no supplier is selected for it."),
        ]);
    }

    [Fact]
    public void A_dearer_supplier_and_a_price_of_nothing_are_pointed_out()
    {
        var result = Costing.Work(Basis(Item(1, 10, 130.00m, notLowest: true, reason: "Delivers next week"), Item(2, 1, 0m), Item(3, 2, 20m, notLowest: true, reason: "Asked for by the customer")), Terms(10));

        result.Notes.ShouldBe(
        [
            new CostNote("not_lowest", "The lowest price is not selected for items 1 and 3. The reasons stand there."),
            new CostNote("zero_price", "The price of item 2 is 0."),
        ]);
    }

    // ---- what keeps it from being submitted ------------------------------------------------------------------------------------

    [Fact]
    public void Nobody_forgets_the_profit()
    {
        var without = Costing.Work(Example(), Terms(null, Amount(243.00m)));
        Codes(without.Problems).ShouldBe(["profit"]);
        (without.ChargesAreKnown, without.PricesAreKnown, without.ChargesTotal).ShouldBe((true, false, 243.00m), "what it costs can be said, what the customer is asked cannot");
        Costing.Work(Example(), Terms(0)).PricesAreKnown.ShouldBeTrue();
        Costing.Work(Example(), Terms(0)).Problems.ShouldBeEmpty();
    }

    [Fact]
    public void A_comparison_that_is_being_changed_has_to_be_completed_first()
    {
        var open = Costing.Work(Example() with { IsCompleted = false }, Terms());

        open.Problems.Single().ShouldBe(new CostNote("comparison_open", "Price comparison PC-26-00001 is being changed. Complete it first: its prices are the costs here."));
        (open.Total, open.PricesAreKnown).ShouldBe((2_673.00m, true), "what it comes to now can be said all the same");
    }

    [Fact]
    public void Without_a_supplier_for_any_item_there_is_nothing_to_offer()
    {
        var undecided = Costing.Work(Basis(Item(1, 10, null, outcome: null)) with { IsCompleted = false }, Terms(10, Amount(5)));

        Codes(undecided.Problems).ShouldBe(["comparison_open", "nothing_offered"]);
        undecided.Items.Single().Price.ShouldBeNull();
        undecided.Charges.Single().Amount.ShouldBeNull();
        undecided.ChargesAreKnown.ShouldBeFalse();
        Codes(Costing.Work(Example() with { Currency = null, IsCompleted = false }, Terms()).Problems).ShouldBe(["comparison_open", "nothing_offered"]);
    }

    [Fact]
    public void What_is_too_large_to_be_kept_is_said_and_not_cut()
    {
        Codes(Costing.Work(Example(), At(Terms(10, Amount(Costing.MaxAmount, "EUR")), "EUR", 1_000_000_000m)).Problems).ShouldBe(["too_large"]);
        Codes(Costing.Work(Basis(Item(1, 1, Costing.MaxAmount)), Terms(Costing.MaxPercent)).Problems).ShouldBe(["too_large"]);
        Codes(Costing.Work(Basis(Item(1, 0.001m, 999_999_999_999m)), Terms(0)).Problems).ShouldBe(["too_large"]);
    }

    // ---- the stamp -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_stamp_moves_with_the_comparison_and_not_with_what_a_person_sets()
    {
        var stamp = Costing.Work(Example(), Terms(10, Amount(243.00m))).Stamp;

        Costing.Work(Example(), With(Terms(12, Percent(3)), 1, 50, Amount(1))).Stamp.ShouldBe(stamp);
        Costing.Work(Example() with { IsCompleted = false }, Terms()).Stamp.ShouldBe(stamp);

        Costing.Work(Example() with { Currency = "AED" }, Terms()).Stamp.ShouldNotBe(stamp);
        foreach (var changed in new[] { Item(1, 10, 130.01m), Item(1, 11, 130.00m), Item(1, 10, 130.00m) with { SupplierId = 12 }, Item(1, 10, 130.00m, notLowest: true, reason: "Sooner"), Item(1, 10, null, ComparisonOutcome.NotQuoted) })
        {
            Costing.Work(Basis(changed, Item(2, 2, 2_200.00m), Item(3, 50, 100.00m)), Terms(10, Amount(243.00m))).Stamp.ShouldNotBe(stamp);
        }
    }
}
