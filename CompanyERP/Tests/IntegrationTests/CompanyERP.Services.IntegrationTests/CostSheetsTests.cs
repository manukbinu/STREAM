using System.Text.Json;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.ComparisonKit;
using static CompanyERP.Services.IntegrationTests.Support.CostSheetKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What the customer is asked for the items of an RFQ (docs/adr/0070), through real HTTP on the real databases: the selected suppliers' prices, the charges and the profit, worked out by the server; the people
/// who approve it; how it holds its price comparison, and who may see and do what. A dirham is worth a quarter of a dollar here, and nobody knows what a euro is worth.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class CostSheetsTests(PlatformFixture platform)
{
    private const string Pdf = "application/pdf";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>What the example comes to, in the words of an amount: none of it may stand anywhere but in the cost sheet itself.</summary>
    private static readonly string[] Amounts = ["2430", "2,430", "243", "267.3", "2940.3", "2,940.30", "15.73", "1331", "1,331", "2.42"];

    // ---- made, worked out and approved -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_example_comes_out_to_the_cent_is_approved_and_stays_as_it_was()
    {
        var world = await CostSheetKit.SetUpAsync(platform);
        var (rfq, comparison) = await ComparedAsync(world);
        var number = rfq.Text("number")!;

        // Only an RFQ whose comparison is completed is offered; and none has a cost sheet to filter the list by.
        var options = (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}/rfq-options")).EnumerateArray().ToArray();
        options.Select(option => (option.Text("number"), option.IsNull("costSheetId"), option.Text("customerName"))).ShouldBe([(number, true, QuotationKit.CustomerName)]);
        (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}/rfq-options?costed=true")).GetArrayLength().ShouldBe(0);

        // It belongs to the RFQ's branch, so the person need not have selected one.
        JsonElement made = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () =>
        {
            using var response = await world.Buyer.PostAsync(Sheets, new { rfqId = rfq.Id() }, world.Company);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            made = await response.ReadJsonAsync();
            response.Headers.Location!.ToString().ShouldEndWith($"/cost-sheets/{made.Id()}");
        });
        var first = entries.ShouldHaveSingleItem();
        (first.Type, first.Module, first.Section, first.Entity, first.RecordId).ShouldBe(("Create", "Operations", "Activity", "CostSheet", ActivityWatch.Id(made.Id())));

        (made.Text("number"), made.Text("status"), made.GetProperty("revision").GetInt32(), made.Text("rfqNumber"), made.Text("comparisonNumber")).ShouldBe(($"CS-{Year}-00001", "draft", 0, number, comparison.Text("number")));
        (made.Text("customerName"), made.Text("customerRfqNumber"), made.GetProperty("branchId").GetInt64(), made.Flag("isChangeable"), made.Flag("canApprove")).ShouldBe((QuotationKit.CustomerName, QuotationKit.CustomerRfqNumber, world.Branch, true, false));

        // The costs are the selected suppliers' prices. Nobody has entered a profit, so what the customer is asked cannot be said yet, and is not.
        Totals(made).ShouldBe((2430m, 0m, null, null));
        Items(made).Select(item => (item.Text("supplierCode"), Number(item, "unitCost"), Number(item, "cost"), item.IsNull("unitPrice"))).ShouldBe([(world.One.Code, 13m, 130m, true), (world.Two.Code, 1100m, 2200m, true), (world.Two.Code, 2m, 100m, true)]);
        Codes(Figures(made).GetProperty("problems")).ShouldBe(["profit"]);

        // What a person types is worked out without being saved.
        var form = CostSheetForm.Of(made).At(10).With(new Charge(world.Shipping, 243m, "USD", "Sea freight"));
        var preview = await OkAsync(PreviewingAsync(world, made, form));
        Rows(preview).ShouldBe([(130m, 13m, 14.30m, 15.73m, 157.30m), (2200m, 220m, 242m, 1331m, 2662m), (100m, 10m, 11m, 2.42m, 121m)]);
        Totals(preview).ShouldBe((2430m, 243m, 267.30m, 2940.30m));
        Codes(Figures(preview).GetProperty("problems")).ShouldBeEmpty();
        (await SheetAsync(world, made)).GetRawText().ShouldBe(made.GetRawText());

        // Saved, the log says which parts were changed and nothing of what they are.
        JsonElement saved = default;
        entries = await ActivityWatch.DuringAsync(platform, async () => saved = await OkAsync(SavingAsync(world, made, form)));
        var change = entries.ShouldHaveSingleItem();
        change.Description.ShouldBe($"Changed the profit percentage and the charges for the whole RFQ in cost sheet '{made.Text("number")}'");
        JsonElement.DeepEquals(Figures(saved), preview).ShouldBeTrue("what is saved is what was shown");
        var charge = Figures(saved).GetProperty("charges").EnumerateArray().Single();
        (charge.Text("chargeTypeName"), charge.Text("description"), charge.Text("basis"), Number(charge, "value"), charge.Text("currency"), Number(charge, "amount")).ShouldBe(("Shipping", "Sea freight", "amount", 243m, "USD", 243m));

        // Saving the same again changes nothing, not even its version.
        (await OkAsync(SavingAsync(world, saved, CostSheetForm.Of(saved)))).Version().ShouldBe(saved.Version());

        JsonElement submitted = default;
        entries = await ActivityWatch.DuringAsync(platform, async () => submitted = await OkAsync(SubmittingAsync(world, saved, CostSheetForm.Of(saved))));
        entries.ShouldHaveSingleItem().Description.ShouldBe($"Submitted cost sheet '{made.Text("number")}' of RFQ '{number}' for approval");
        (submitted.Text("status"), submitted.Flag("isChangeable"), submitted.Text("approverRoleName"), submitted.Text("submittedByName")).ShouldBe(("submitted", false, world.RoleName, $"Test {world.Buyer.Username}"));
        Rows(submitted).ShouldBe(Rows(preview));
        Totals(submitted).ShouldBe(Totals(preview));

        JsonElement approved = default;
        entries = await ActivityWatch.DuringAsync(platform, async () => approved = await OkAsync(ApprovingAsync(world, submitted)));
        entries.ShouldHaveSingleItem().Type.ShouldBe("ApproveCostSheet");
        (approved.Text("status"), approved.Text("approvedByName"), approved.Flag("isChangeable"), approved.Flag("canApprove")).ShouldBe(("approved", $"Test {world.Manager.Username}", false, false));

        // Whatever is called differently afterwards, it says what was approved.
        var shipping = await QuotationKit.ReadAsync(await TypeKeeperAsync(world), world.Quoted, QuotationKit.At(ChargeTypes, world.Shipping));
        await OkAsync((await TypeKeeperAsync(world)).PutAsync(QuotationKit.At(ChargeTypes, world.Shipping), new { code = "SHIP", name = "Freight", isActive = false, version = shipping.Version() }, world.Company, world.Branch));
        Figures(await SheetAsync(world, made)).GetRawText().ShouldBe(Figures(approved).GetRawText());

        // The three stand in a row, for whoever may see each of them.
        approved.GetProperty("chain").EnumerateArray().Select(step => (step.Text("kind"), step.Text("number"), step.Text("status")))
            .ShouldBe([("cost_sheet", made.Text("number"), "approved")], "the manager may see nothing else of it");
        (await SheetAsync(world, made)).GetProperty("chain").EnumerateArray().Select(step => (step.Text("kind"), step.Text("number"), step.Text("status")))
            .ShouldBe([("rfq", number, "approved"), ("price_comparison", comparison.Text("number"), "completed"), ("cost_sheet", made.Text("number"), "approved")]);
    }

    [Fact]
    public async Task An_RFQ_has_one_and_only_one_whose_prices_are_compared_gets_it()
    {
        var world = await CostSheetKit.SetUpAsync(platform);
        var plain = await QuotationKit.ApprovedRfqAsync(world.Quoted, title: "Nobody has compared yet");
        await RefusedAsync(world.Buyer.PostAsync(Sheets, new { rfqId = plain.Id() }, world.Company, world.Branch), HttpStatusCode.BadRequest, "cost_sheet.rfq_unavailable", "rfqId");
        await RefusedAsync(world.Buyer.PostAsync(Sheets, new { }, world.Company, world.Branch), HttpStatusCode.BadRequest, "validation_failed", "rfqId");

        await QuoteAsync(world.Quoted, plain, world.One, [new(1m), new(2m), new(3m)]);
        var open = await CompareAsync(world.Quoted, plain);
        var problem = await RefusedAsync(world.Buyer.PostAsync(Sheets, new { rfqId = plain.Id() }, world.Company, world.Branch), HttpStatusCode.BadRequest, "cost_sheet.comparison_open", "rfqId");
        problem.FieldErrors("rfqId").Single().ShouldBe($"Complete price comparison {open.Text("number")} first: its prices are the costs of the cost sheet.");

        // Two people ask for it at the same moment: one makes it, and the other is told which one there is, so that it can be opened. None of the refusals used a number up.
        await CompleteAsync(world.Quoted, open);
        var answers = (await Task.WhenAll(
            world.Buyer.PostAsync(Sheets, new { rfqId = plain.Id() }, world.Company, world.Branch),
            world.Buyer.PostAsync(Sheets, new { rfqId = plain.Id() }, world.Company, world.Branch))).OrderBy(answer => answer.StatusCode).ToArray();
        using var made = answers[0];
        made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
        var sheet = await made.ReadJsonAsync();
        sheet.Text("number").ShouldBe($"CS-{Year}-00001");
        problem = await RefusedAsync(Task.FromResult(answers[1]), HttpStatusCode.Conflict, "cost_sheet.already_there", "rfqId");
        problem.FieldErrors("rfqId").Single().ShouldBe($"{plain.Text("number")} already has cost sheet {sheet.Text("number")}. Open that one.");

        // Asked for by its id, the box says which one it has.
        var option = (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}/rfq-options?ids={plain.Id()}")).EnumerateArray().Single();
        (option.Text("costSheetNumber"), option.Text("costSheetStatus")).ShouldBe((sheet.Text("number"), "draft"));
        (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}/rfq-options?costed=true")).EnumerateArray().Single().Id().ShouldBe(plain.Id());
    }

    // ---- charges, rates and profit -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Charges_come_in_other_currencies_and_items_have_charges_and_a_profit_of_their_own()
    {
        var (world, _, _, made) = await CostedAsync(platform);

        // 5% customs duty of 2,430.00 and 40 dirham of handling (10.00) for all; an inspection of 20.00 and no profit for the valves.
        var saved = await OkAsync(SavingAsync(world, made, CostSheetForm.Of(made).At(10).With(new Charge(world.Duty, 5m, null), new Charge(world.Types["HAND"], 40m, "AED")).For(2, 0, new Charge(world.Types["OTHER"], 20m, "USD", "Inspection"))));
        var figures = Figures(saved);
        figures.GetProperty("charges").EnumerateArray().Select(charge => (charge.Text("basis"), Number(charge, "value"), Number(charge, "amount"))).ShouldBe([("percentage", 5m, 121.50m), ("amount", 40m, 10m)]);
        var rate = figures.GetProperty("rates").EnumerateArray().Single();
        (rate.Text("currency"), Number(rate, "rate"), rate.Flag("byHand"), rate.Text("asOf")![..10]).ShouldBe(("AED", 0.25m, false, "2023-11-14"));

        // 131.50 shared by 130 : 2200 : 100 is 7.03, 119.05 and 5.41, and the cent that is over is the valves'.
        var valves = Item(saved, 2);
        (Number(valves, "ownChargesTotal"), Number(valves, "sharedCharges"), Number(valves, "charges"), Number(valves, "ownProfitPercent"), Number(valves, "profit")).ShouldBe((20m, 119.06m, 139.06m, 0m, 0m));
        Items(saved).Sum(item => item.GetProperty("sharedCharges").GetDecimal()).ShouldBe(131.50m);
        (Number(valves, "unitPrice"), Number(valves, "amount")).ShouldBe((1169.53m, 2339.06m));
        var (cost, charges, profit, total) = Totals(saved);
        (cost + charges + profit).ShouldBe(total);
        Items(saved).Sum(item => item.GetProperty("amount").GetDecimal()).ShouldBe(total!.Value);

        // Nobody knows what a euro is worth: until somebody says it, no charge and no price is shown as if it were all of it.
        var euro = await OkAsync(PreviewingAsync(world, saved, CostSheetForm.Of(saved).With(new Charge(world.Shipping, 100m, "EUR"))));
        Totals(euro).ShouldBe((2430m, null, null, null));
        euro.GetProperty("problems").EnumerateArray().Single().Text("message").ShouldBe("Enter the exchange rate for EUR.");
        await RefusedAsync(SubmittingAsync(world, saved, CostSheetForm.Of(saved).With(new Charge(world.Shipping, 100m, "EUR"))), HttpStatusCode.UnprocessableEntity, "cost_sheet.not_ready");

        // Typed, the rate is marked as such and stays, until the day's rates are asked for.
        JsonElement typed = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () =>
            typed = await OkAsync(SavingAsync(world, saved, CostSheetForm.Of(saved).With(new Charge(world.Shipping, 100m, "EUR"), new Charge(world.Shipping, 40m, "AED")).Rate("EUR", 1.08m).Rate("AED", 0.3m))));
        entries.ShouldHaveSingleItem().Description.ShouldBe($"Changed the exchange rates and the charges for the whole RFQ in cost sheet '{made.Text("number")}'");
        Figures(typed).GetProperty("rates").EnumerateArray().Select(one => (one.Text("currency"), Number(one, "rate"), one.Flag("byHand"))).ShouldBe([("AED", 0.3m, true), ("EUR", 1.08m, true)]);
        Figures(typed).GetProperty("charges").EnumerateArray().Select(one => Number(one, "amount")).ShouldBe([108m, 12m]);
        var renewed = CostSheetForm.Of(typed);
        renewed.TodaysRates = true;
        Figures(await OkAsync(PreviewingAsync(world, typed, renewed))).GetProperty("rates").EnumerateArray().Select(one => (one.Text("currency"), Number(one, "rate"), one.Flag("byHand")))
            .ShouldBe([("AED", 0.25m, false), ("EUR", 1.08m, true)], "the day's where there is one; nobody knows the euro's, so it stays");
    }

    [Fact]
    public async Task What_cannot_be_put_in_is_refused_with_the_box_that_is_wrong()
    {
        var (world, _, _, made) = await CostedAsync(platform);
        CostSheetForm Form() => CostSheetForm.Of(made).At(10);

        await BadAsync(Form().At(-1), "validation_failed", "profitPercent");
        await BadAsync(Form().At(1000.5m), "validation_failed", "profitPercent");
        await BadAsync(Form().At(1.2345m), "validation_failed", "profitPercent");
        await BadAsync(Form().With(new Charge(0, 1m)), "validation_failed", "charges[0].chargeTypeId");
        await BadAsync(Form().With(new Charge(world.Shipping, 1m), new Charge(world.Shipping, -1m)), "validation_failed", "charges[1].value");
        await BadAsync(Form().With(new Charge(world.Shipping, 1.234m)), "validation_failed", "charges[0].value");
        await BadAsync(Form().With(new Charge(world.Shipping, 1.5m, "JPY")), "validation_failed", "charges[0].value");
        await BadAsync(Form().With(new Charge(world.Shipping, 1m, "dollars")), "validation_failed", "charges[0].currency");
        await BadAsync(Form().With(new Charge(world.Duty, 1001m, null)), "validation_failed", "charges[0].value");
        await BadAsync(Form().With(new Charge(world.Shipping, 1m, "USD", new string('x', 201))), "validation_failed", "charges[0].description");
        await BadAsync(Form().For(2, -5), "validation_failed", "items[1].profitPercent");
        await BadAsync(Form().For(1, null, new Charge(world.Shipping, -1m)), "validation_failed", "items[0].charges[0].value");
        await BadAsync(Form().Rate("EUR", 0), "validation_failed", "rates[0].rate");
        await BadAsync(Form().With(new Charge(1, 1m)), "cost_sheet.charge_type_unavailable", "charges");
        await BadAsync(Form().For(3, null, new Charge(1, 1m)), "cost_sheet.charge_type_unavailable", "items");
        using (var unknown = await world.Buyer.PutAsync(CostSheetKit.At(made), new { version = made.Version(), items = new[] { new { key = "rfq-1", profitPercent = 5 } } }, world.Company, world.Branch))
        {
            await unknown.ProblemAsync(HttpStatusCode.BadRequest, "cost_sheet.item_not_found");
        }

        (await SheetAsync(world, made)).GetRawText().ShouldBe(made.GetRawText(), "nothing of it was kept");

        async Task BadAsync(CostSheetForm form, string code, string field)
        {
            await RefusedAsync(SavingAsync(world, made, form), HttpStatusCode.BadRequest, code, field);
            await RefusedAsync(PreviewingAsync(world, made, form), HttpStatusCode.BadRequest, code, field);
        }
    }

    [Fact]
    public async Task A_charge_type_that_is_used_cannot_be_deleted_and_one_that_is_switched_off_stays_where_it_is()
    {
        var (world, _, _, made) = await CostedAsync(platform);
        world.Types.Keys.ShouldBe(["SHIP", "HAND", "DUTY", "INS", "BANK", "OTHER"], ignoreOrder: true, "a company starts with these");
        var keeper = await TypeKeeperAsync(world);
        var url = QuotationKit.At(ChargeTypes, world.Shipping);
        var saved = await OkAsync(SavingAsync(world, made, CostSheetForm.Of(made).At(10).With(new Charge(world.Shipping, 50m))));

        using (var refused = await keeper.DeleteAsync(url, world.Company, world.Branch))
        {
            await refused.ProblemAsync(HttpStatusCode.Conflict, "charge_type.in_use");
        }

        // Switched off, it is offered no more, and what has it keeps it; taken away there, it does not come back.
        await OkAsync(keeper.PostAsync($"{url}/deactivate", null, world.Company, world.Branch));
        saved = await OkAsync(SavingAsync(world, saved, CostSheetForm.Of(saved).At(12)));
        var without = await OkAsync(SavingAsync(world, saved, CostSheetForm.Of(saved).With()));
        await RefusedAsync(SavingAsync(world, without, CostSheetForm.Of(without).With(new Charge(world.Shipping, 50m))), HttpStatusCode.BadRequest, "cost_sheet.charge_type_unavailable", "charges");
        using var gone = await keeper.DeleteAsync(url, world.Company, world.Branch);
        gone.StatusCode.ShouldBe(HttpStatusCode.NoContent, await gone.Content.ReadAsStringAsync(Ct));
    }

    // ---- approval ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Nobody_is_asked_to_approve_until_the_company_has_said_who_and_only_they_decide()
    {
        var world = await CostSheetKit.SetUpAsync(platform, approver: false);
        var (rfq, _) = await ComparedAsync(world);
        var made = await CostAsync(world, rfq);
        var form = CostSheetForm.Of(made).At(10);

        (await RefusedAsync(SubmittingAsync(world, made, form), HttpStatusCode.UnprocessableEntity, "cost_sheet.no_approver")).Text("detail")!.ShouldContain("Operations, RFQ Settings");
        await ChooseApproverAsync(world, world.Role);

        // The profit is asked for only now; and 0 is an answer.
        await RefusedAsync(SubmittingAsync(world, made, form.At(null)), HttpStatusCode.UnprocessableEntity, "cost_sheet.not_ready");
        var submitted = await SubmitAsync(world, made, form.At(0));
        Totals(submitted).ShouldBe((2430m, 0m, 0m, 2430m));

        // Every holder of the role is told, by the role; nobody else is, and nothing on the bell speaks of money.
        var second = await QuotationKit.PersonAsync(world.Quoted, $"{CostSheetKit.Page}.view");
        (await BellAsync(second)).ShouldBeEmpty();
        second.HoldRole(world.Role);
        foreach (var holder in new[] { world.Manager, second })
        {
            var told = (await BellAsync(holder)).ShouldHaveSingleItem();
            (told.Text("kind"), told.Text("title"), told.Text("link")).ShouldBe(("cost_sheet.submitted", $"{made.Text("number")} is waiting for your approval", $"/operations/cost-sheets?view={made.Id()}"));
            told.Text("body").ShouldBe($"For {rfq.Text("number")} from {QuotationKit.CustomerName}: Transformers. Submitted by Test {world.Buyer.Username}.");
            (await SheetAsync(world, made, holder)).Flag("canApprove").ShouldBeTrue();
        }

        (await BellAsync(world.Buyer)).ShouldBeEmpty();

        // Somebody who may do everything with cost sheets, but does not hold the role, decides nothing.
        await RefusedAsync(ApprovingAsync(world, submitted, world.Buyer), HttpStatusCode.Forbidden, "cost_sheet.not_an_approver");
        await RefusedAsync(ReturningAsync(world, submitted, "Because", world.Buyer), HttpStatusCode.Forbidden, "cost_sheet.not_an_approver");
        await RefusedAsync(ReturningAsync(world, submitted, "  "), HttpStatusCode.BadRequest, "validation_failed", "reason");
        await RefusedAsync(ReturningAsync(world, submitted, new string('x', 501)), HttpStatusCode.BadRequest, "validation_failed", "reason");
        using (var without = await world.Manager.PostAsync($"{CostSheetKit.At(made)}/approve", new { }, world.Company, world.Branch))
        {
            (await without.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["version"]);
        }

        // It is decided by the role it was submitted to, whatever the company chooses for the next one.
        await ChooseApproverAsync(world, 0);
        await OkAsync(ApprovingAsync(world, submitted));

        // The request leaves every bell at once, and whoever submitted it is told; the second approver finds it decided.
        (await BellAsync(second)).ShouldBeEmpty();
        (await BellAsync(world.Manager)).ShouldBeEmpty();
        var answer = (await BellAsync(world.Buyer)).ShouldHaveSingleItem();
        (answer.Text("kind"), answer.Text("title"), answer.Text("body")).ShouldBe(("cost_sheet.approved", $"{made.Text("number")} was approved", $"Test {world.Manager.Username} approved it."));
        await RefusedAsync(ApprovingAsync(world, submitted, second), HttpStatusCode.Conflict, "cost_sheet.not_waiting_for_approval");
    }

    [Fact]
    public async Task It_is_sent_back_with_a_reason_changed_and_submitted_again()
    {
        var (world, _, _, made) = await CostedAsync(platform);
        var submitted = await SubmitAsync(world, made);

        // While it waits it cannot be changed, looked at as something else, or deleted.
        await RefusedAsync(SavingAsync(world, submitted, CostSheetForm.Of(submitted).At(12)), HttpStatusCode.Conflict, "cost_sheet.not_changeable");
        await RefusedAsync(PreviewingAsync(world, submitted, CostSheetForm.Of(submitted).At(12)), HttpStatusCode.Conflict, "cost_sheet.not_changeable");
        await RefusedAsync(SubmittingAsync(world, submitted, CostSheetForm.Of(submitted)), HttpStatusCode.Conflict, "cost_sheet.not_changeable");
        await RefusedAsync(world.Buyer.DeleteAsync(CostSheetKit.At(made), world.Company, world.Branch), HttpStatusCode.Conflict, "cost_sheet.not_changeable");

        const string why = "Take 12.5% on the valves, 267.30 is too little.";
        JsonElement returned = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => returned = await OkAsync(ReturningAsync(world, submitted, $"  {why}  ")));
        entries.ShouldHaveSingleItem().Description.ShouldBe($"Returned cost sheet '{made.Text("number")}' with a reason");
        Logged(entries).ShouldNotContain("12.5%");
        (returned.Text("status"), returned.Text("returnReason"), returned.Flag("isChangeable"), returned.IsNull("submittedAt")).ShouldBe(("returned", why, true, true));
        Totals(returned).ShouldBe((2430m, 243m, 267.30m, 2940.30m), "what people set stays");

        // The reason speaks of the profit, so the bell only says that there is one.
        var told = (await BellAsync(world.Buyer)).ShouldHaveSingleItem();
        (told.Text("kind"), told.Text("body")).ShouldBe(("cost_sheet.returned", $"Test {world.Manager.Username} returned it with a reason. Open it to read why."));
        (await BellAsync(world.Manager)).ShouldBeEmpty("the request was answered");

        var again = await OkAsync(SubmittingAsync(world, returned, CostSheetForm.Of(returned).For(2, 12.5m)));
        (again.Text("status"), again.IsNull("returnReason"), Number(Item(again, 2), "ownProfitPercent"), Number(Item(again, 2), "profit")).ShouldBe(("submitted", true, 12.5m, 302.50m));
        (await BellAsync(world.Manager)).ShouldHaveSingleItem().Text("kind").ShouldBe("cost_sheet.submitted");
    }

    [Fact]
    public async Task It_is_taken_back_by_who_has_seen_how_it_stands_and_has_to_be_approved_again()
    {
        var (world, _, _, made) = await CostedAsync(platform);
        await RefusedAsync(TakingBackAsync(world, made), HttpStatusCode.Conflict, "cost_sheet.not_submitted");
        var submitted = await SubmitAsync(world, made);

        // Taken back while it waits, the request is gone; nobody approves what they have not seen.
        var back = await OkAsync(TakingBackAsync(world, submitted));
        (back.Text("status"), back.Flag("isChangeable")).ShouldBe(("draft", true));
        (await BellAsync(world.Manager)).ShouldBeEmpty();
        await RefusedAsync(ApprovingAsync(world, submitted), HttpStatusCode.Conflict, "cost_sheet.not_waiting_for_approval");
        var second = await OkAsync(SubmittingAsync(world, back, CostSheetForm.Of(back).At(20)));
        await RefusedAsync(ApprovingAsync(world, submitted), HttpStatusCode.Conflict, "conflict.stale_record");
        var approved = await OkAsync(ApprovingAsync(world, second));

        // Whoever still has the waiting one open does not undo the approval by it.
        await RefusedAsync(TakingBackAsync(world, second), HttpStatusCode.Conflict, "conflict.stale_record");
        var entries = await ActivityWatch.DuringAsync(platform, async () => back = await OkAsync(TakingBackAsync(world, approved)));
        entries.ShouldHaveSingleItem().Description.ShouldBe($"Took back cost sheet '{made.Text("number")}' to change it");
        (back.Text("status"), back.IsNull("approvedAt"), Number(Figures(back), "profitPercent")).ShouldBe(("draft", true, 20m));
        (await RowsOf(made)).ShouldBe(0, "what was kept of it is gone: it follows the comparison again");
    }

    [Fact]
    public async Task Of_two_people_at_the_same_moment_one_is_told()
    {
        var (world, _, comparison, made) = await CostedAsync(platform);
        var submitted = await SubmitAsync(world, made);

        // One approves it while the other takes it back.
        var answers = await Task.WhenAll(ApprovingAsync(world, submitted), TakingBackAsync(world, submitted));
        await OneOfAsync(answers);
        var now = await SheetAsync(world, made);
        (await BellAsync(world.Manager)).ShouldBeEmpty();
        (await BellAsync(world.Buyer)).Length.ShouldBe(now.Text("status") == "approved" ? 1 : 0);

        // One submits it while the other takes its comparison back: either the comparison stays, or nothing is submitted.
        var draft = now.Flag("isChangeable") ? now : await OkAsync(TakingBackAsync(world, now));
        answers = await Task.WhenAll(
            SubmittingAsync(world, draft, CostSheetForm.Of(draft)),
            world.Buyer.PostAsync($"{ComparisonKit.At(comparison)}/change-again", null, world.Company, world.Branch));
        await OneOfAsync(answers, HttpStatusCode.UnprocessableEntity);
        var (sheet, compared) = (await SheetAsync(world, made), await ComparisonKit.ReadAsync(world.Quoted, comparison));
        (sheet.Text("status"), compared.Text("status")).ShouldBeOneOf(("submitted", "completed"), ("draft", "draft"));

        static async Task OneOfAsync(HttpResponseMessage[] answers, HttpStatusCode? other = null)
        {
            try
            {
                answers.Count(answer => answer.IsSuccessStatusCode).ShouldBe(1, string.Join('\n', await Task.WhenAll(answers.Select(answer => answer.Content.ReadAsStringAsync(Ct)))));
                var refused = answers.Single(answer => !answer.IsSuccessStatusCode).StatusCode;
                (refused == HttpStatusCode.Conflict || refused == other).ShouldBeTrue($"{refused}");
            }
            finally
            {
                foreach (var answer in answers)
                {
                    answer.Dispose();
                }
            }
        }
    }

    // ---- the comparison it stands on -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_draft_follows_the_comparison_and_a_submitted_one_holds_it()
    {
        var (world, _, comparison, made) = await CostedAsync(platform);
        var saved = await OkAsync(SavingAsync(world, made, CostSheetForm.Of(made).At(10).With(new Charge(world.Shipping, 243m)).For(3, 5)));
        saved.Text("comparisonNumber").ShouldBe(comparison.Text("number"));
        (await ComparisonKit.ReadAsync(world.Quoted, comparison)).GetProperty("chain").EnumerateArray().Select(step => step.Text("kind")).ShouldBe(["rfq", "price_comparison", "cost_sheet"]);

        // The comparison is worked on again: what it comes to now is shown, and nothing can be submitted on it.
        var open = await ChangeAgainAsync(world.Quoted, comparison);
        var now = await SheetAsync(world, made);
        now.Version().ShouldBe(saved.Version(), "nothing of the cost sheet changed");
        Figures(now).GetProperty("problems").EnumerateArray().Single().Text("message").ShouldBe($"Price comparison {comparison.Text("number")} is being changed. Complete it first: its prices are the costs here.");
        await RefusedAsync(SubmittingAsync(world, now, CostSheetForm.Of(now)), HttpStatusCode.UnprocessableEntity, "cost_sheet.not_ready");

        // The dearer supplier for the gaskets, and nobody for the bolts.
        var completed = await CompleteAsync(world.Quoted, open, ComparisonForm.Of(open).Select(1, world.Two, "Shorter delivery").Say(3, "not_quoted"));
        await RefusedAsync(SubmittingAsync(world, now, CostSheetForm.Of(now)), HttpStatusCode.Conflict, "cost_sheet.costs_changed");
        now = await SheetAsync(world, made);
        Totals(now).Cost.ShouldBe(2342m);
        var gaskets = Item(now, 1);
        (gaskets.Text("supplierCode"), Number(gaskets, "unitCost"), gaskets.Flag("notLowest"), gaskets.Text("reason")).ShouldBe((world.Two.Code, 14.20m, true, "Shorter delivery"));
        (Item(now, 3).Text("outcome"), Item(now, 3).IsNull("amount"), Number(Item(now, 3), "ownProfitPercent")).ShouldBe(("not_quoted", true, 5m), "what was set for it stays, in case it comes back");
        Codes(Figures(now).GetProperty("notes")).ShouldBe(["not_lowest", "not_quoted", "not_counted"]);

        // From the moment it is handed in the comparison stays as it is: those are the prices being approved.
        var submitted = await OkAsync(SubmittingAsync(world, now, CostSheetForm.Of(now)));
        Codes(Figures(submitted).GetProperty("notes")).ShouldBe(["not_lowest", "not_quoted", "not_counted"]);
        var held = $"Cost sheet {made.Text("number")} was submitted with the prices of {comparison.Text("number")}. Take the cost sheet back first, with Change again there.";
        (await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(completed)}/change-again", null, world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.cost_sheet_submitted")).Text("detail").ShouldBe(held);
        var approved = await OkAsync(ApprovingAsync(world, submitted));
        await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(completed)}/change-again", null, world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.cost_sheet_submitted");
        await OkAsync(TakingBackAsync(world, approved));
        await ChangeAgainAsync(world.Quoted, comparison);
    }

    // ---- who and where ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Costs_and_profit_are_seen_with_their_own_right_in_the_branch_of_the_RFQ_and_by_nobody_else()
    {
        var (world, rfq, comparison, made) = await CostedAsync(platform);
        var submitted = await SubmitAsync(world, made);
        var url = CostSheetKit.At(made);
        var body = CostSheetForm.Of(submitted).Body();

        // Somebody who compares prices sees no cost sheet, and in none of the answers they do get is there a word of what it says, or that there is one.
        var comparer = await QuotationKit.PersonAsync(world.Quoted, [PermissionCodes.Operations.Activity.Rfqs.Rfq.View, .. QuotationKit.Quoting(), .. Comparing()]);
        foreach (var path in new[] { Sheets, url, $"{Sheets}/rfq-options", $"{url}/export?format=xlsx", $"{url}/print", $"{Sheets}/export?format=xlsx", $"{Sheets}/print" })
        {
            await RefusedAsync(comparer.GetAsync(path, world.Company, world.Branch), HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        foreach (var path in new[] { ComparisonKit.At(comparison), Comparisons, $"{Comparisons}/rfq-options?ids={rfq.Id()}", QuotationKit.At(QuotationKit.Rfqs, rfq.Id()) })
        {
            var text = (await QuotationKit.ReadAsync(comparer, world.Quoted, path)).GetRawText();
            foreach (var secret in new[] { "267.3", "2940.3", "15.73", made.Text("number")!, "cost_sheet", "profit" })
            {
                text.ShouldNotContain(secret, Case.Insensitive, path);
            }
        }

        // Somebody who may only look can look, and change nothing.
        var viewer = await QuotationKit.PersonAsync(world.Quoted, $"{CostSheetKit.Page}.view");
        (await SheetAsync(world, made, viewer)).Flag("canApprove").ShouldBeFalse();
        foreach (var refused in new[]
        {
            viewer.PostAsync(Sheets, new { rfqId = rfq.Id() }, world.Company, world.Branch),
            viewer.PutAsync(url, body, world.Company, world.Branch),
            viewer.PostAsync($"{url}/preview", body, world.Company, world.Branch),
            viewer.PostAsync($"{url}/submit", body, world.Company, world.Branch),
            viewer.PostAsync($"{url}/change-again", new { version = submitted.Version() }, world.Company, world.Branch),
            viewer.DeleteAsync(url, world.Company, world.Branch),
            viewer.PostAsync($"{url}/restore", null, world.Company, world.Branch),
            viewer.GetAsync($"{url}/export?format=xlsx", world.Company, world.Branch),
            viewer.GetAsync($"{url}/print", world.Company, world.Branch),
        })
        {
            await RefusedAsync(refused, HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // Whoever approves needs the right to look at cost sheets as well: without it the role alone opens nothing.
        var blind = await QuotationKit.PersonAsync(world.Quoted, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        blind.HoldRole(world.Role);
        await RefusedAsync(ApprovingAsync(world, submitted, blind), HttpStatusCode.Forbidden, "auth.permission_denied");

        // Somebody who works in another branch of the same company does not know it is there, whatever role they hold.
        var elsewhere = await AdminPerson.CreateAsync(platform, Costing());
        elsewhere.UseCompany(world.Company, allBranches: false);
        elsewhere.AddBranch(world.Company, world.Quoted.OtherBranch);
        elsewhere.HoldRole(world.Role);
        foreach (var refused in new[]
        {
            elsewhere.GetAsync(url, world.Company, world.Quoted.OtherBranch),
            elsewhere.GetAsync($"{url}/export?format=pdf", world.Company),
            elsewhere.PostAsync($"{url}/preview", body, world.Company, world.Quoted.OtherBranch),
            elsewhere.PutAsync(url, body, world.Company, world.Quoted.OtherBranch),
            elsewhere.PostAsync($"{url}/submit", body, world.Company, world.Quoted.OtherBranch),
            elsewhere.PostAsync($"{url}/approve", new { version = submitted.Version() }, world.Company, world.Quoted.OtherBranch),
            elsewhere.PostAsync($"{url}/return", new { version = submitted.Version(), reason = "No" }, world.Company, world.Quoted.OtherBranch),
            elsewhere.PostAsync($"{url}/change-again", new { version = submitted.Version() }, world.Company, world.Quoted.OtherBranch),
            elsewhere.DeleteAsync(url, world.Company, world.Quoted.OtherBranch),
            elsewhere.PostAsync($"{url}/restore", null, world.Company, world.Quoted.OtherBranch),
        })
        {
            await RefusedAsync(refused, HttpStatusCode.NotFound, "cost_sheet.not_found");
        }

        await RefusedAsync(elsewhere.PostAsync(Sheets, new { rfqId = rfq.Id() }, world.Company, world.Quoted.OtherBranch), HttpStatusCode.BadRequest, "cost_sheet.rfq_unavailable", "rfqId");
        (await BellAsync(elsewhere)).ShouldBeEmpty();
        using (var none = await elsewhere.GetAsync(Sheets, world.Company))
        {
            (await none.ReadJsonAsync()).GetProperty("totalCount").GetInt32().ShouldBe(0);
        }

        // And nowhere is anything said of how to reach a supplier.
        foreach (var path in new[] { url, Sheets, $"{Sheets}/rfq-options?ids={rfq.Id()}" })
        {
            var text = (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, path)).GetRawText();
            foreach (var secret in QuotationKit.SecretWords)
            {
                text.ShouldNotContain(secret, Case.Insensitive);
            }
        }
    }

    [Fact]
    public async Task The_log_and_the_bell_say_nothing_of_the_money_from_beginning_to_end()
    {
        var world = await CostSheetKit.SetUpAsync(platform);
        var (rfq, comparison) = await ComparedAsync(world);
        JsonElement made = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () =>
        {
            made = await CostAsync(world, rfq);
            var form = CostSheetForm.Of(made).At(10).With(new Charge(world.Shipping, 243m, "USD", "Pays 243 to the forwarder"), new Charge(world.Duty, 7.125m, null)).For(1, 33.5m, new Charge(world.Shipping, 81.25m, "AED"));
            form.Remarks = "We keep 267.30";
            var saved = await OkAsync(SavingAsync(world, made, form));
            var submitted = await OkAsync(SubmittingAsync(world, saved, CostSheetForm.Of(saved)));
            var returned = await OkAsync(ReturningAsync(world, submitted, "2,940.30 is too much"));
            var approved = await OkAsync(ApprovingAsync(world, await OkAsync(SubmittingAsync(world, returned, CostSheetForm.Of(returned)))));
            await OkAsync(TakingBackAsync(world, approved));
            using var gone = await world.Buyer.DeleteAsync(CostSheetKit.At(made), world.Company, world.Branch);
            gone.StatusCode.ShouldBe(HttpStatusCode.NoContent, await gone.Content.ReadAsStringAsync(Ct));
        });

        entries.Select(entry => entry.Type).ShouldBe(["Create", "Update", "SubmitCostSheet", "ReturnCostSheet", "SubmitCostSheet", "ApproveCostSheet", "ReopenCostSheet", "Delete"]);
        entries.ShouldAllBe(entry => entry.Entity == "CostSheet" && entry.RecordId == ActivityWatch.Id(made.Id()));
        entries[1].Description.ShouldBe($"Changed the profit percentage, the exchange rates, the remarks, the profit percentage of item 1, the charges for the whole RFQ and the charges of item 1 in cost sheet '{made.Text("number")}'");

        // What identifies a record is a number too, so those are taken out before the search.
        var logged = Logged(entries);
        foreach (var known in new[] { made.Text("number")!, rfq.Text("number")!, comparison.Text("number")!, ActivityWatch.Id(made.Id()), ActivityWatch.Id(rfq.Id()), ActivityWatch.Id(comparison.Id()), ActivityWatch.Id(world.Company), ActivityWatch.Id(world.Branch), world.RoleName })
        {
            logged = logged.Replace(known, "known", StringComparison.Ordinal);
        }

        string[] secrets = [.. Amounts, "33.5", "7.125", "81.25", "0.25", "forwarder", "We keep", "too much", world.One.Code, world.One.Name, world.Two.Name];
        foreach (var secret in secrets)
        {
            logged.ShouldNotContain(secret, Case.Insensitive);
        }

        // The notices are kept as they were written, answered or not.
        foreach (var row in await AdminDb.RowsAsync("SELECT title || ' ' || body FROM administration.notifications WHERE target_company_id = @company AND kind LIKE 'cost_sheet.%'", ("company", world.Company)))
        {
            foreach (var secret in Amounts)
            {
                row[0]!.Replace(made.Text("number")!, "known", StringComparison.Ordinal).Replace(rfq.Text("number")!, "known", StringComparison.Ordinal).ShouldNotContain(secret);
            }
        }
    }

    [Fact]
    public async Task A_deleted_one_leaves_the_RFQ_free_for_another_and_comes_back_only_while_there_is_none()
    {
        var (world, rfq, comparison, first) = await CostedAsync(platform);
        var url = CostSheetKit.At(first);

        // Its comparison cannot go before it.
        (await RefusedAsync(world.Buyer.DeleteAsync(ComparisonKit.At(comparison), world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.in_use")).Text("detail")
            .ShouldBe($"Cost sheet {first.Text("number")} was made from {comparison.Text("number")}. Delete the cost sheet first.");

        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));
        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));
        await RefusedAsync(world.Buyer.GetAsync(url, world.Company, world.Branch), HttpStatusCode.NotFound, "cost_sheet.not_found");
        var deleted = await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{url}?includeDeleted=true");
        (deleted.Flag("isDeleted"), Totals(deleted).Cost).ShouldBe((true, 2430m));
        (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}?status=deleted")).GetProperty("items").EnumerateArray().Single().Text("number").ShouldBe(first.Text("number"));

        // It does not come back without the comparison its costs are from.
        await GoneAsync(world.Buyer.DeleteAsync(ComparisonKit.At(comparison), world.Company, world.Branch));
        await RefusedAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch), HttpStatusCode.Conflict, "cost_sheet.comparison_deleted");
        (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{url}?includeDeleted=true")).Text("comparisonNumber").ShouldBe(comparison.Text("number"));
        await OkAsync(world.Buyer.PostAsync($"{ComparisonKit.At(comparison)}/restore", null, world.Company, world.Branch));
        var restored = await OkAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch));
        (restored.Flag("isDeleted"), restored.Text("status")).ShouldBe((false, "draft"));

        // A number is never given twice, and an RFQ has one cost sheet.
        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));
        var second = await CostAsync(world, rfq);
        second.Text("number").ShouldBe($"CS-{Year}-00002");
        var problem = await RefusedAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch), HttpStatusCode.Conflict, "cost_sheet.already_there");
        problem.FieldErrors("rfqId").Single().ShouldBe($"{rfq.Text("number")} already has cost sheet {second.Text("number")}. Open that one.");

        static async Task GoneAsync(Task<HttpResponseMessage> deleting)
        {
            using var response = await deleting;
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
        }
    }

    // ---- the settings ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_role_that_approves_cost_sheets_is_chosen_beside_the_other_settings_and_logged()
    {
        var world = await CostSheetKit.SetUpAsync(platform, approver: false);
        var settings = await QuotationKit.ReadAsync(world.Quoted.Creator, world.Quoted, QuotationKit.RfqSettings);
        (settings.IsNull("costSheetApproverRoleId"), settings.GetProperty("approverRoleId").GetInt64()).ShouldBe((true, world.Quoted.Role));

        var entries = await ActivityWatch.DuringAsync(platform, async () => settings = await ChooseApproverAsync(world, world.Role));
        var entry = entries.ShouldHaveSingleItem();
        (entry.Type, entry.Description).ShouldBe(("ModifySettings", $"Chose the role that approves cost sheets: {world.RoleName}"));
        (settings.GetProperty("costSheetApproverRoleId").GetInt64(), settings.Text("costSheetApproverRoleName"), settings.GetProperty("approverRoleId").GetInt64()).ShouldBe((world.Role, world.RoleName, world.Quoted.Role));

        // Left out it stays, whoever saves something else on the page; the same again is no change.
        settings = await SaveAsync(new { approverRoleId = world.Quoted.Role, enquirySubject = "Our request {number}", version = settings.Version() });
        settings.GetProperty("costSheetApproverRoleId").GetInt64().ShouldBe(world.Role);
        (await ActivityWatch.DuringAsync(platform, async () => settings = await ChooseAsync(world.Role))).ShouldBeEmpty();

        await RefusedAsync(PutAsync(new { approverRoleId = world.Quoted.Role, enquirySubject = "Our request {number}", costSheetApproverRoleId = 999_999_999_999, version = settings.Version() }), HttpStatusCode.BadRequest, "rfq_settings.role_unavailable", "costSheetApproverRoleId");
        await RefusedAsync(PutAsync(new { approverRoleId = world.Quoted.Role, costSheetApproverRoleId = -1, version = settings.Version() }), HttpStatusCode.BadRequest, "validation_failed", "costSheetApproverRoleId");

        entries = await ActivityWatch.DuringAsync(platform, async () => settings = await ChooseAsync(0));
        entries.ShouldHaveSingleItem().Description.ShouldBe("Chose that no role approves cost sheets");
        settings.IsNull("costSheetApproverRoleId").ShouldBeTrue();

        Task<HttpResponseMessage> PutAsync(object body) => world.Quoted.Creator.PutAsync(QuotationKit.RfqSettings, body, world.Company, world.Branch);
        Task<JsonElement> SaveAsync(object body) => OkAsync(PutAsync(body));
        Task<JsonElement> ChooseAsync(long role) => SaveAsync(new { approverRoleId = world.Quoted.Role, enquirySubject = "Our request {number}", costSheetApproverRoleId = role, version = settings.Version() });
    }

    // ---- the list and the documents --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_searched_and_filtered_and_comes_out_as_it_is_shown()
    {
        var (world, rfq, _, made) = await CostedAsync(platform);
        var first = await SubmitAsync(world, made);
        var (other, _) = await ComparedAsync(world, "Switchgear for the north");
        var second = await CostAsync(world, other);

        await ShownAsync(string.Empty, first, second);
        await ShownAsync("?sortBy=createdAt&sortDirection=desc", second, first);
        await ShownAsync("?status=draft", second);
        await ShownAsync("?status=submitted", first);
        await ShownAsync("?status=approved");
        await ShownAsync("?search=switchgear", second);
        await ShownAsync($"?search={rfq.Text("number")}", first);
        await ShownAsync($"?search={QuotationKit.CustomerRfqNumber}&sortBy=number&sortDirection=asc", first, second);
        await ShownAsync("?search=gulf%20gas&sortBy=rfq&sortDirection=desc", second, first);
        await ShownAsync($"?rfqId={other.Id()}", second);
        await ShownAsync($"?customerId={world.Quoted.Customer}&sortBy=status&sortDirection=asc", second, first);
        await ShownAsync("?customerId=1");
        await RefusedAsync(world.Buyer.GetAsync($"{Sheets}?status=completed", world.Company, world.Branch), HttpStatusCode.BadRequest, "validation_failed");

        var rows = (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}?sortBy=number&sortDirection=asc")).GetProperty("items").EnumerateArray().ToArray();
        rows.Select(row => (Number(row, "cost"), Number(row, "charges"), Number(row, "profit"), Number(row, "total"), row.Text("currency"))).ShouldBe([(2430m, 243m, 267.30m, 2940.30m, "USD"), (2430m, 0m, null, null, "USD")]);

        var (_, sheet) = await FileAsync(world, $"{Sheets}/export?format=xlsx&sortBy=number&sortDirection=asc", Xlsx);
        var header = sheet.Sheets[0].Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == "Cost sheet");
        sheet.Sheets[0].Rows[header + 1].Select(cell => cell.Text).Take(12).ShouldBe(
            [first.Text("number"), "Original", rfq.Text("number"), "Transformers", $"{first.Text("customerCode")} · {QuotationKit.CustomerName}", "2430", "243", "267.3", "2940.3", "USD", "Waiting for approval", $"Test {world.Buyer.Username}"]);
        sheet.Sheets[0].Rows[header + 2].Select(cell => cell.Text).Skip(5).Take(6).ShouldBe(["2430", "0", "", "", "USD", "Draft"]);

        async Task ShownAsync(string query, params JsonElement[] sheets) =>
            (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}{query}")).GetProperty("items").EnumerateArray().Select(row => row.Text("number")).ShouldBe(sheets.Select(one => one.Text("number")), query);
    }

    [Fact]
    public async Task One_cost_sheet_is_printed_and_exported_for_the_companys_own_people()
    {
        var (world, rfq, comparison, made) = await CostedAsync(platform);
        var form = CostSheetForm.Of(made).At(10).With(new Charge(world.Shipping, 972m, "AED", "Sea freight")).For(2, 12.5m, new Charge(world.Duty, 5m, null));
        form.Remarks = "For the shutdown";
        var saved = await OkAsync(SavingAsync(world, made, form));
        var url = CostSheetKit.At(made);

        var (name, book) = await FileAsync(world, $"{url}/export?format=xlsx", Xlsx);
        name.ShouldBe($"{made.Text("number")}.xlsx");
        var sheet = book.Sheets[0];
        var header = sheet.Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == "#");
        var headings = sheet.Rows[header].Select(cell => cell.Text).ToList();
        headings.ShouldBe(
        [
            "#", "Customer ref.", "Customer material no.", "Item ID", "Description", "Specification", "Manufacturer", "Part number", "Supplier", "Supplier name", "Quantity", "Unit", "Own charges",
            "Share of RFQ charges", "Unit cost", "Cost", "Charges", "Profit %", "Profit", "Unit price", "Amount", "Delivery days", "Why not the lowest price",
        ]);
        SourceCell At(int row, string heading) => sheet.Cell(header + row, headings.IndexOf(heading));
        (At(1, "Supplier").Text, At(1, "Supplier name").Text, At(1, "Unit cost").Number, At(1, "Cost").Number, At(1, "Charges").Number, At(1, "Profit").Number, At(1, "Unit price").Number, At(1, "Amount").Number, At(1, "Delivery days").Number)
            .ShouldBe((world.One.Code, world.One.Name, 13m, 130m, 13m, 14.30m, 15.73m, 157.30m, 14m));
        (At(2, "Own charges").Number, At(2, "Share of RFQ charges").Number, At(2, "Profit %").Number).ShouldBe((110m, 220m, 12.5m));
        (At(4, "Description").Text, At(4, "Own charges").Number, At(4, "Cost").Number, At(4, "Amount").Number).ShouldBe(("Total USD", 110m, 2430m, Totals(saved).Total));
        var facts = string.Join('\n', sheet.Rows.Take(header).SelectMany(row => row.Select(cell => cell.Text)));
        foreach (var said in new[]
        {
            $"{made.Text("number")}, Original", "Draft", $"{rfq.Text("number")}, Transformers", comparison.Text("number")!, "10% of cost and charges", "Shipping, Sea freight: AED 972.00 = USD 243.00", "Charge for item 2", "Customs duty: 5% = USD 110.00",
            "Profit for item 2", "12.5% of cost and charges", "1 AED = 0.25 USD, rate of 14 Nov 2023", $"{world.One.Code} · {world.One.Name}", $"{world.Two.Code} · {world.Two.Name}", "For the shutdown", "For internal use.",
            "Not submitted yet: the costs are what the price comparison says now.",
        })
        {
            facts.ShouldContain(said);
        }

        await OkAsync(SubmittingAsync(world, saved, CostSheetForm.Of(saved)));
        var (_, page) = await FileAsync(world, $"{url}/export?format=pdf", Pdf);
        var words = string.Join('\n', page.Pages.SelectMany(part => part.Lines));
        foreach (var said in new[] { "15.73", "157.30", "Total USD", "Waiting for approval", "these prices have not been approved", "Submitted by" })
        {
            words.ShouldContain(said);
        }

        using (var print = await world.Buyer.GetAsync($"{url}/print", world.Company, world.Branch))
        {
            (print.StatusCode, print.Content.Headers.ContentType?.MediaType, print.Content.Headers.ContentDisposition?.DispositionType).ShouldBe((HttpStatusCode.OK, Pdf, null), "it is shown, not saved");
        }

        foreach (var secret in QuotationKit.SecretWords)
        {
            words.ShouldNotContain(secret, Case.Insensitive);
            facts.ShouldNotContain(secret, Case.Insensitive);
        }

        await RefusedAsync(world.Buyer.GetAsync($"{url}/export?format=docx", world.Company, world.Branch), HttpStatusCode.BadRequest, "export.unknown_format", "format");
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------------

    private static Task<AdminPerson> TypeKeeperAsync(CostWorld world) => QuotationKit.PersonAsync(world.Quoted, QuotationKit.Records(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Page));

    /// <summary>How many items are kept of a cost sheet.</summary>
    private static async Task<long> RowsOf(JsonElement sheet) => long.Parse(
        (await AdminDb.RowsAsync(
            "SELECT count(*) FROM administration.cost_sheet_lines l JOIN administration.cost_sheet_revisions v ON v.id = l.revision_id WHERE v.cost_sheet_id = @sheet AND NOT l.is_deleted",
            ("sheet", sheet.Id())))[0][0]!,
        System.Globalization.CultureInfo.InvariantCulture);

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

    private static async Task<(string? Name, SourceDocument Document)> FileAsync(CostWorld world, string url, string type)
    {
        using var response = await world.Buyer.GetAsync(url, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        response.Content.Headers.ContentType?.MediaType.ShouldBe(type);
        response.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        return (response.Content.Headers.ContentDisposition?.FileName?.Trim('"'), await QuotationKit.LoadAsync(type == Pdf ? "x.pdf" : "x.xlsx", type, await response.Content.ReadAsByteArrayAsync(Ct)));
    }
}
