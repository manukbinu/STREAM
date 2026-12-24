using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.ComparisonKit;
using static CompanyERP.Services.IntegrationTests.Support.QuotationKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The suppliers' prices for an RFQ side by side (docs/adr/0069), through real HTTP on the real databases: one comparison for an RFQ, which follows the quotations while it is a draft and keeps them as they
/// stood when it is completed; what a person decides, and what they have to look at first; and who may see and do what. A dirham is worth a quarter of a dollar here, and nobody knows what a euro is worth.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class PriceComparisonsTests(PlatformFixture platform)
{
    private const string Pdf = "application/pdf";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>An RFQ with two quotations: the first supplier is cheaper for the breather, the second for the valve, and only the second has a price for the gasket.</summary>
    private async Task<(QuotationWorld World, JsonElement Rfq, JsonElement One, JsonElement Two)> QuotedAsync()
    {
        var world = await ComparisonKit.SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var one = await QuoteAsync(world, rfq, world.One, [new(12.5m, DeliveryDays: 14), new(100m)], remarks: "Prices are EXW Hamburg");
        var two = await QuoteAsync(world, rfq, world.Two, [new(13m), new(90m), new(3m)]);
        return (world, rfq, one, two);
    }

    // ---- made and completed ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_comparison_takes_the_lowest_price_of_every_item_and_keeps_the_prices_when_it_is_completed()
    {
        var (world, rfq, one, two) = await QuotedAsync();
        var number = rfq.Text("number")!;
        var other = await ApprovedRfqAsync(world, title: "Nobody has quoted yet");

        // Only an RFQ with a price from somebody is offered.
        var options = (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}/rfq-options")).EnumerateArray().ToArray();
        options.Select(option => (option.Text("number"), option.GetProperty("suppliersWithPrices").GetInt32(), option.IsNull("comparisonId"), option.Text("customerName"))).ShouldBe([(number, 2, true, CustomerName)]);

        (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}/rfq-options?compared=true")).GetArrayLength().ShouldBe(0, "none has a comparison to filter the list by");

        // It belongs to the RFQ's branch, so the person need not have selected one.
        JsonElement made = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () =>
        {
            using var response = await world.Buyer.PostAsync(Comparisons, new { rfqId = rfq.Id() }, world.Company);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            made = await response.ReadJsonAsync();
            response.Headers.Location!.ToString().ShouldEndWith($"/price-comparisons/{made.Id()}");
        });
        entries.ShouldHaveSingleItem().Entity.ShouldBe("PriceComparison");

        (made.Text("number"), made.Text("status"), made.GetProperty("revision").GetInt32(), made.Text("rfqNumber")).ShouldBe(($"PC-{Year}-00001", "draft", 0, number));
        (made.Text("customerName"), made.Text("customerRfqNumber"), made.GetProperty("branchId").GetInt64(), made.Text("createdByName")).ShouldBe((CustomerName, CustomerRfqNumber, world.Branch, $"Test {world.Buyer.Username}"));
        var figures = Figures(made);
        (figures.Text("currency"), figures.GetProperty("decimals").GetInt32(), figures.GetProperty("rates").GetArrayLength()).ShouldBe(("USD", 2, 0));
        figures.GetProperty("suppliers").EnumerateArray().Select(column => (column.Text("code"), column.Text("name"))).ShouldBe([(world.One.Code, world.One.Name), (world.Two.Code, world.Two.Name)], ignoreOrder: true);
        (Supplier(made, world.One).GetProperty("itemsPriced").GetInt32(), Number(Supplier(made, world.One), "total")).ShouldBe((2, 525m));
        (Supplier(made, world.Two).GetProperty("itemsPriced").GetInt32(), Number(Supplier(made, world.Two), "total")).ShouldBe((3, 496m));
        (Supplier(made, world.One).Text("deliveryTerms"), Supplier(made, world.One).Text("remarks"), Supplier(made, world.Two).IsNull("remarks")).ShouldBe(("DDU", "Prices are EXW Hamburg", true), "what it was asked for, and what it says itself");

        Items(made).Select(item => (item.GetProperty("number").GetInt32(), item.Text("description"), item.GetProperty("quantity").GetDecimal(), item.Text("unitCode"), item.Text("choice"), item.Flag("isAdded")))
            .ShouldBe([(1, "BREATHER, OLTC", 10m, "EA", "lowest", false), (2, "VALVE, RELIEF, 36", 4m, "EA", "lowest", false), (3, "GASKET, FLANGE", 2m, "EA", "lowest", false)]);
        ComparisonKit.Selected(made).ShouldBe([world.One.Code, world.Two.Code, world.Two.Code]);
        var cheapest = Offer(made, 1, world.One);
        (cheapest.Flag("isLowest"), cheapest.Flag("canBeSelected"), Number(cheapest, "price"), Number(cheapest, "amount"), cheapest.GetProperty("deliveryDays").GetInt32()).ShouldBe((true, true, 12.5m, 125m, 14));
        Offer(made, 3, world.One).IsNull("unitPrice").ShouldBeTrue("it was asked for the gasket and gave no price");
        (figures.GetProperty("itemCount").GetInt32(), figures.GetProperty("offeredCount").GetInt32(), Number(figures, "selectedTotal")).ShouldBe((3, 3, 491m));
        (Codes(figures.GetProperty("problems")), Codes(figures.GetProperty("toConfirm"))).ShouldBe(([], []));

        // An RFQ has one: the next is told which, and it is no longer offered; asked for by its id it says so too.
        using (var second = await world.Buyer.PostAsync(Comparisons, new { rfqId = rfq.Id() }, world.Company, world.Branch))
        {
            var problem = await second.ProblemAsync(HttpStatusCode.Conflict, "price_comparison.already_there");
            problem.FieldErrors("rfqId").Single().ShouldContain(made.Text("number")!);
        }

        (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}/rfq-options")).GetArrayLength().ShouldBe(0);
        (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}/rfq-options?compared=true&search={number}")).EnumerateArray().Select(option => (option.Text("number"), option.Text("comparisonNumber")))
            .ShouldBe([(number, made.Text("number"))]);
        (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}/rfq-options?compared=true&search=nobody")).GetArrayLength().ShouldBe(0, "that one has no comparison");
        var asked = (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}/rfq-options?ids={rfq.Id()},{other.Id()}")).EnumerateArray().ToArray();
        (asked.Single(option => option.Id() == rfq.Id()).Text("comparisonNumber"), asked.Single(option => option.Id() == rfq.Id()).Text("comparisonStatus")).ShouldBe((made.Text("number"), "draft"));
        (asked.Single(option => option.Id() == other.Id()).GetProperty("suppliersWithPrices").GetInt32(), asked.Single(option => option.Id() == other.Id()).IsNull("comparisonId")).ShouldBe((0, true));

        // Completing keeps what stands there now.
        JsonElement completed = default;
        entries = await ActivityWatch.DuringAsync(platform, async () => completed = await OkAsync(CompletingAsync(world, made, ComparisonForm.Of(made))));
        (completed.Text("status"), completed.Text("completedByName"), completed.IsNull("completedAt")).ShouldBe(("completed", $"Test {world.Buyer.Username}", false));
        var entry = entries.ShouldHaveSingleItem();
        (entry.Type, entry.BranchId, entry.UserId, entry.Description).ShouldBe(("CompletePriceComparison", world.Branch, world.Buyer.UserId, $"Completed price comparison '{made.Text("number")}' of RFQ '{number}'"));
        Logged(entries).ShouldContain(world.Two.Code);
        foreach (var kept in (string[])["491", "12.5", "EXW Hamburg", "Hidden Supplies", .. SecretWords])
        {
            Logged(entries).ShouldNotContain(kept, Case.Insensitive);
        }

        ShouldSayTheSame(completed, made);
        ShouldSayTheSame(await ComparisonKit.ReadAsync(world, made), made);

        // The supplier has another price now, and says nothing beside it. What was decided stands on what it said then, and nobody can take the quotation away under it.
        await AnsweredAsync(world, one, 0, (1, new Answer(20m)), (2, new Answer(100m)));
        ShouldSayTheSame(await ComparisonKit.ReadAsync(world, made), made);
        using (var gone = await world.Buyer.DeleteAsync(QuotationKit.At(Quotations, one.Id()), world.Company, world.Branch))
        {
            (await gone.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.used_by_comparison")).Text("detail")!.ShouldContain(made.Text("number")!);
        }

        // It cannot be changed as it is, and cannot be completed twice.
        var form = ComparisonForm.Of(completed);
        await RefusedAsync(world.Buyer.PutAsync(ComparisonKit.At(made), form.Body(), world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.completed");
        await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(made)}/preview", form.Body(), world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.completed");
        await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(made)}/complete", new { version = completed.Version(), stamp = "x" }, world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.completed");

        // Taken back, it follows the quotations again: the other supplier is the cheapest for everything now.
        JsonElement again = default;
        entries = await ActivityWatch.DuringAsync(platform, async () => again = await ChangeAgainAsync(world, made));
        entries.ShouldHaveSingleItem().Type.ShouldBe("ReopenPriceComparison");
        (again.Text("status"), again.IsNull("completedAt")).ShouldBe(("draft", true));
        ComparisonKit.Selected(again).ShouldBe([world.Two.Code, world.Two.Code, world.Two.Code]);
        Supplier(again, world.One).IsNull("remarks").ShouldBeTrue("the supplier no longer says so");
        await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(made)}/change-again", null, world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.not_completed");
        using (var free = await world.Buyer.DeleteAsync(QuotationKit.At(Quotations, one.Id()), world.Company, world.Branch))
        {
            free.StatusCode.ShouldBe(HttpStatusCode.NoContent, await free.Content.ReadAsStringAsync(Ct));
        }

        Figures(await ComparisonKit.ReadAsync(world, made)).GetProperty("suppliers").GetArrayLength().ShouldBe(1);
        two.Id().ShouldNotBe(one.Id());

        static void ShouldSayTheSame(JsonElement shown, JsonElement before)
        {
            ComparisonKit.Selected(shown).ShouldBe(ComparisonKit.Selected(before));
            Number(Figures(shown), "selectedTotal").ShouldBe(Number(Figures(before), "selectedTotal"));
            Figures(shown).GetProperty("offeredCount").GetInt32().ShouldBe(Figures(before).GetProperty("offeredCount").GetInt32());
            foreach (var part in new[] { "suppliers", "items" })
            {
                // Compared as values: the database gives a number back with more zeros than it was made with.
                JsonElement.DeepEquals(Figures(shown).GetProperty(part), Figures(before).GetProperty(part)).ShouldBeTrue($"{part}\n{Figures(shown).GetProperty(part).GetRawText()}\nis not\n{Figures(before).GetProperty(part).GetRawText()}");
            }
        }
    }

    [Fact]
    public async Task What_a_person_selects_is_shown_without_saving_it_then_saved_and_logged_by_the_suppliers_ID_only()
    {
        var (world, _, _, _) = await QuotedAsync();
        var rfq = (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}/rfq-options")).EnumerateArray().Single();
        var made = await CompareAsync(world, rfq);

        // Another supplier than the cheapest needs a reason; the preview says so and saves nothing.
        var form = ComparisonForm.Of(made).Select(1, world.Two).Say(3, "not_quoted");
        var preview = await PreviewAsync(world, made, form);
        ComparisonKit.Selected(preview).ShouldBe([world.Two.Code, world.Two.Code, "not_quoted"]);
        (Item(preview, 1).Flag("needsReason"), Number(preview, "selectedTotal"), preview.GetProperty("offeredCount").GetInt32()).ShouldBe((true, 490m, 2));
        preview.GetProperty("problems").EnumerateArray().Single().Text("message").ShouldBe("Say why the lowest price is not selected for item 1.");
        preview.Text("stamp").ShouldBe(Figures(made).Text("stamp"), "choosing does not make the prices old");
        (await ComparisonKit.ReadAsync(world, made)).GetRawText().ShouldBe(made.GetRawText());

        form.Select(1, world.Two, "The first supplier delivers too late").Remarks = "For the shutdown in March";
        JsonElement saved = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => saved = await SaveAsync(world, made, form));
        (Item(saved, 1).Text("choice"), Item(saved, 1).Text("reason"), Item(saved, 3).Text("choice"), saved.Text("remarks")).ShouldBe(("supplier", "The first supplier delivers too late", "not_quoted", "For the shutdown in March"));
        Codes(Figures(saved).GetProperty("problems")).ShouldBeEmpty();
        saved.Version().ShouldNotBe(made.Version());
        var entry = entries.ShouldHaveSingleItem();
        entry.Description.ShouldBe($"Changed the remarks, the choice for items 1 and 3 and the reason for item 1 in price comparison '{made.Text("number")}'");
        Logged(entries).ShouldContain(world.Two.Code);

        // The suppliers' IDs are made by the test and can hold any digits, so they are taken out before the search.
        var logged = Logged([entry with { Metadata = null }]).Replace(world.Two.Code, "known", StringComparison.Ordinal);
        foreach (var kept in (string[])["too late", "shutdown", "Hidden Supplies", "490", "13"])
        {
            logged.ShouldNotContain(kept, Case.Insensitive);
        }

        // Saving what is already there writes nothing; saving over somebody else's change is refused.
        (await ActivityWatch.DuringAsync(platform, async () => (await SaveAsync(world, saved, ComparisonForm.Of(saved))).Version().ShouldBe(saved.Version()))).ShouldBeEmpty();
        await RefusedAsync(world.Buyer.PutAsync(ComparisonKit.At(made), ComparisonForm.Of(made).Body(), world.Company, world.Branch), HttpStatusCode.Conflict, "conflict.stale_record");

        // An item that is left out counts nowhere.
        var without = await PreviewAsync(world, saved, ComparisonForm.Of(saved).Say(3, "left_out"));
        (without.GetProperty("itemCount").GetInt32(), Number(Supplier(without, world.Two), "total"), Item(without, 3).Text("outcome")).ShouldBe((2, 490m, "left_out"));

        // The list says what the quotations say now.
        var row = (await QuotationKit.ReadAsync(world.Buyer, world, Comparisons)).GetProperty("items").EnumerateArray().Single();
        (row.Text("number"), row.Text("rfqNumber"), row.Text("customerName"), row.Text("status"), row.GetProperty("revision").GetInt32()).ShouldBe((made.Text("number"), rfq.Text("number"), CustomerName, "draft", 0));
        (row.GetProperty("itemCount").GetInt32(), row.GetProperty("offeredCount").GetInt32(), Number(row, "selectedTotal"), row.Text("currency")).ShouldBe((3, 2, 490m, "USD"));
    }

    // ---- completing with care ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task It_is_completed_only_with_the_prices_the_person_has_seen()
    {
        var (world, rfq, one, _) = await QuotedAsync();
        var made = await CompareAsync(world, rfq);
        var form = ComparisonForm.Of(made).Select(2, world.One, "Better quality");

        // While the window is open the first supplier becomes dearer.
        await AnsweredAsync(world, one, 0, (1, new Answer(14m)), (2, new Answer(110m)));
        await RefusedAsync(CompletingAsync(world, made, form), HttpStatusCode.Conflict, "price_comparison.prices_changed");
        var now = await ComparisonKit.ReadAsync(world, made);
        (now.Text("status"), Item(now, 2).Text("choice"), now.Version()).ShouldBe(("draft", "lowest", made.Version()), "nothing was saved");
        ComparisonKit.Selected(now)[0].ShouldBe(world.Two.Code);

        // They look again, and it is completed with what they see now.
        form.Stamp = (await PreviewAsync(world, made, form)).Text("stamp");
        var completed = await OkAsync(CompletingAsync(world, made, form));
        ComparisonKit.Selected(completed).ShouldBe([world.Two.Code, world.One.Code, world.Two.Code]);
        (Number(Offer(completed, 2, world.One), "unitPrice"), Item(completed, 2).Text("reason"), Item(completed, 2).Flag("needsReason")).ShouldBe((110m, "Better quality", true));
        Number(Figures(completed), "selectedTotal").ShouldBe(576m);
    }

    [Fact]
    public async Task What_is_missing_and_what_was_pointed_out_stand_in_the_way_until_somebody_has_dealt_with_it()
    {
        var world = await ComparisonKit.SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        await QuoteAsync(world, rfq, world.One, [new(12.5m), new(0m)], validUntil: "2026-01-31", remarks: "EXW Hamburg, packing extra");
        await QuoteAsync(world, rfq, world.Two, [new(13m)], check: false);
        var made = await CompareAsync(world, rfq);

        // A price of 0 is never taken by itself, and an item nobody quotes for is not quoted.
        ComparisonKit.Selected(made).ShouldBe([world.One.Code, "to decide", "not_quoted"]);
        Codes(Supplier(made, world.One).GetProperty("notes")).ShouldBe(["expired"]);
        Supplier(made, world.One).Text("remarks").ShouldBe("EXW Hamburg, packing extra", "it says so itself: what it was asked for is not what it quotes on");
        Codes(Supplier(made, world.Two).GetProperty("notes")).ShouldBe(["not_checked"]);
        Codes(Offer(made, 2, world.One).GetProperty("notes")).ShouldBe(["zero_price"]);
        var refused = await RefusedAsync(CompletingAsync(world, made, ComparisonForm.Of(made), acknowledged: true), HttpStatusCode.UnprocessableEntity, "price_comparison.not_ready");
        refused.Text("detail")!.ShouldStartWith("Decide on item 2: no price above 0 can be compared.");

        // Taking the price of 0 is for a person to say, and so is another supplier than the cheapest.
        var form = ComparisonForm.Of(made).Select(2, world.One).Select(1, world.Two);
        await RefusedAsync(CompletingAsync(world, made, form, acknowledged: true), HttpStatusCode.UnprocessableEntity, "price_comparison.not_ready");
        form.Select(1, world.Two, "Their price is still valid");
        var asked = await RefusedAsync(CompletingAsync(world, made, form), HttpStatusCode.Conflict, "price_comparison.needs_acknowledgement");
        asked.Text("detail")!.ShouldStartWith("4 things about the selected prices were pointed out.");
        (await ComparisonKit.ReadAsync(world, made)).Version().ShouldBe(made.Version());

        var completed = await OkAsync(CompletingAsync(world, made, form, acknowledged: true));
        Codes(Figures(completed).GetProperty("toConfirm")).ShouldBe(["expired", "zero_price", "not_checked", "nobody_quoted"], ignoreOrder: true);
        ComparisonKit.Selected(completed).ShouldBe([world.Two.Code, world.One.Code, "not_quoted"]);
        Codes(Offer(completed, 2, world.One).GetProperty("notes")).ShouldBe(["zero_price"], "what was pointed out is kept with it");
    }

    [Fact]
    public async Task A_quotation_is_never_deleted_under_a_comparison_that_is_completed_at_the_same_moment()
    {
        var world = await ComparisonKit.SetUpAsync(platform);
        var outcomes = new List<(bool Completed, bool Deleted)>();
        for (var round = 0; round < 6; round++)
        {
            var rfq = await ApprovedRfqAsync(world, title: $"Round {round.ToString(CultureInfo.InvariantCulture)}");
            var one = await QuoteAsync(world, rfq, world.One, [new(12.5m)]);
            await QuoteAsync(world, rfq, world.Two, [new(13m), new(90m)]);
            var made = await CompareAsync(world, rfq);

            var completing = CompletingAsync(world, made, ComparisonForm.Of(made), acknowledged: true);
            var deleting = world.Buyer.DeleteAsync(QuotationKit.At(Quotations, one.Id()), world.Company, world.Branch);
            using var completed = await completing;
            using var deleted = await deleting;

            // Whoever comes second is told why, in words, and nothing breaks.
            (completed.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict).ShouldBeTrue(await completed.Content.ReadAsStringAsync(Ct));
            (deleted.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Conflict).ShouldBeTrue(await deleted.Content.ReadAsStringAsync(Ct));
            outcomes.Add((completed.StatusCode == HttpStatusCode.OK, deleted.StatusCode == HttpStatusCode.NoContent));
        }

        outcomes.ShouldAllBe(outcome => outcome.Completed != outcome.Deleted, "one of the two, never both and never neither");
    }

    // ---- currencies --------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Prices_in_another_currency_are_compared_at_the_days_rate_until_somebody_types_one()
    {
        var world = await ComparisonKit.SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        await QuoteAsync(world, rfq, world.One, [new(48m, "AED"), new(100m)]);
        await QuoteAsync(world, rfq, world.Two, [new(12.5m), new(80m, "EUR"), new(3m)]);
        var made = await CompareAsync(world, rfq);

        // The dirham has a rate and the euro has none, so the euro price is shown and cannot be selected.
        var rates = Figures(made).GetProperty("rates").EnumerateArray().ToDictionary(rate => rate.Text("currency")!);
        rates.Keys.ShouldBe(["AED", "EUR"]);
        (Number(rates["AED"], "rate"), Number(rates["AED"], "todays"), rates["AED"].Flag("byHand"), rates["AED"].IsNull("asOf"), rates["EUR"].IsNull("rate")).ShouldBe((0.25m, 0.25m, false, false, true));
        ComparisonKit.Selected(made).ShouldBe([world.One.Code, world.One.Code, world.Two.Code]);
        var dirhams = Offer(made, 1, world.One);
        (Number(dirhams, "unitPrice"), dirhams.Text("currency"), Number(dirhams, "price"), Number(dirhams, "amount")).ShouldBe((48m, "AED", 12m, 120m));
        var euros = Offer(made, 2, world.Two);
        (euros.Flag("canBeSelected"), euros.IsNull("price"), Codes(euros.GetProperty("notes")).Single()).ShouldBe((false, true, "no_rate"));
        Codes(Figures(made).GetProperty("toConfirm")).ShouldBe(["not_compared"], "it could have been the lowest");
        await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(made)}/preview", ComparisonForm.Of(made).Rate("EUR", 0).Body(), world.Company, world.Branch), HttpStatusCode.BadRequest, "validation_failed", "rates[1].rate");

        // Somebody types what a euro is worth, and that the bank gives less for the dirham.
        var saved = await SaveAsync(world, made, ComparisonForm.Of(made).Rate("EUR", 1.1m).Rate("AED", 0.27m));
        ComparisonKit.Selected(saved).ShouldBe([world.Two.Code, world.Two.Code, world.Two.Code]);
        Number(Offer(saved, 2, world.Two), "amount").ShouldBe(352m);
        var typed = Figures(saved).GetProperty("rates").EnumerateArray().ToDictionary(rate => rate.Text("currency")!);
        (typed["AED"].Flag("byHand"), typed["AED"].IsNull("asOf"), Number(typed["AED"], "todays"), typed["EUR"].Flag("byHand")).ShouldBe((true, true, 0.25m, true));

        // The day's rates again: a currency the source does not know keeps what was typed.
        var todays = ComparisonForm.Of(saved);
        todays.TodaysRates = true;
        var renewed = (await PreviewAsync(world, saved, todays)).GetProperty("rates").EnumerateArray().ToDictionary(rate => rate.Text("currency")!);
        (Number(renewed["AED"], "rate"), renewed["AED"].Flag("byHand"), Number(renewed["EUR"], "rate"), renewed["EUR"].Flag("byHand")).ShouldBe((0.25m, false, 1.1m, true));

        // In another currency the rates are other ones.
        var inDirhams = await PreviewAsync(world, saved, ComparisonForm.Of(saved).In("aed"));
        (inDirhams.Text("currency"), Number(Offer(inDirhams, 1, world.Two), "price"), Number(Offer(inDirhams, 1, world.One), "price")).ShouldBe(("AED", 50m, 48m));
        inDirhams.GetProperty("rates").EnumerateArray().Select(rate => (rate.Text("currency"), Number(rate, "rate"))).ShouldBe([("EUR", null), ("USD", 4m)]);

        // Without one nothing can be compared, and that is the only thing said.
        var nothing = await PreviewAsync(world, saved, ComparisonForm.Of(saved).In(null));
        (nothing.IsNull("currency"), nothing.IsNull("selectedTotal"), Codes(nothing.GetProperty("problems")).Single()).ShouldBe((true, true, "currency"));

        // The rates it was completed at stay with it.
        var completed = await CompleteAsync(world, saved);
        var kept = Figures(completed).GetProperty("rates").EnumerateArray().ToDictionary(rate => rate.Text("currency")!);
        (Number(kept["AED"], "rate"), kept["AED"].Flag("byHand"), Number(kept["EUR"], "rate")).ShouldBe((0.27m, true, 1.1m));
    }

    // ---- quantities, units and revisions ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Another_quantity_is_pointed_out_and_a_price_for_another_unit_is_not_compared()
    {
        var (world, rfq, _, _) = await QuotedAsync();
        var made = await CompareAsync(world, rfq);

        var preview = await PreviewAsync(world, made, ComparisonForm.Of(made).Quantity(1, 25.5m).Unit(2, world.OtherUnit));
        Number(Offer(preview, 1, world.One), "amount").ShouldBe(318.75m);
        Codes(Offer(preview, 1, world.One).GetProperty("notes")).ShouldBe(["other_quantity"]);
        (Item(preview, 2).Text("unitCode"), Item(preview, 2).Text("outcome"), Offer(preview, 2, world.One).Flag("canBeSelected"), Codes(Offer(preview, 2, world.One).GetProperty("notes")).Single()).ShouldBe(("SET", null, false, "other_unit"));
        preview.Text("stamp").ShouldNotBe(Figures(made).Text("stamp"), "what is offered for it is something else");

        // The unit is in use as soon as the comparison says it, although neither the RFQ nor a quotation does.
        var saved = await SaveAsync(world, made, ComparisonForm.Of(made).Unit(2, world.OtherUnit).Say(2, "not_quoted"));
        using (var unit = await world.Creator.DeleteAsync($"/api/v1/procurement/units-of-measure/{world.OtherUnit.ToString(CultureInfo.InvariantCulture)}", world.Company, world.Branch))
        {
            unit.StatusCode.ShouldBe(HttpStatusCode.Conflict, await unit.Content.ReadAsStringAsync(Ct));
        }

        // What cannot be put in is refused with the field that is wrong, and nothing of it is kept.
        await BadAsync(ComparisonForm.Of(saved).Unit(1, 1), "price_comparison.unit_unavailable", "lines");
        await BadAsync(ComparisonForm.Of(saved).Select(1, world.One with { Id = 1 }), "price_comparison.supplier_unavailable", "lines");
        await BadAsync(ComparisonForm.Of(saved).Quantity(1, 0), "validation_failed", "lines[0].quantity");
        await BadAsync(ComparisonForm.Of(saved).Quantity(1, 1.2345m), "validation_failed", "lines[0].quantity");
        await BadAsync(ComparisonForm.Of(saved).Say(1, "cheapest"), "validation_failed", "lines[0].choice");
        await BadAsync(ComparisonForm.Of(saved).Say(1, "supplier"), "validation_failed", "lines[0].supplierId");
        await BadAsync(ComparisonForm.Of(saved).Select(1, world.One, new string('x', 501)), "validation_failed", "lines[0].reason");
        await BadAsync(ComparisonForm.Of(saved).In("dollars"), "validation_failed", "currency");
        using (var unknown = await world.Buyer.PutAsync(ComparisonKit.At(saved), new { version = saved.Version(), currency = "USD", lines = new[] { new { key = "rfq-1", quantity = 1, choice = "lowest" } } }, world.Company, world.Branch))
        {
            await unknown.ProblemAsync(HttpStatusCode.BadRequest, "price_comparison.line_not_found");
        }

        (await ComparisonKit.ReadAsync(world, saved)).GetRawText().ShouldBe(saved.GetRawText());

        async Task BadAsync(ComparisonForm form, string code, string field) =>
            await RefusedAsync(world.Buyer.PutAsync(ComparisonKit.At(saved), form.Body(), world.Company, world.Branch), HttpStatusCode.BadRequest, code, field);
    }

    [Fact]
    public async Task A_revision_brings_its_prices_and_its_items_and_an_item_that_was_saved_is_left_out_by_a_person_only()
    {
        var (world, rfq, one, _) = await QuotedAsync();
        var made = await CompareAsync(world, rfq);

        // The first supplier is asked again: 20 breathers, no valve, and spare silica gel.
        var lines = Again(VersionOf(one, 0));
        lines[0]["quantity"] = 20;
        lines.RemoveAt(1);
        lines.Add(new Dictionary<string, object?> { ["description"] = "SILICA GEL, SPARE", ["quantity"] = 5, ["unitId"] = world.Unit });
        await RevisedAsync(ReviseAsync(world, one, lines));

        // It has not answered: the original counts, and that is said.
        var waiting = await ComparisonKit.ReadAsync(world, made);
        Items(waiting).Length.ShouldBe(3);
        (Supplier(waiting, world.One).GetProperty("version").GetInt32(), Codes(Supplier(waiting, world.One).GetProperty("notes")).Single()).ShouldBe((0, "later_unanswered"));

        var revised = await QuotationAsync(world, one.Id());
        await AnsweredAsync(world, revised, 1, (4, new Answer(7m)));
        var now = await ComparisonKit.ReadAsync(world, made);
        Items(now).Select(item => (item.GetProperty("number").GetInt32(), item.Text("description"), item.Flag("isAdded"))).ShouldBe([(1, "BREATHER, OLTC", false), (2, "VALVE, RELIEF, 36", false), (3, "GASKET, FLANGE", false), (4, "SILICA GEL, SPARE", true)]);

        // No new price for the breather, so its last one is used, and that is pointed out; the valve is no longer asked for there, so there is none.
        var breather = Offer(now, 1, world.One);
        (Number(breather, "unitPrice"), breather.GetProperty("version").GetInt32(), Codes(breather.GetProperty("notes")).Single()).ShouldBe((12.5m, 0, "earlier_price"));
        Item(now, 2).GetProperty("offers").EnumerateArray().Select(offer => offer.GetProperty("supplierId").GetInt64()).ShouldBe([world.Two.Id]);
        (Number(Offer(now, 4, world.One), "amount"), Item(now, 4).GetProperty("offers").GetArrayLength()).ShouldBe((35m, 1), "the other supplier was not asked for it");

        // Whoever saves keeps the new item too, and the log says that it came.
        var entries = await ActivityWatch.DuringAsync(platform, async () => now = await SaveAsync(world, now, ComparisonForm.Of(now).Select(4, world.One)));
        entries.ShouldHaveSingleItem().Description.ShouldBe($"Changed the list of items (item 4 added) and the choice for item 4 in price comparison '{made.Text("number")}'");

        // The price turns out to be a mistake and is taken out: the revision has none, so the original counts, where the item is not. It stays until a person leaves it out: nothing that was decided goes by itself.
        await AnsweredAsync(world, await QuotationAsync(world, one.Id()), 1, (4, null));
        var after = await ComparisonKit.ReadAsync(world, made);
        (Items(after).Length, Item(after, 4).IsNull("outcome"), Codes(Figures(after).GetProperty("problems")).Single()).ShouldBe((4, true, "chosen_unavailable"));
        var completed = await CompleteAsync(world, after, ComparisonForm.Of(after).Say(4, "left_out"));
        (Figures(completed).GetProperty("itemCount").GetInt32(), Item(completed, 4).Text("outcome")).ShouldBe((3, "left_out"));
    }

    [Fact]
    public async Task A_quotation_whose_supplier_is_not_chosen_and_a_supplier_that_has_not_answered_are_named()
    {
        var world = await ComparisonKit.SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        await MailTestKit.SendThroughAMailServerAsync(platform);
        try
        {
            await SendEnquiriesAsync(world, rfq.Id(), world.One, world.Two);
        }
        finally
        {
            await MailTestKit.ClearOrganizationAsync();
        }

        await QuoteAsync(world, rfq, world.One, [new(12.5m), new(100m)]);
        var quiet = await SupplierAsync(world, "Quiet Trading LLC");
        await QuoteAsync(world, rfq, quiet, []);

        var made = await CompareAsync(world, rfq);
        Figures(made).GetProperty("withoutPrices").EnumerateArray().Select(silent => (silent.Text("name"), silent.IsNull("quotationNumber")))
            .ShouldBe([(world.Two.Name, true), (quiet.Name, false)], ignoreOrder: true, "one was asked and has not answered, the other has a quotation without a price");
        Codes(Figures(made).GetProperty("toConfirm")).ShouldBe(["nobody_quoted"], "who has not answered stops nothing");

        // A quotation that came by mail and whose supplier nobody has chosen yet.
        await AdminDb.ExecuteAsync("UPDATE administration.supplier_quotations SET supplier_id = NULL, status = 'SupplierToChoose', source = 'Mail' WHERE rfq_id = @rfq AND supplier_id = @supplier", ("rfq", rfq.Id()), ("supplier", quiet.Id));
        var now = await ComparisonKit.ReadAsync(world, made);
        Codes(Figures(now).GetProperty("toConfirm")).ShouldBe(["nobody_quoted", "supplier_to_choose"]);
        Figures(now).GetProperty("withoutPrices").EnumerateArray().Select(silent => silent.Text("name")).ShouldBe([world.Two.Name]);
    }

    // ---- who and where --------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task It_is_seen_with_its_own_right_in_the_branch_of_its_RFQ_and_by_nobody_else()
    {
        var (world, rfq, _, _) = await QuotedAsync();
        var made = await CompareAsync(world, rfq);
        var url = ComparisonKit.At(made);

        // Neither the RFQ's rights nor the quotations' show what the suppliers' prices look like beside each other.
        var reader = await PersonAsync(world, [PermissionCodes.Operations.Activity.Rfqs.Rfq.View, .. Quoting()]);
        foreach (var path in new[] { Comparisons, url, $"{Comparisons}/rfq-options", $"{url}/export?format=xlsx", $"{url}/print", $"{Comparisons}/export?format=xlsx", $"{Comparisons}/print" })
        {
            await RefusedAsync(reader.GetAsync(path, world.Company, world.Branch), HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // Somebody who may only look can look, and change nothing.
        var viewer = await PersonAsync(world, $"{ComparisonKit.Page}.view");
        var body = ComparisonForm.Of(await QuotationKit.ReadAsync(viewer, world, url)).Body();
        foreach (var refused in new[]
        {
            viewer.PostAsync(Comparisons, new { rfqId = rfq.Id() }, world.Company, world.Branch),
            viewer.PutAsync(url, body, world.Company, world.Branch),
            viewer.PostAsync($"{url}/preview", body, world.Company, world.Branch),
            viewer.PostAsync($"{url}/complete", body, world.Company, world.Branch),
            viewer.PostAsync($"{url}/change-again", null, world.Company, world.Branch),
            viewer.DeleteAsync(url, world.Company, world.Branch),
            viewer.PostAsync($"{url}/restore", null, world.Company, world.Branch),
            viewer.GetAsync($"{url}/export?format=xlsx", world.Company, world.Branch),
            viewer.GetAsync($"{url}/print", world.Company, world.Branch),
        })
        {
            await RefusedAsync(refused, HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // Somebody who works in another branch of the same company does not know it is there, and cannot compare the RFQ's prices either.
        var elsewhere = await AdminPerson.CreateAsync(platform, Comparing());
        elsewhere.UseCompany(world.Company, allBranches: false);
        elsewhere.AddBranch(world.Company, world.OtherBranch);
        foreach (var refused in new[]
        {
            elsewhere.GetAsync(url, world.Company, world.OtherBranch),
            elsewhere.GetAsync($"{url}/export?format=pdf", world.Company),
            elsewhere.PostAsync($"{url}/preview", body, world.Company, world.OtherBranch),
            elsewhere.PutAsync(url, body, world.Company, world.OtherBranch),
            elsewhere.PostAsync($"{url}/complete", body, world.Company, world.OtherBranch),
            elsewhere.PostAsync($"{url}/change-again", null, world.Company, world.OtherBranch),
            elsewhere.DeleteAsync(url, world.Company, world.OtherBranch),
        })
        {
            await RefusedAsync(refused, HttpStatusCode.NotFound, "price_comparison.not_found");
        }

        await RefusedAsync(elsewhere.PostAsync(Comparisons, new { rfqId = rfq.Id() }, world.Company, world.OtherBranch), HttpStatusCode.BadRequest, "price_comparison.rfq_unavailable", "rfqId");
        using (var none = await elsewhere.GetAsync(Comparisons, world.Company))
        {
            (await none.ReadJsonAsync()).GetProperty("totalCount").GetInt32().ShouldBe(0);
        }

        using (var mine = await world.Buyer.GetAsync(Comparisons, world.Company))
        {
            (await mine.ReadJsonAsync()).GetProperty("totalCount").GetInt32().ShouldBe(1);
        }

        // And nowhere is anything said of how to reach a supplier.
        foreach (var path in new[] { url, Comparisons, $"{Comparisons}/rfq-options?ids={rfq.Id()}" })
        {
            var text = (await QuotationKit.ReadAsync(world.Buyer, world, path)).GetRawText();
            foreach (var secret in SecretWords)
            {
                text.ShouldNotContain(secret, Case.Insensitive);
            }
        }
    }

    [Fact]
    public async Task Only_an_RFQ_that_is_approved_and_has_a_price_is_compared()
    {
        var world = await ComparisonKit.SetUpAsync(platform);
        var draft = await DraftRfqAsync(world);
        var rfq = await ApprovedRfqAsync(world);

        await RefusedAsync(world.Buyer.PostAsync(Comparisons, new { rfqId = draft.Id() }, world.Company, world.Branch), HttpStatusCode.BadRequest, "price_comparison.rfq_unavailable", "rfqId");
        await RefusedAsync(world.Buyer.PostAsync(Comparisons, new { }, world.Company, world.Branch), HttpStatusCode.BadRequest, "validation_failed", "rfqId");
        await RefusedAsync(world.Buyer.PostAsync(Comparisons, new { rfqId = rfq.Id() }, world.Company, world.Branch), HttpStatusCode.BadRequest, "price_comparison.no_prices", "rfqId");
        await QuoteAsync(world, rfq, world.One, []);
        await RefusedAsync(world.Buyer.PostAsync(Comparisons, new { rfqId = rfq.Id() }, world.Company, world.Branch), HttpStatusCode.BadRequest, "price_comparison.no_prices", "rfqId");

        // None of the refusals used a number up.
        await QuoteAsync(world, rfq, world.Two, [new(1m)]);
        (await CompareAsync(world, rfq)).Text("number").ShouldBe($"PC-{Year}-00001");
    }

    [Fact]
    public async Task A_deleted_comparison_leaves_the_RFQ_free_for_another_and_comes_back_only_while_there_is_none()
    {
        var (world, rfq, one, _) = await QuotedAsync();
        var first = await CompleteAsync(world, await CompareAsync(world, rfq));
        var url = ComparisonKit.At(first);

        var entries = await ActivityWatch.DuringAsync(platform, async () => await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch)));
        entries.ShouldHaveSingleItem().Type.ShouldBe("Delete");
        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));
        await RefusedAsync(world.Buyer.GetAsync(url, world.Company, world.Branch), HttpStatusCode.NotFound, "price_comparison.not_found");

        // It is still there to be looked at among the deleted, as it was; and it holds no quotation back any more.
        var deleted = await QuotationKit.ReadAsync(world.Buyer, world, $"{url}?includeDeleted=true");
        (deleted.Flag("isDeleted"), deleted.Text("status"), Number(Figures(deleted), "selectedTotal")).ShouldBe((true, "completed", 491m));
        (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}?status=deleted")).GetProperty("items").EnumerateArray().Single().Text("number").ShouldBe(first.Text("number"));
        (await QuotationKit.ReadAsync(world.Buyer, world, Comparisons)).GetProperty("totalCount").GetInt32().ShouldBe(0);

        var restored = await OkAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch));
        (restored.Flag("isDeleted"), restored.Text("status")).ShouldBe((false, "completed"));
        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));
        await GoneAsync(world.Buyer.DeleteAsync(QuotationKit.At(Quotations, one.Id()), world.Company, world.Branch));

        // A quotation it was completed with has gone meanwhile. It comes back with what it kept all the same, and is without that supplier only once it is worked on again.
        var without = await OkAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch));
        (without.Text("status"), Number(Figures(without), "selectedTotal"), Number(Offer(without, 1, world.One), "unitPrice")).ShouldBe(("completed", 491m, 12.5m));
        ComparisonKit.Selected(await ChangeAgainAsync(world, first)).ShouldBe([world.Two.Code, world.Two.Code, world.Two.Code]);
        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));

        // A number is never given twice.
        var second = await CompareAsync(world, rfq);
        second.Text("number").ShouldBe($"PC-{Year}-00002");
        var problem = await RefusedAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.already_there");
        problem.FieldErrors("rfqId").Single().ShouldBe($"{rfq.Text("number")} already has price comparison {second.Text("number")}. Open that one.");

        static async Task GoneAsync(Task<HttpResponseMessage> deleting)
        {
            using var response = await deleting;
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
        }
    }

    // ---- the list and the documents --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_searched_and_filtered_and_comes_out_as_it_is_shown()
    {
        var (world, rfq, _, _) = await QuotedAsync();
        var other = await ApprovedRfqAsync(world, title: "Switchgear for the north");
        await QuoteAsync(world, other, world.One, [new(48m, "AED"), new(1000m)]);
        var first = await CompleteAsync(world, await CompareAsync(world, rfq));
        var second = await CompareAsync(world, other);

        await ShownAsync(string.Empty, first, second);
        await ShownAsync("?sortBy=createdAt&sortDirection=desc", second, first);
        await ShownAsync("?status=draft", second);
        await ShownAsync("?status=completed", first);
        await ShownAsync("?search=switchgear", second);
        await ShownAsync($"?search={rfq.Text("number")}", first);
        await ShownAsync($"?search={CustomerRfqNumber}&sortBy=number&sortDirection=asc", first, second);
        await ShownAsync("?search=gulf%20gas&sortBy=rfq&sortDirection=desc", second, first);
        await ShownAsync($"?rfqId={other.Id()}", second);
        await ShownAsync($"?customerId={world.Customer}&sortBy=status", first, second);
        await ShownAsync("?customerId=1");
        await RefusedAsync(world.Buyer.GetAsync($"{Comparisons}?status=approved", world.Company, world.Branch), HttpStatusCode.BadRequest, "validation_failed");

        var (_, sheet) = await FileAsync(world, $"{Comparisons}/export?format=xlsx&sortBy=number&sortDirection=asc", Xlsx);
        var header = sheet.Sheets[0].Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == "Comparison");
        sheet.Sheets[0].Rows[header + 1].Select(cell => cell.Text).Take(12).ShouldBe(
        [
            first.Text("number"), "Original", rfq.Text("number"), "Transformers", $"{first.Text("customerCode")} · {CustomerName}", "3 of 3", "491", "USD", "Completed", $"Test {world.Buyer.Username}",
            sheet.Sheets[0].Rows[header + 1][10].Text, first.Text("branchName"),
        ]);
        sheet.Sheets[0].Rows[header + 2].Select(cell => cell.Text).Skip(5).Take(4).ShouldBe(["2 of 3", "4120", "USD", "Draft"]);

        async Task ShownAsync(string query, params JsonElement[] comparisons) =>
            (await QuotationKit.ReadAsync(world.Buyer, world, $"{Comparisons}{query}")).GetProperty("items").EnumerateArray().Select(row => row.Text("number")).ShouldBe(comparisons.Select(comparison => comparison.Text("number")), query);
    }

    [Fact]
    public async Task One_comparison_is_printed_and_exported_with_every_suppliers_price()
    {
        var world = await ComparisonKit.SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        await QuoteAsync(world, rfq, world.One, [new(48m, "AED", DeliveryDays: 14), new(100m)], validUntil: "2027-03-31", remarks: "Prices are EXW Hamburg");
        await QuoteAsync(world, rfq, world.Two, [new(12.5m), new(8000m, "JPY"), new(0.0135m)]);
        var draft = await CompareAsync(world, rfq);
        var made = await SaveAsync(world, draft, ComparisonForm.Of(draft).Select(1, world.Two, "Shorter delivery"));
        var url = ComparisonKit.At(made);

        // Excel: numbers as numbers, what a supplier quoted in another currency beside them.
        var (name, book) = await FileAsync(world, $"{url}/export?format=xlsx", Xlsx);
        name.ShouldBe($"{made.Text("number")}.xlsx");
        var sheet = book.Sheets[0];
        var header = sheet.Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == "#");
        var headings = sheet.Rows[header].Select(cell => cell.Text).ToList();
        headings.ShouldBe(
        [
            "#", "Customer ref.", "Customer material no.", "Item ID", "Description", "Specification", "Manufacturer", "Part number", "Quantity", "Unit", .. SupplierColumns(), "Lowest price from", "Selected",
            "Unit price", "Amount", "Reason", "Delivery days",
        ]);
        SourceCell At(int row, string heading) => sheet.Cell(header + row, headings.IndexOf(heading));
        (At(1, world.One.Code).Number, At(1, $"{world.One.Code} quoted").Text, At(1, world.Two.Code).Number, At(1, "Lowest price from").Text).ShouldBe((12m, "AED 48.00", 12.5m, world.One.Code));
        (At(1, "Selected").Text, At(1, "Unit price").Number, At(1, "Amount").Number, At(1, "Reason").Text).ShouldBe((world.Two.Code, 12.5m, 125m, "Shorter delivery"));
        (At(2, world.Two.Code).Text, At(2, $"{world.Two.Code} quoted").Text, At(2, "Selected").Text).ShouldBe(("not compared", "JPY 8,000", world.One.Code));
        (At(3, world.One.Code).Text, At(3, world.Two.Code).Number, At(3, "Amount").Number).ShouldBe(("not quoted", 0.0135m, 0.03m));
        (At(4, "Description").Text, At(4, world.One.Code).Text, At(4, "Selected").Text).ShouldBe(("Items priced", "2 of 3", "3 of 3"));
        (At(5, "Description").Text, At(5, world.One.Code).Number, At(5, world.Two.Code).Number, At(5, "Amount").Number).ShouldBe(("Total USD", 520m, 125.03m, 525.03m));
        var facts = string.Join('\n', sheet.Rows.Take(header).SelectMany(row => row.Select(cell => cell.Text)));
        foreach (var said in new[]
        {
            $"{made.Text("number")}, Original", "Draft", $"{rfq.Text("number")}, Transformers", CustomerRfqNumber, "1 AED = 0.25 USD, rate of 14 Nov 2023", $"{world.One.Code} · {world.One.Name}: quotation SQ-{Year}-00001, Original, valid until 31 Mar 2027",
            "delivery terms asked for: DDU", $"Remarks of {world.One.Code}", "Prices are EXW Hamburg", $"The price of supplier {world.Two.Code} for item 2 is not compared.", "For internal use.", "A draft: it shows what the suppliers quote now.",
        })
        {
            facts.ShouldContain(said);
        }

        // PDF: in one cell what the window says there, and the lowest with a star.
        var (_, page) = await FileAsync(world, $"{url}/export?format=pdf", Pdf);
        var words = string.Join('\n', page.Pages.SelectMany(part => part.Lines));
        foreach (var said in new[] { "12.00 *", "(AED 48.00)", "JPY 8,000", "not compared", "not quoted", "0.0135 *", "Items priced", "Total USD", "525.03", "* The lowest price for the item." })
        {
            words.ShouldContain(said);
        }

        using (var print = await world.Buyer.GetAsync($"{url}/print", world.Company, world.Branch))
        {
            (print.StatusCode, print.Content.Headers.ContentType?.MediaType, print.Content.Headers.ContentDisposition?.DispositionType).ShouldBe((HttpStatusCode.OK, Pdf, null), "it is shown, not saved");
        }

        foreach (var secret in SecretWords)
        {
            words.ShouldNotContain(secret, Case.Insensitive);
            facts.ShouldNotContain(secret, Case.Insensitive);
        }

        await RefusedAsync(world.Buyer.GetAsync($"{url}/export?format=docx", world.Company, world.Branch), HttpStatusCode.BadRequest, "export.unknown_format", "format");

        // Nine suppliers do not fit beside each other on a page; an Excel file takes them.
        for (var more = 3; more <= 9; more++)
        {
            await QuoteAsync(world, rfq, await SupplierAsync(world, $"Supplier number {more.ToString(CultureInfo.InvariantCulture)}"), [new(100m + more)]);
        }

        (await RefusedAsync(world.Buyer.GetAsync($"{url}/export?format=pdf", world.Company, world.Branch), HttpStatusCode.UnprocessableEntity, "price_comparison.too_many_suppliers")).Text("detail")!.ShouldContain("9 suppliers");
        (await FileAsync(world, $"{url}/export?format=xlsx", Xlsx)).Document.Sheets[0].Rows[header].Count.ShouldBe(16 + 9 + 2);

        // The columns stand in the order of the suppliers' IDs, and those IDs are made by the test.
        string[] SupplierColumns() => [.. new[] { world.One.Code, world.Two.Code }.Order(StringComparer.OrdinalIgnoreCase).SelectMany(code => new[] { code, $"{code} quoted" })];
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------------

    private static async Task<JsonElement> RefusedAsync(Task<HttpResponseMessage> asking, HttpStatusCode status, string code, params string[] fields)
    {
        using var response = await asking;
        var problem = await response.ProblemAsync(status, code);
        if (fields.Length > 0)
        {
            problem.FieldsOf().ShouldBe(fields, ignoreOrder: true);
        }

        return problem;
    }

    private static async Task<QuotationSupplier> SupplierAsync(QuotationWorld world, string name)
    {
        using var response = await world.Creator.PostAsync(Suppliers, new { code = AdminNames.Code("SUP"), name, activeFrom = "2026-01-01" }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var made = await response.ReadJsonAsync();
        return new QuotationSupplier(made.Id(), made.Text("code")!, name, string.Empty);
    }

    private static async Task<(string? Name, SourceDocument Document)> FileAsync(QuotationWorld world, string url, string type)
    {
        using var response = await world.Buyer.GetAsync(url, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        response.Content.Headers.ContentType?.MediaType.ShouldBe(type);
        response.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        return (response.Content.Headers.ContentDisposition?.FileName?.Trim('"'), await LoadAsync(type == Pdf ? "x.pdf" : "x.xlsx", type, await response.Content.ReadAsByteArrayAsync(Ct)));
    }
}
