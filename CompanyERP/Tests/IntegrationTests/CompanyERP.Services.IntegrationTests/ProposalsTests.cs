using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.ComparisonKit;
using static CompanyERP.Services.IntegrationTests.Support.CostSheetKit;
using static CompanyERP.Services.IntegrationTests.Support.ProposalKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What the customer of an RFQ is offered (docs/adr/0071), through real HTTP on the real databases: how a proposal is made from the approved cost sheet and what is known of the customer, what people change in it,
/// the documents, the files and the list; and above all what nobody finds in it: a supplier, a cost, a charge, a profit, or the company's own number of the RFQ in what the customer gets.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ProposalsTests(PlatformFixture platform)
{
    private const string Schedules = "/api/v1/operations/payment-schedules";
    private const string Terms = "/api/v1/operations/terms-and-conditions";
    private const string Customers = "/api/v1/operations/customers";

    private static readonly CustomerSide Side = new("Aisha Rahman", CustomerMail, "Habshan, Abu Dhabi");

    private static readonly byte[] Order = SampleFiles.Pdf(["Purchase order 4500012345"]);

    // ---- made and worked out -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_draft_starts_with_the_approved_prices_and_what_is_known_of_the_customer()
    {
        var world = await ProposalKit.SetUpAsync(platform);
        var creator = world.Quoted.Creator.Allow(
            [.. QuotationKit.Records(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Page), .. QuotationKit.Records(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Page)]);
        var schedule = await MadeAsync(world, Schedules, new { name = "30 days after delivery", shortName = "30D", days = 30 });
        var warranty = await MadeAsync(world, Terms, new { title = "Warranty", body = "Twelve months.\nFrom delivery.", appliesTo = "customer" });
        var delivery = await MadeAsync(world, Terms, new { title = "Delivery", body = "In one lot.", appliesTo = "both" });
        var old = await MadeAsync(world, Terms, new { title = "Of last year", body = "Not any more.", appliesTo = "customer" });
        var customer = await QuotationKit.ReadAsync(creator, world.Quoted, QuotationKit.At(Customers, world.Quoted.Customer));
        await OkAsync(creator.PutAsync(
            QuotationKit.At(Customers, world.Quoted.Customer),
            new { code = customer.Text("code"), name = QuotationKit.CustomerName, paymentScheduleId = schedule.Id(), termIds = new[] { warranty.Id(), old.Id(), delivery.Id() }, version = customer.Version() },
            world.Company,
            world.Branch));
        await OkAsync(creator.PutAsync(QuotationKit.At(Terms, old.Id()), new { title = "Of last year", body = "Not any more.", appliesTo = "customer", isActive = false, version = old.Version() }, world.Company, world.Branch));

        var (rfq, comparison, sheet) = await ApprovedAsync(world, side: Side);
        await OkAsync(creator.PutAsync($"{QuotationKit.At(QuotationKit.Rfqs, rfq.Id())}/bid", new { version = 0, bidValidityDays = 45 }, world.Company, world.Branch));
        var companyName = (await QuotationKit.ReadAsync(creator, world.Quoted, QuotationKit.At("/api/v1/administration/companies", world.Company))).Text("name")!;

        // It belongs to the RFQ's branch, so the person need not have selected one.
        JsonElement made = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () =>
        {
            using var response = await world.Buyer.PostAsync(Proposals, new { rfqId = rfq.Id() }, world.Company);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            made = await response.ReadJsonAsync();
            response.Headers.Location!.ToString().ShouldEndWith($"/proposals/{made.Id()}");
        });
        var number = $"PRP-{Year}-00001";
        var first = entries.ShouldHaveSingleItem();
        (first.Type, first.Module, first.Section, first.Entity, first.RecordId, first.Label("record")).ShouldBe(("Create", "Operations", "Activity", "Proposal", ActivityWatch.Id(made.Id()), number));

        (made.Text("number"), made.Text("status"), made.GetProperty("latestRevision").GetInt32(), made.Text("rfqNumber"), made.Text("customerName"), made.Text("customerRfqNumber"), made.GetProperty("branchId").GetInt64())
            .ShouldBe((number, "draft", 0, rfq.Text("number"), QuotationKit.CustomerName, QuotationKit.CustomerRfqNumber, world.Branch));
        var shown = Shown(made);
        (shown.Text("sending"), shown.Flag("isChangeable"), shown.Flag("mailIsChangeable"), shown.Flag("canBeSent"), made.Flag("canRemoveRevision")).ShouldBe(("not_sent", true, true, true, false));

        // Everything a person would otherwise look up and type.
        (shown.GetProperty("validityDays").GetInt32(), Number(shown, "vatPercent"), shown.Text("paymentTerms"), shown.Text("deliveryTerms")).ShouldBe((45, 5m, "30 days after delivery", $"DDU {Side.Place}"));
        (shown.Text("contactName"), shown.Text("recipient"), shown.GetProperty("cc").GetArrayLength()).ShouldBe((Side.BuyerName, CustomerMail, 0));
        shown.GetProperty("terms").EnumerateArray().Select(term => (term.Text("title"), term.Text("body"))).ShouldBe([("Delivery", "In one lot."), ("Warranty", "Twelve months.\nFrom delivery.")], "one that was switched off is not put into anything new");
        shown.Text("subject").ShouldBe($"Proposal {number} for your RFQ {QuotationKit.CustomerRfqNumber}");
        var body = shown.Text("body")!;
        body.ShouldStartWith($"Dear {Side.BuyerName},\n");
        body.ShouldEndWith($"Kind regards,\n{companyName}");
        body.ShouldContain(number);

        // The prices of the cost sheet, unchanged; what stands on them is worked out by the server.
        Prices(made).ShouldBe([(15.73m, 157.30m), (1331m, 2662m), (2.42m, 121m)]);
        Sums(made).ShouldBe((2940.30m, 147.02m, 3087.32m), "5% of 2,940.30 is 147.015, and half a cent is rounded up");
        var figures = FiguresOf(made);
        (figures.Text("currency"), figures.GetProperty("decimals").GetInt32(), figures.GetProperty("itemCount").GetInt32(), figures.GetProperty("offeredCount").GetInt32()).ShouldBe(("USD", 2, 3, 3));
        ItemsOf(made).Select(item => (item.Text("customerLineReference"), item.Text("materialNumber"), item.Text("description"), item.GetProperty("quantity").GetDecimal(), item.Text("unitCode"), Number(item, "deliveryDays")))
            .ShouldBe([("00010", "7000451", "BREATHER, OLTC", 10m, "EA", 14m), ("00020", "7000452", "VALVE, RELIEF, 36", 2m, "EA", null), ("00030", "7000453", "GASKET, FLANGE", 50m, "EA", null)]);
        DateOnly.Parse(figures.Text("validUntil")!, CultureInfo.InvariantCulture).ShouldBe(DateOnly.Parse(figures.Text("day")!, CultureInfo.InvariantCulture).AddDays(45));
        (string.Join(' ', CodesOf(made, "problems")), string.Join(' ', CodesOf(made, "warnings")), string.Join(' ', CodesOf(made, "notes"))).ShouldBe((string.Empty, string.Empty, "no_delivery_time"));
        figures.Text("stamp").ShouldNotBeNullOrEmpty();

        // Whoever may see all of them finds the whole way from here, and from each of the others to here.
        string?[] way = ["rfq", "price_comparison", "cost_sheet", "proposal"];
        foreach (var record in new[] { made, await ComparisonKit.ReadAsync(world.Quoted, comparison), await SheetAsync(world, sheet) })
        {
            record.GetProperty("chain").EnumerateArray().Select(step => step.Text("kind")).ShouldBe(way);
            record.GetProperty("chain").EnumerateArray().Last().Text("number").ShouldBe(number);
        }

        // Reading it again says the same, and looking changes nothing.
        (await ProposalAsync(world, made)).ShouldBeTheSameRecordAs(made);
    }

    [Fact]
    public async Task What_nobody_knows_is_left_empty_and_said()
    {
        var (_, _, _, _, made) = await OfferedAsync(platform);
        var shown = Shown(made);

        foreach (var field in new[] { "validityDays", "paymentTerms", "contactName", "recipient" })
        {
            shown.IsNull(field).ShouldBeTrue(field);
        }

        shown.Text("deliveryTerms").ShouldBe("DDU");
        shown.GetProperty("terms").GetArrayLength().ShouldBe(0);
        shown.Text("body").ShouldNotBeNull().ShouldStartWith("Dear Sir or Madam,\n");
        FiguresOf(made).IsNull("validUntil").ShouldBeTrue();
        CodesOf(made, "warnings").ShouldBe(["no_validity"]);
        ItemsOf(made).ShouldAllBe(item => item.IsNull("customerLineReference") && item.IsNull("materialNumber"));
    }

    [Fact]
    public async Task An_RFQ_has_one_and_only_one_whose_cost_sheet_is_approved_gets_it()
    {
        var world = await ProposalKit.SetUpAsync(platform);
        var (rfq, _) = await ComparedAsync(world);

        await RefusedAsync(MakingAsync(rfq), HttpStatusCode.BadRequest, "proposal.rfq_unavailable", "rfqId");
        await RefusedAsync(world.Buyer.PostAsync(Proposals, new { rfqId = 999_999_999_999 }, world.Company, world.Branch), HttpStatusCode.BadRequest, "proposal.rfq_unavailable", "rfqId");
        await RefusedAsync(world.Buyer.PostAsync(Proposals, new { }, world.Company, world.Branch), HttpStatusCode.BadRequest, "validation_failed", "rfqId");

        // Not while its prices can still change, and not before somebody has approved them.
        var sheet = await CostAsync(world, rfq);
        await RefusedAsync(MakingAsync(rfq), HttpStatusCode.BadRequest, "proposal.cost_sheet_open", "rfqId");
        var submitted = await SubmitAsync(world, sheet);
        await RefusedAsync(MakingAsync(rfq), HttpStatusCode.BadRequest, "proposal.cost_sheet_open", "rfqId");
        (await OptionsAsync(string.Empty)).ShouldBeEmpty();
        await OkAsync(ApprovingAsync(world, submitted));
        (await OptionsAsync(string.Empty)).Select(option => (option.Text("number"), option.IsNull("proposalId"), option.Text("customerName"))).ShouldBe([(rfq.Text("number"), true, QuotationKit.CustomerName)]);

        // Two at the same moment: one is made, and the other is told which.
        var answers = await Task.WhenAll(MakingAsync(rfq), MakingAsync(rfq));
        answers.Count(answer => answer.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        var refused = await RefusedAsync(Task.FromResult(answers.Single(answer => answer.StatusCode != HttpStatusCode.Created)), HttpStatusCode.Conflict, "proposal.already_there", "rfqId");
        refused.FieldErrors("rfqId").Single().ShouldBe($"{rfq.Text("number")} already has proposal PRP-{Year}-00001. Open that one.");
        (await OptionsAsync(string.Empty)).ShouldBeEmpty();
        (await OptionsAsync("?proposed=true")).Select(option => (option.Text("number"), option.Text("proposalNumber"), option.Text("proposalStatus"))).ShouldBe([(rfq.Text("number"), $"PRP-{Year}-00001", "draft")]);
        (await OptionsAsync($"?ids={rfq.Id()}")).Single().Text("proposalNumber").ShouldBe($"PRP-{Year}-00001");

        Task<HttpResponseMessage> MakingAsync(JsonElement of) => world.Buyer.PostAsync(Proposals, new { rfqId = of.Id() }, world.Company, world.Branch);
        async Task<JsonElement[]> OptionsAsync(string query) => [.. (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Proposals}/rfq-options{query}")).EnumerateArray()];
    }

    // ---- changed -------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Everything_but_the_prices_can_be_changed_and_is_shown_before_it_is_saved()
    {
        var (world, _, _, _, made) = await OfferedAsync(platform);
        var form = ProposalForm.Of(made).Say(1, "description", "Breather, silica gel").Say(1, "manufacturer", "Comem").Say(3, "delivery_days", "7");
        form.ValidityDays = 60;
        form.VatPercent = 7.125m;
        form.PaymentTerms = "  50% in advance  ";
        form.ContactName = "Omar";
        form.Recipient = " omar@gulf-gas.example ";
        form.Cc = ["aisha@gulf-gas.example", " "];
        form.Terms = [("Warranty", "Twelve months."), ("Delivery", "In one lot.")];

        // Looked at first: nothing of it is saved.
        var preview = await OkAsync(PreviewingAsync(world, made, form));
        Sums(preview).ShouldBe((2940.30m, 209.50m, 3149.80m), "7.125% of 2,940.30 is 209.496");
        (ItemOf(preview, 1).Text("description"), ItemOf(preview, 1).Text("manufacturer"), Number(ItemOf(preview, 3), "deliveryDays")).ShouldBe(("Breather, silica gel", "Comem", 7m));
        (ItemOf(preview, 1).GetProperty("offered").Text("description"), ItemOf(preview, 1).GetProperty("offered").IsNull("manufacturer")).ShouldBe(("BREATHER, OLTC", true), "what stands there otherwise is still known");
        Prices(preview).ShouldBe(Prices(made));
        (await ProposalAsync(world, made)).ShouldBeTheSameRecordAs(made);

        JsonElement saved = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => saved = await OkAsync(SavingAsync(world, made, form)));
        FiguresOf(saved).GetRawText().ShouldBe(preview.GetRawText());
        var shown = Shown(saved);
        (shown.Text("paymentTerms"), shown.Text("contactName"), shown.Text("recipient"), string.Join('|', shown.GetProperty("cc").EnumerateArray().Select(address => address.GetString())))
            .ShouldBe(("50% in advance", "Omar", "omar@gulf-gas.example", "aisha@gulf-gas.example"));
        shown.GetProperty("terms").EnumerateArray().Select(term => term.Text("title")).ShouldBe(["Warranty", "Delivery"], "in the order they were put in");
        var entry = entries.ShouldHaveSingleItem();
        (entry.Type, entry.RecordId).ShouldBe(("Update", ActivityWatch.Id(made.Id())));
        entry.Description.ShouldStartWith("Changed ");
        entry.Description.ShouldEndWith($"the wording of items 1 and 3 and the terms and conditions in proposal '{made.Text("number")}'");

        // The same again is no change, and neither is putting in what stands there anyway.
        entries = await ActivityWatch.DuringAsync(platform, async () =>
        {
            var same = ProposalForm.Of(saved).Say(2, "description", "VALVE, RELIEF, 36");
            (await OkAsync(SavingAsync(world, saved, same))).Version().ShouldBe(saved.Version());
        });
        entries.ShouldBeEmpty();

        // An empty field is empty: no VAT line, no make, no terms; and what the customer asked for is back where nobody says anything else.
        var bare = ProposalForm.Of(saved).Unsaid().Say(3, "delivery_days", null);
        (bare.VatPercent, bare.PaymentTerms, bare.Terms) = (null, null, []);
        var stripped = await OkAsync(SavingAsync(world, saved, bare));
        Sums(stripped).ShouldBe((2940.30m, null, 2940.30m));
        (Shown(stripped).IsNull("paymentTerms"), Shown(stripped).GetProperty("terms").GetArrayLength(), ItemOf(stripped, 1).Text("description"), ItemOf(stripped, 1).IsNull("manufacturer")).ShouldBe((true, 0, "BREATHER, OLTC", true));

        // Somebody who still looks at an older one is told, and nothing of theirs is taken.
        var stale = ProposalForm.Of(made);
        stale.PaymentTerms = "Cash";
        await RefusedAsync(SavingAsync(world, made, stale), HttpStatusCode.Conflict, "conflict.stale_record");
        Shown(await ProposalAsync(world, made)).IsNull("paymentTerms").ShouldBeTrue();
    }

    [Fact]
    public async Task What_cannot_be_put_in_is_refused_with_the_box_that_is_wrong()
    {
        var (world, _, _, _, made) = await OfferedAsync(platform);

        await WrongAsync("validityDays", form => form.ValidityDays = 0);
        await WrongAsync("validityDays", form => form.ValidityDays = 1000);
        await WrongAsync("vatPercent", form => form.VatPercent = 100.5m);
        await WrongAsync("vatPercent", form => form.VatPercent = -1m);
        await WrongAsync("vatPercent", form => form.VatPercent = 5.1234m);
        await WrongAsync("paymentTerms", form => form.PaymentTerms = new string('x', 501));
        await WrongAsync("contactName", form => form.ContactName = "Omar\nand Aisha");
        await WrongAsync("recipient", form => form.Recipient = "purchasing at gulf gas");
        await WrongAsync("cc", form => form.Cc = ["one@gulf-gas.example", "two"]);
        await WrongAsync("cc", form => form.Cc = [.. Enumerable.Range(1, 10).Select(place => $"p{place}@gulf-gas.example")]);
        await WrongAsync("subject", form => form.Subject = $"Proposal {made.Text("number")}\r\nBcc: everybody@example.com");
        await WrongAsync("terms[1].title", form => form.Terms = [("Warranty", "Twelve months."), (" ", "In one lot.")]);
        await WrongAsync("terms[0].body", form => form.Terms = [("Warranty", " ")]);
        await WrongAsync("words[0].value", form => form.Say(1, "description", " "));
        await WrongAsync("words[0].value", form => form.Say(1, "delivery_days", "two weeks"));
        await WrongAsync("words[0].field", form => form.Say(1, "price", "1.00"));

        var stranger = Bodied(ProposalForm.Of(made), "words", new[] { new { key = "no such item", field = "description", value = "Something", instead = (string?)null } });
        await RefusedAsync(world.Buyer.PutAsync(ProposalKit.At(made), stranger, world.Company, world.Branch), HttpStatusCode.BadRequest, "proposal.item_not_found", "words");
        await RefusedAsync(world.Buyer.PutAsync(ProposalKit.At(made), Bodied(ProposalForm.Of(made), "version", null), world.Company, world.Branch), HttpStatusCode.BadRequest, "validation_failed", "version");
        (await ProposalAsync(world, made)).Version().ShouldBe(made.Version());

        async Task WrongAsync(string field, Action<ProposalForm> change)
        {
            var form = ProposalForm.Of(made);
            change(form);
            await RefusedAsync(SavingAsync(world, made, form), HttpStatusCode.BadRequest, "validation_failed", field);
            await RefusedAsync(PreviewingAsync(world, made, form), HttpStatusCode.BadRequest, "validation_failed", field);
        }
    }

    [Fact]
    public async Task Words_that_name_a_supplier_or_our_own_RFQ_are_pointed_out_and_a_make_that_is_offered_is_not()
    {
        var (world, rfq, _, _, made) = await OfferedAsync(platform);
        var number = rfq.Text("number")!;

        // The name without its legal form, the ID, and our number, wherever a person can type.
        var form = ProposalForm.Ready(made).Say(2, "description", $"Valve from {world.Two.Code.ToLowerInvariant()}");
        form.Text = "Our partner secret trading has these in stock.";
        form.PaymentTerms = $"As in {number}";
        form.Terms = [("Hidden Supplies FZE", "Delivers.")];
        var preview = await OkAsync(PreviewingAsync(world, made, form));
        Messages(preview, "warnings").ShouldBe(
        [
            "A supplier that was asked for this RFQ is named in the message, the terms \"Hidden Supplies FZE\" and the wording of item 2. The customer would read it.",
            "Your own number of the RFQ stands in the payment terms. The customer knows its RFQ by its own number.",
        ]);
        preview.GetRawText().ShouldNotContain(world.One.Code);

        // It is no reason not to save it, and one to ask before it goes.
        var saved = await OkAsync(SavingAsync(world, made, form));
        CodesOf(saved, "warnings").ShouldBe(["names_supplier", "names_rfq"]);
        form = ProposalForm.Of(saved);
        form.Way = "SAP Ariba";
        var asked = await RefusedAsync(MarkingAsync(world, saved, form), HttpStatusCode.Conflict, "proposal.needs_acknowledgement");
        asked.Text("detail").ShouldBe(string.Join(' ', Messages(preview, "warnings")));

        // A supplier whose own make is offered: the customer reads that name anyway.
        var make = ProposalForm.Ready(made).Say(1, "manufacturer", world.One.Name).Say(1, "description", $"Breather of {world.One.Name}");
        CodesOf(await OkAsync(PreviewingAsync(world, made, make)), "warnings").ShouldBeEmpty();

        // Words that only look like it are no name.
        var innocent = ProposalForm.Ready(made);
        innocent.Text = "Secretive trading conditions, hidden costs and supplies of all kinds.";
        CodesOf(await OkAsync(PreviewingAsync(world, made, innocent)), "warnings").ShouldBeEmpty();
    }

    // ---- what nobody finds in it -----------------------------------------------------------------------------------------------------------------

    /// <summary>Of a person who holds the right to proposals and none of the others: whoever talks to customers need not know what is earned.</summary>
    [Fact]
    public async Task Whoever_sees_only_proposals_learns_nothing_of_costs_profit_or_suppliers()
    {
        var (world, rfq, comparison, sheet, made) = await OfferedAsync(platform);
        var seller = await QuotationKit.PersonAsync(world.Quoted, Offering());
        await MarkAsync(world, made);
        var revised = await OkAsync(RevisingAsync(world, await ProposalAsync(world, made)));
        var form = ProposalForm.Ready(revised);

        var answers = new Dictionary<string, JsonElement>();
        foreach (var path in new[] { Proposals, ProposalKit.At(made), $"{ProposalKit.At(made)}?revision=0", $"{Proposals}/rfq-options?ids={rfq.Id()}", $"{Proposals}/rfq-options?proposed=true" })
        {
            answers[path] = await QuotationKit.ReadAsync(seller, world.Quoted, path);
        }

        answers["preview"] = await OkAsync(seller.PostAsync($"{ProposalKit.At(made)}/preview", form.Body(), world.Company, world.Branch));
        answers["saved"] = await OkAsync(seller.PutAsync(ProposalKit.At(made), form.Body(), world.Company, world.Branch));
        foreach (var (path, answer) in answers)
        {
            HoldsNothingOfOurs(answer, path);
            var text = answer.GetRawText();
            foreach (var secret in new[] { world.One.Code, world.One.Name, world.Two.Code, world.Two.Name, comparison.Text("number")!, sheet.Text("number")! })
            {
                text.ShouldNotContain(secret, Case.Insensitive, path);
            }
        }

        answers[ProposalKit.At(made)].GetProperty("chain").EnumerateArray().Select(step => step.Text("kind")).ShouldBe(["proposal"], "they learn of no record they may not see");
        foreach (var path in new[] { Sheets, CostSheetKit.At(sheet), Comparisons, ComparisonKit.At(comparison), QuotationKit.Quotations })
        {
            await RefusedAsync(seller.GetAsync(path, world.Company, world.Branch), HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // The cost sheet is being worked on again: its new total is nobody's to read here before it is approved.
        CodesOf(answers["preview"], "problems").ShouldBe(["cost_sheet_open"]);
        Sums(answers["preview"]).ShouldBe((null, null, null));
        Prices(answers["preview"]).ShouldAllBe(price => price.UnitPrice == null && price.Amount == null);
        answers[Proposals].GetProperty("items").EnumerateArray().Single().IsNull("total").ShouldBeTrue();
        Sums(answers[$"{ProposalKit.At(made)}?revision=0"]).ShouldBe((2940.30m, 147.02m, 3087.32m), "what the customer has stays readable");
    }

    /// <summary>The two files as they go out, every part of them: not only what a page shows.</summary>
    [Fact]
    public async Task The_customers_files_say_what_is_offered_and_nothing_that_is_ours()
    {
        var world = await ProposalKit.SetUpAsync(platform);
        var (rfq, comparison, sheet) = await ApprovedAsync(world, side: Side);
        var made = await OfferAsync(world, rfq);
        var number = made.Text("number")!;

        // Looked at first, with something that is only being typed: marked as a draft, and nothing of it is kept.
        var typing = ProposalForm.Ready(made).Say(1, "description", "Breather being typed");
        var (draftName, draft) = await DocumentAsync(world, PreviewDocumentAsync(world, made, "pdf", typing), Pdf);
        draftName.ShouldBe($"{number}-draft.pdf");
        (await WordsAsync(Pdf, draft)).ShouldContain("Breather being typed");
        (await WordsAsync(Pdf, draft)).ShouldContain("Draft");
        (await WordsAsync(Pdf, (await DocumentAsync(world, PreviewDocumentAsync(world, made, "pdf"), Pdf)).Content)).ShouldNotContain("being typed");
        FilesOf(await ProposalAsync(world, made)).ShouldBeEmpty();
        await RefusedAsync(PreviewDocumentAsync(world, made, "docx"), HttpStatusCode.BadRequest, "proposal.unknown_format", "format");

        var form = ProposalForm.Ready(made).Say(1, "manufacturer", "Comem").Say(1, "part_number", "LA-2");
        form.PaymentTerms = "30 days after delivery";
        form.Terms = [("Warranty", "Twelve months from delivery.")];
        form.Way = "SAP Ariba";
        var sent = await OkAsync(MarkingAsync(world, made, form));

        var files = FilesOf(sent, "document");
        files.Select(file => (file.Text("fileName"), file.Text("contentType"), file.GetProperty("revision").GetInt32(), file.Flag("canRemove"))).ShouldBe([($"{number}.pdf", Pdf, 0, false), ($"{number}.xlsx", Xlsx, 0, false)]);
        foreach (var file in files)
        {
            var type = file.Text("contentType")!;
            var (name, content) = await DocumentAsync(world, world.Buyer.GetAsync(FileAt(sent, file), world.Company, world.Branch), type);
            name.ShouldBe(file.Text("fileName"));
            file.GetProperty("sizeBytes").GetInt64().ShouldBe(content.Length);

            var words = await WordsAsync(type, content);
            foreach (var said in new[]
            {
                number, QuotationKit.CustomerName, Side.BuyerName, QuotationKit.CustomerRfqNumber, "00010", "7000451", "BREATHER, OLTC", "Comem", "LA-2", "VALVE, RELIEF, 36", "GASKET, FLANGE",
                "30 days after delivery", "Habshan", "Warranty", "Twelve months from delivery.", "USD",
            })
            {
                words.ShouldContain(said, Case.Sensitive, name);
            }

            words.ShouldNotContain("Draft", Case.Sensitive, name);

            // Everything there is in the file, shown or not.
            var whole = Whole(type, content);
            string[] ours =
            [
                rfq.Text("number")!, comparison.Text("number")!, sheet.Text("number")!, world.One.Code, world.One.Name, world.Two.Code, world.Two.Name, "Secret Trading", "Hidden Supplies", .. QuotationKit.SecretWords,
                "First Maker", "Second Maker", "Shared Maker", world.Buyer.Username, "Shipping", "Profit", "Charge", "Cost", .. InnerAmounts,
            ];
            foreach (var secret in ours)
            {
                words.ShouldNotContain(secret, Case.Insensitive, name);
                whole.ShouldNotContain(secret, Case.Insensitive, name);
            }

            // Once it has gone, the document is that very file.
            var (again, same) = await DocumentAsync(world, PreviewDocumentAsync(world, sent, type == Pdf ? "pdf" : "xlsx"), type);
            (again, same.SequenceEqual(content)).ShouldBe((name, true));
        }

        // The numbers of the Excel file are numbers, to be worked with.
        var book = (await QuotationKit.LoadAsync("x.xlsx", Xlsx, (await DocumentAsync(world, PreviewDocumentAsync(world, sent, "xlsx"), Xlsx)).Content)).Sheets[0];
        var amounts = book.Rows.SelectMany(row => row).Select(cell => cell.Number).OfType<decimal>().ToList();
        foreach (var amount in new[] { 15.73m, 157.30m, 1331m, 2662m, 2.42m, 121m, 2940.30m, 147.02m, 3087.32m })
        {
            amounts.ShouldContain(amount);
        }
    }

    [Fact]
    public async Task Each_act_needs_its_own_right_and_another_branch_does_not_know_it_is_there()
    {
        var (world, rfq, _, _, made) = await OfferedAsync(platform);
        var url = ProposalKit.At(made);
        var body = ProposalForm.Ready(made).Body();
        var version = made.Version();
        var everything = Offering();

        // Whoever holds every right but one can do everything but that.
        foreach (var (right, asking) in Acts())
        {
            var nearly = await QuotationKit.PersonAsync(world.Quoted, [.. everything.Where(held => held != $"{ProposalKit.Page}.{right}")]);
            await RefusedAsync(asking(nearly, world.Branch), HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // Somebody who works in another branch of the same company may do all of it there, and finds nothing here.
        var elsewhere = await AdminPerson.CreateAsync(platform, everything);
        elsewhere.UseCompany(world.Company, allBranches: false);
        elsewhere.AddBranch(world.Company, world.Quoted.OtherBranch);
        foreach (var (_, asking) in Acts().Skip(3))
        {
            await RefusedAsync(asking(elsewhere, world.Quoted.OtherBranch), HttpStatusCode.NotFound, "proposal.not_found");
        }

        await RefusedAsync(elsewhere.PostAsync(Proposals, new { rfqId = rfq.Id() }, world.Company, world.Quoted.OtherBranch), HttpStatusCode.BadRequest, "proposal.rfq_unavailable", "rfqId");
        (await (await elsewhere.GetAsync(Proposals, world.Company)).ReadJsonAsync()).GetProperty("totalCount").GetInt32().ShouldBe(0);
        (await (await elsewhere.GetAsync($"{Proposals}/rfq-options?ids={rfq.Id()}", world.Company)).ReadJsonAsync()).GetArrayLength().ShouldBe(0);

        // Nothing of all that was done.
        (await ProposalAsync(world, made)).ShouldBeTheSameRecordAs(made);

        (string Right, Func<AdminPerson, long, Task<HttpResponseMessage>> Asking)[] Acts() =>
        [
            ("export", (who, branch) => who.GetAsync($"{Proposals}/export?format=xlsx", world.Company, branch)),
            ("print", (who, branch) => who.GetAsync($"{Proposals}/print", world.Company, branch)),
            ("create", (who, branch) => who.PostAsync(Proposals, new { rfqId = rfq.Id() }, world.Company, branch)),
            ("view", (who, branch) => who.GetAsync(url, world.Company, branch)),
            ("view", (who, branch) => who.PostAsync($"{url}/document?format=pdf", null, world.Company, branch)),
            ("view", (who, branch) => who.GetAsync($"{url}/files/1", world.Company, branch)),
            ("edit", (who, branch) => who.PostAsync($"{url}/preview", body, world.Company, branch)),
            ("edit", (who, branch) => who.PutAsync(url, body, world.Company, branch)),
            ("edit", (who, branch) => who.PostAsync($"{url}/files", new { fileIds = new[] { 1 } }, world.Company, branch)),
            ("edit", (who, branch) => who.DeleteAsync($"{url}/files/1", world.Company, branch)),
            ("edit", (who, branch) => who.PostAsync($"{url}/revisions", new { version, changeNote = "More" }, world.Company, branch)),
            ("edit", (who, branch) => who.DeleteAsync($"{url}/revisions/1?version={version}", world.Company, branch)),
            ("send", (who, branch) => who.PostAsync($"{url}/send", body, world.Company, branch)),
            ("send", (who, branch) => who.PostAsync($"{url}/mark-sent", Bodied(ProposalForm.Ready(made), "way", "SAP Ariba"), world.Company, branch)),
            ("finalise", (who, branch) => who.PostAsync($"{url}/finalise", new { version }, world.Company, branch)),
            ("finalise", (who, branch) => who.PostAsync($"{url}/not-accepted", new { version, reason = "Too dear" }, world.Company, branch)),
            ("reopen", (who, branch) => who.PostAsync($"{url}/reopen", new { version, reason = "They called" }, world.Company, branch)),
            ("delete", (who, branch) => who.DeleteAsync(url, world.Company, branch)),
            ("restore", (who, branch) => who.PostAsync($"{url}/restore", null, world.Company, branch)),
        ];
    }

    // ---- files ------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Files_are_put_in_for_our_own_people_and_taken_away_again_until_the_end()
    {
        var (world, _, _, _, made) = await OfferedAsync(platform);

        // Judged by its bytes, whatever it is called.
        using (var refused = await UploadingAsync(world, "drawing.pdf", Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>")))
        {
            await refused.ProblemAsync(HttpStatusCode.BadRequest);
        }

        var drawing = await UploadAsync(world, "Drawing for the valve.pdf", Order);
        var note = await UploadAsync(world, "Note.pdf", Order);
        var theirs = await UploadAsync(world, "Theirs.pdf", Order, await QuotationKit.PersonAsync(world.Quoted, Offering()));
        (drawing.Text("kind"), drawing.IsNull("revision"), drawing.Flag("canRemove")).ShouldBe(("person", true, true));
        await RefusedAsync(AddingFilesAsync(world, made, drawing.Id(), theirs.Id()), HttpStatusCode.BadRequest, "proposal.file_not_found", "fileIds");
        await RefusedAsync(AddingFilesAsync(world, made), HttpStatusCode.BadRequest, "validation_failed", "fileIds");

        JsonElement added = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => added = await OkAsync(AddingFilesAsync(world, made, drawing.Id(), note.Id())));
        entries.ShouldHaveSingleItem().Description.ShouldBe($"Added 2 files to proposal '{made.Text("number")}'");
        Logged(entries).ShouldNotContain("Drawing");
        FilesOf(added).Select(file => (file.Text("fileName"), file.Text("kind"), file.GetProperty("revision").GetInt32(), file.Flag("canRemove"))).ShouldBe([("Drawing for the valve.pdf", "person", 0, true), ("Note.pdf", "person", 0, true)]);
        added.Version().ShouldNotBe(made.Version());

        var (name, content) = await DocumentAsync(world, world.Buyer.GetAsync(FileAt(added, drawing), world.Company, world.Branch), Pdf);
        (name, content.SequenceEqual(Order)).ShouldBe(("Drawing for the valve.pdf", true));

        entries = await ActivityWatch.DuringAsync(platform, async () => added = await OkAsync(world.Buyer.DeleteAsync(FileAt(added, note), world.Company, world.Branch)));
        entries.ShouldHaveSingleItem().Description.ShouldBe($"Removed a file from proposal '{made.Text("number")}'");
        FilesOf(added).ShouldHaveSingleItem();
        await RefusedAsync(world.Buyer.GetAsync(FileAt(added, note), world.Company, world.Branch), HttpStatusCode.NotFound, "proposal_file.not_found");
        await RefusedAsync(world.Buyer.DeleteAsync(FileAt(added, note), world.Company, world.Branch), HttpStatusCode.NotFound, "proposal_file.not_found");

        // The customer is sent the proposal and nothing else; what was sent stays where it is.
        var sent = await MarkAsync(world, added);
        FilesOf(sent).Select(file => file.Text("kind")).ShouldBe(["person", "document", "document"]);
        await RefusedAsync(world.Buyer.DeleteAsync(FileAt(sent, FilesOf(sent, "document")[0]), world.Company, world.Branch), HttpStatusCode.Conflict, "proposal.file_stays");

        // Somebody who may only say how it ended can give the customer's order; somebody who may only look can give nothing.
        var closer = await QuotationKit.PersonAsync(world.Quoted, $"{ProposalKit.Page}.view", $"{ProposalKit.Page}.finalise");
        (await UploadAsync(world, "Order.pdf", Order, closer)).Text("kind").ShouldBe("person");
        using (var refused = await UploadingAsync(world, "Order.pdf", Order, await QuotationKit.PersonAsync(world.Quoted, $"{ProposalKit.Page}.view")))
        {
            await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // After the end nothing is put in or taken away.
        var ended = await OkAsync(FinalisingAsync(world, sent));
        FilesOf(ended).ShouldAllBe(file => !file.Flag("canRemove"));
        var late = await UploadAsync(world, "Late.pdf", Order);
        await RefusedAsync(AddingFilesAsync(world, ended, late.Id()), HttpStatusCode.Conflict, "proposal.closed");
        await RefusedAsync(world.Buyer.DeleteAsync(FileAt(ended, drawing), world.Company, world.Branch), HttpStatusCode.Conflict, "proposal.closed");
    }

    // ---- deleted, listed and logged -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_deleted_one_leaves_the_RFQ_free_for_another_and_comes_back_only_while_there_is_none()
    {
        var (world, rfq, _, sheet, first) = await OfferedAsync(platform);
        var url = ProposalKit.At(first);

        // Its cost sheet cannot go before it, and that is said at once: nobody takes an approval back for nothing.
        (await RefusedAsync(world.Buyer.DeleteAsync(CostSheetKit.At(sheet), world.Company, world.Branch), HttpStatusCode.Conflict, "cost_sheet.in_use")).Text("detail")
            .ShouldBe($"Proposal {first.Text("number")} was made from {sheet.Text("number")}. Delete the proposal first.");

        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));
        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));
        await RefusedAsync(world.Buyer.GetAsync(url, world.Company, world.Branch), HttpStatusCode.NotFound, "proposal.not_found");
        await RefusedAsync(SavingAsync(world, first, ProposalForm.Of(first)), HttpStatusCode.NotFound, "proposal.not_found");
        var deleted = await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{url}?includeDeleted=true");
        (deleted.Flag("isDeleted"), Shown(deleted).Flag("isChangeable"), Shown(deleted).Flag("canBeSent"), Sums(deleted).Total).ShouldBe((true, false, false, 2940.30m));
        (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Proposals}?status=deleted")).GetProperty("items").EnumerateArray().Single().Text("number").ShouldBe(first.Text("number"));

        // It does not come back without the cost sheet its prices are from.
        await OkAsync(TakingBackAsync(world, await SheetAsync(world, sheet)));
        await GoneAsync(world.Buyer.DeleteAsync(CostSheetKit.At(sheet), world.Company, world.Branch));
        await RefusedAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch), HttpStatusCode.Conflict, "proposal.cost_sheet_deleted");
        await OkAsync(world.Buyer.PostAsync($"{CostSheetKit.At(sheet)}/restore", null, world.Company, world.Branch));
        var restored = await OkAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch));
        (restored.Flag("isDeleted"), restored.Text("status"), Shown(restored).Flag("isChangeable"), CodesOf(restored, "problems").Single()).ShouldBe((false, "draft", true, "cost_sheet_open"));

        // Nor beside another, whose number is a new one.
        await ApproveAsync(world, await SheetAsync(world, sheet));
        await GoneAsync(world.Buyer.DeleteAsync(url, world.Company, world.Branch));
        var second = await OfferAsync(world, rfq);
        second.Text("number").ShouldBe($"PRP-{Year}-00002");
        var problem = await RefusedAsync(world.Buyer.PostAsync($"{url}/restore", null, world.Company, world.Branch), HttpStatusCode.Conflict, "proposal.already_there");
        problem.FieldErrors("rfqId").Single().ShouldBe($"{rfq.Text("number")} already has proposal {second.Text("number")}. Open that one.");

        // One that a customer has been sent stays.
        var sent = await MarkAsync(world, second);
        await RefusedAsync(world.Buyer.DeleteAsync(ProposalKit.At(sent), world.Company, world.Branch), HttpStatusCode.Conflict, "proposal.was_sent");

        static async Task GoneAsync(Task<HttpResponseMessage> deleting)
        {
            using var response = await deleting;
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
        }
    }

    [Fact]
    public async Task The_list_is_searched_and_filtered_and_comes_out_as_it_is_shown()
    {
        var (world, rfq, _, _, made) = await OfferedAsync(platform);
        var first = await OkAsync(FinalisingAsync(world, await MarkAsync(world, made), "PO 4500012345", "2026-12-01"));
        var (other, _, _) = await ApprovedAsync(world, "Switchgear for the north");
        var second = await OfferAsync(world, other);

        await ShownAsync(string.Empty, first, second);
        await ShownAsync("?sortBy=createdAt&sortDirection=desc", second, first);
        await ShownAsync("?status=draft", second);
        await ShownAsync("?status=sent");
        await ShownAsync("?status=finalised", first);
        await ShownAsync("?status=not_accepted");
        await ShownAsync("?search=switchgear", second);
        await ShownAsync("?search=4500012345", first);
        await ShownAsync($"?search={rfq.Text("number")}", first);
        await ShownAsync($"?search={QuotationKit.CustomerRfqNumber}&sortBy=number&sortDirection=asc", first, second);
        await ShownAsync("?search=gulf%20gas&sortBy=rfq&sortDirection=desc", second, first);
        await ShownAsync($"?rfqId={other.Id()}", second);
        await ShownAsync($"?customerId={world.Quoted.Customer}&sortBy=sentAt&sortDirection=desc", first, second);
        await ShownAsync("?sortBy=sentAt&sortDirection=asc", first, second);
        await ShownAsync("?customerId=1");
        await RefusedAsync(world.Buyer.GetAsync($"{Proposals}?status=approved", world.Company, world.Branch), HttpStatusCode.BadRequest, "validation_failed");

        var rows = (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Proposals}?sortBy=number&sortDirection=asc")).GetProperty("items").EnumerateArray().ToArray();
        rows.Select(row => (row.Text("status"), row.Text("sending"), Number(row, "total"), row.Text("currency"), row.Text("customerRfqNumber"), row.IsNull("sentAt"), row.IsNull("repliedAt")))
            .ShouldBe([("finalised", "another_way", 2940.30m, "USD", QuotationKit.CustomerRfqNumber, false, true), ("draft", "not_sent", 2940.30m, "USD", QuotationKit.CustomerRfqNumber, true, true)]);

        var (_, content) = await DocumentAsync(world, world.Buyer.GetAsync($"{Proposals}/export?format=xlsx&sortBy=number&sortDirection=asc", world.Company, world.Branch), Xlsx);
        var sheet = (await QuotationKit.LoadAsync("x.xlsx", Xlsx, content)).Sheets[0];
        var header = sheet.Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == "Proposal");
        sheet.Rows[header + 1].Select(cell => cell.Text).Take(8).ShouldBe([first.Text("number"), "Original", rfq.Text("number"), "Transformers", $"{first.Text("customerCode")} · {QuotationKit.CustomerName}", QuotationKit.CustomerRfqNumber, "2940.3", "USD"]);
        (sheet.Rows[header + 1][10].Text, sheet.Rows[header + 2][8].Text, sheet.Rows[header + 2][10].Text).ShouldBe(("Finalised", string.Empty, "Draft"));

        using var print = await world.Buyer.GetAsync($"{Proposals}/print", world.Company, world.Branch);
        (print.StatusCode, print.Content.Headers.ContentType?.MediaType, print.Content.Headers.ContentDisposition?.DispositionType).ShouldBe((HttpStatusCode.OK, Pdf, null), "it is shown, not saved");

        async Task ShownAsync(string query, params JsonElement[] proposals) =>
            (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Proposals}{query}")).GetProperty("items").EnumerateArray().Select(row => row.Text("number")).ShouldBe(proposals.Select(one => one.Text("number")), query);
    }

    [Fact]
    public async Task What_a_proposal_starts_with_is_chosen_beside_the_other_settings_and_logged()
    {
        var world = await ProposalKit.SetUpAsync(platform);
        var settings = await QuotationKit.ReadAsync(world.Quoted.Creator, world.Quoted, QuotationKit.RfqSettings);
        var start = settings.GetProperty("proposals");
        (Number(start, "vatPercent"), start.IsNull("subject"), start.IsNull("body"), start.Text("defaultSubject")).ShouldBe((5m, true, true, "Proposal {number} for {yourRfq}"));

        var entries = await ActivityWatch.DuringAsync(platform, async () => settings = await SaveAsync(new { vatPercent = (decimal?)8.25m, subject = "Offer {number}", body = "Hello {contact},\n\nhere is {number}.\n\n{company}" }));
        var entry = entries.ShouldHaveSingleItem();
        entry.Type.ShouldBe("ModifySettings");
        entry.Description.ShouldContain("Chose the VAT a proposal starts with: 8.25%");
        entry.Description.ShouldContain("Changed the text of the mail to customers");
        (settings.GetProperty("approverRoleId").GetInt64(), settings.GetProperty("costSheetApproverRoleId").GetInt64()).ShouldBe((world.Quoted.Role, world.Role), "what is not named stays");

        var (rfq, _, _) = await ApprovedAsync(world, side: Side);
        var made = await OfferAsync(world, rfq);
        (Number(Shown(made), "vatPercent"), Shown(made).Text("subject")).ShouldBe((8.25m, $"Offer {made.Text("number")}"));
        Shown(made).Text("body").ShouldNotBeNull().ShouldStartWith($"Hello {Side.BuyerName},\n\nhere is {made.Text("number")}.\n\n");

        // Left out it all stays; sent it is what it says: no VAT line, and the words of the system again.
        settings = await OkAsync(PutAsync(new { approverRoleId = world.Quoted.Role, version = settings.Version() }));
        Number(settings.GetProperty("proposals"), "vatPercent").ShouldBe(8.25m);
        entries = await ActivityWatch.DuringAsync(platform, async () => settings = await SaveAsync(new { vatPercent = (decimal?)null, subject = (string?)null, body = (string?)null }));
        entries.ShouldHaveSingleItem().Description.ShouldContain("Chose that a proposal starts without VAT");
        (settings.GetProperty("proposals").IsNull("vatPercent"), settings.GetProperty("proposals").IsNull("subject")).ShouldBe((true, true));
        var (next, _, _) = await ApprovedAsync(world, "Another");
        Shown(await OfferAsync(world, next)).IsNull("vatPercent").ShouldBeTrue();

        await RefusedAsync(PutAsync(Choice(new { vatPercent = (decimal?)101m, subject = "No number in it", body = (string?)null })), HttpStatusCode.BadRequest, "validation_failed", "proposals.vatPercent", "proposals.subject");

        object Choice(object proposals) => new { approverRoleId = world.Quoted.Role, proposals, version = settings.Version() };
        Task<HttpResponseMessage> PutAsync(object body) => world.Quoted.Creator.PutAsync(QuotationKit.RfqSettings, body, world.Company, world.Branch);
        Task<JsonElement> SaveAsync(object proposals) => OkAsync(PutAsync(Choice(proposals)));
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------------------

    private static async Task<JsonElement> MadeAsync(CostWorld world, string url, object body)
    {
        using var response = await world.Quoted.Creator.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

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

    /// <summary>What the window sends, with one part of it as nobody's window would.</summary>
    private static Dictionary<string, object?> Bodied(ProposalForm form, string field, object? value)
    {
        var body = JsonSerializer.SerializeToElement(form.Body()).EnumerateObject().ToDictionary(property => property.Name, property => (object?)property.Value, StringComparer.Ordinal);
        body[field] = value;
        return body;
    }

    private static string[] Messages(JsonElement answer, string list) => [.. FiguresOf(answer).GetProperty(list).EnumerateArray().Select(note => note.Text("message")!)];

    private static async Task<(string? Name, byte[] Content)> DocumentAsync(CostWorld world, Task<HttpResponseMessage> asking, string type)
    {
        using var response = await asking;
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        response.Content.Headers.ContentType?.MediaType.ShouldBe(type);
        response.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        world.ShouldNotBeNull();
        return (response.Content.Headers.ContentDisposition?.FileName?.Trim('"'), await response.Content.ReadAsByteArrayAsync(Ct));
    }

    /// <summary>What a person reads in it, blanks and line ends as one blank.</summary>
    private static async Task<string> WordsAsync(string type, byte[] content)
    {
        var loaded = await QuotationKit.LoadAsync(type == Pdf ? "x.pdf" : "x.xlsx", type, content);
        var lines = loaded.Sheets.SelectMany(sheet => sheet.Rows.SelectMany(row => row.Select(cell => cell.Text))).Concat(loaded.Pages.SelectMany(page => page.Lines));
        return string.Join(' ', string.Join(' ', lines).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Everything there is in it: every part of a workbook as it is stored, and the text and the properties of a PDF.</summary>
    private static string Whole(string type, byte[] content)
    {
        var text = new StringBuilder();
        if (type == Xlsx)
        {
            using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            foreach (var entry in zip.Entries)
            {
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);

                // The measures of columns and rows are numbers that mean nothing here.
                text.AppendLine(entry.FullName).AppendLine(entry.FullName.Contains("worksheets/", StringComparison.Ordinal) || entry.FullName.EndsWith("sharedStrings.xml", StringComparison.Ordinal) ? Contents(reader.ReadToEnd()) : reader.ReadToEnd());
            }

            return text.ToString();
        }

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(content);
        foreach (var page in pdf.GetPages())
        {
            text.AppendLine(string.Join(' ', page.GetWords().Select(word => word.Text)));
        }

        return text.AppendLine(CultureInfo.InvariantCulture, $"{pdf.Information.Title} {pdf.Information.Author} {pdf.Information.Subject} {pdf.Information.Keywords} {pdf.Information.Creator} {pdf.Information.Producer}").ToString();
    }

    /// <summary>The values and the formulas of a part of a workbook, without its measures.</summary>
    private static string Contents(string xml) => string.Join('\n', System.Xml.Linq.XDocument.Parse(xml).Descendants().Where(element => !element.HasElements).Select(element => element.Value).Where(value => value.Length > 0));

    /// <summary>No field of the answer, however deep, is one for a supplier, a cost, a charge or a profit; and no number in it is one of theirs, unless it is what identifies something.</summary>
    private static void HoldsNothingOfOurs(JsonElement answer, string where)
    {
        var amounts = InnerAmounts.Select(amount => decimal.Parse(amount, NumberStyles.Number, CultureInfo.InvariantCulture)).ToHashSet();
        Look(answer, string.Empty);

        void Look(JsonElement element, string name)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                    {
                        foreach (var word in new[] { "supplier", "cost", "charge", "profit", "margin", "reason" })
                        {
                            // Why a proposal was not accepted or reopened is its own.
                            (property.Name.Contains(word, StringComparison.OrdinalIgnoreCase) && property.Name is not ("notAcceptedReason" or "reopenReason")).ShouldBeFalse($"{where}: {property.Name}");
                        }

                        Look(property.Value, property.Name);
                    }

                    break;
                case JsonValueKind.Array:
                    foreach (var one in element.EnumerateArray())
                    {
                        Look(one, name);
                    }

                    break;
                case JsonValueKind.Number when !name.EndsWith("Id", StringComparison.Ordinal) && name is not ("id" or "version" or "sizeBytes"):
                    amounts.ShouldNotContain(element.GetDecimal(), $"{where}: {name}");
                    break;
            }
        }
    }
}
