using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.QuotationKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What suppliers quote for an RFQ (docs/adr/0067), put in by hand and asked again, through real HTTP on the real databases: one quotation for each supplier of an RFQ, numbered by the company, in the RFQ's
/// branch; versions that keep what was asked and what was answered; and who may see and do what.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class SupplierQuotationsTests(PlatformFixture platform)
{
    private static readonly byte[] Pdf = SampleFiles.Pdf(["Quotation 4711", "Breather 12.50 USD"]);

    private static string Page => PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Page;

    private static string Logged(IEnumerable<Seen> entries) => JsonSerializer.Serialize(entries.Select(entry => new { entry.Description, entry.Old, entry.New, entry.Metadata }));

    // ---- put in by hand --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_quotation_is_put_in_by_hand_for_an_approved_RFQ_and_keeps_what_was_asked_beside_what_was_answered()
    {
        var world = await SetUpAsync(platform);
        var draft = await DraftRfqAsync(world, title: "Not approved yet");
        var rfq = await ApprovedRfqAsync(world);
        var number = rfq.Text("number")!;

        // Only an RFQ that is approved or sent is offered, and every supplier the person may see, by ID and name.
        var rfqs = await ReadAsync(world.Buyer, world, $"{Quotations}/rfq-options");
        rfqs.EnumerateArray().Select(option => option.Text("number")).ShouldBe([number]);
        rfqs.EnumerateArray().ShouldNotContain(option => option.Id() == draft.Id());
        var offered = await ReadAsync(world.Buyer, world, $"{Quotations}/supplier-options?rfqId={rfq.Id()}&search={world.One.Code}");
        var option = offered.EnumerateArray().Single();
        (option.Text("code"), option.Text("name"), option.Flag("wasAsked"), option.IsNull("quotationId")).ShouldBe((world.One.Code, world.One.Name, false, true));

        // A supplier that was not written to was asked in some way the application does not know, so everything the RFQ asks for is there.
        var start = await ReadAsync(world.Buyer, world, $"{Quotations}/draft?rfqId={rfq.Id()}&supplierId={world.One.Id}");
        start.Flag("wasAsked").ShouldBeFalse();
        LinesOf(start).Select(line => (line.GetProperty("number").GetInt32(), line.Text("description"))).ShouldBe([(1, "BREATHER, OLTC"), (2, "VALVE, RELIEF, 36"), (3, "GASKET, FLANGE")]);

        // It belongs to the RFQ's branch, so the person need not have selected one.
        var ids = LinesOf(start).Select(line => line.GetProperty("rfqLineId").GetInt64()).ToArray();
        JsonElement made = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () =>
        {
            using var response = await world.Buyer.PostAsync(
                Quotations,
                new
                {
                    rfqId = rfq.Id(),
                    supplierId = world.One.Id,
                    supplierReference = "  Q-4711 ",
                    validUntil = "2027-03-31",
                    remarks = "Payment 30 days.",
                    lines = new object[]
                    {
                        new { rfqLineId = ids[0], unitPrice = 12.5, currency = "usd", deliveryDays = 14, countryOfOrigin = "Italy", offeredManufacturer = "Shared Maker", offeredPartNumber = "SM-1", remarks = "From stock" },
                        new { rfqLineId = ids[1], unitPrice = 100, currency = "EUR" },
                    },
                },
                world.Company);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            made = await response.ReadJsonAsync();
            response.Headers.Location!.ToString().ShouldEndWith($"/supplier-quotations/{made.Id()}");
        });

        made.Text("number").ShouldBe($"SQ-{TimeProvider.System.GetUtcNow():yy}-00001");
        (made.Text("status"), made.Text("source"), made.GetProperty("latestRevision").GetInt32()).ShouldBe(("new", "person", 0));
        (made.Text("rfqNumber"), made.Text("supplierCode"), made.Text("supplierName")).ShouldBe((number, world.One.Code, world.One.Name));
        (made.GetProperty("branchId").GetInt64(), made.Text("createdByName")).ShouldBe((world.Branch, $"Test {world.Buyer.Username}"));
        made.IsNull("receivedAt").ShouldBeFalse();
        made.Flag("canReviseAndSend").ShouldBeTrue();

        var version = VersionOf(made, 0);
        (version.Text("sending"), version.Text("supplierReference"), version.Text("validUntil"), version.Text("remarks")).ShouldBe(("recorded", "Q-4711", "2027-03-31", "Payment 30 days."));
        (version.Flag("isAnswered"), version.Flag("canAnswer"), version.Flag("canSend"), version.Flag("canRemove")).ShouldBe((true, true, false, false));
        (version.Text("currency"), version.Text("deliveryTerms"), version.IsNull("subject")).ShouldBe(("USD", "DDU", true));
        var first = LinesOf(version)[0];
        (first.GetProperty("quantity").GetDecimal(), first.Text("unitCode"), first.Text("requiredDate")).ShouldBe((10, "EA", "2027-03-01"));
        (first.GetProperty("unitPrice").GetDecimal(), first.Text("currency"), first.GetProperty("deliveryDays").GetInt32(), first.Text("countryOfOrigin"), first.Text("offeredManufacturer"), first.Text("offeredPartNumber"), first.Text("remarks"))
            .ShouldBe((12.5m, "USD", 14, "Italy", "Shared Maker", "SM-1", "From stock"));
        LinesOf(version)[2].IsNull("unitPrice").ShouldBeTrue();
        version.GetProperty("totals").EnumerateArray().Select(total => (total.Text("currency"), total.GetProperty("amount").GetDecimal())).ShouldBe([("EUR", 400m), ("USD", 125m)], ignoreOrder: true);

        // The log says who and what kind of thing, and neither the supplier's name nor a price.
        entries.ShouldContain(entry => entry.Entity == "SupplierQuotation" && entry.RecordId == made.Id().ToString(CultureInfo.InvariantCulture));
        entries.ShouldAllBe(entry => entry.BranchId == world.Branch && entry.CompanyId == world.Company && entry.UserId == world.Buyer.UserId);
        foreach (var kept in (string[])["Secret Trading", "12.5", "Q-4711", "Payment 30", .. SecretWords])
        {
            Logged(entries).ShouldNotContain(kept, Case.Insensitive);
        }

        // The list shows it with what its prices come to, and how many of the items have one.
        var row = (await ReadAsync(world.Buyer, world, Quotations)).GetProperty("items").EnumerateArray().Single();
        (row.Text("number"), row.Text("rfqNumber"), row.Text("supplierCode"), row.Text("supplierName"), row.Text("status")).ShouldBe((made.Text("number"), number, world.One.Code, world.One.Name, "new"));
        (row.GetProperty("itemCount").GetInt32(), row.GetProperty("pricedCount").GetInt32(), row.GetProperty("totals").GetArrayLength()).ShouldBe((3, 2, 2));

        // A supplier has one quotation for an RFQ: the next is told where to put it.
        using (var second = await world.Buyer.PostAsync(Quotations, new { rfqId = rfq.Id(), supplierId = world.One.Id }, world.Company, world.Branch))
        {
            var problem = await second.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.already_there");
            problem.FieldErrors("supplierId").Single().ShouldContain(made.Text("number")!);
        }

        (await ReadAsync(world.Buyer, world, $"{Quotations}/draft?rfqId={rfq.Id()}&supplierId={world.One.Id}")).Text("existingNumber").ShouldBe(made.Text("number"));
        (await AddAsync(world, rfq, world.Two)).Text("number").ShouldBe($"SQ-{TimeProvider.System.GetUtcNow():yy}-00002");
    }

    [Fact]
    public async Task What_cannot_be_put_in_is_refused_with_the_field_that_is_wrong()
    {
        var world = await SetUpAsync(platform);
        var draft = await DraftRfqAsync(world);
        var rfq = await ApprovedRfqAsync(world);
        var line = LinesOf(await ReadAsync(world.Buyer, world, $"{Quotations}/draft?rfqId={rfq.Id()}&supplierId={world.One.Id}"))[0].GetProperty("rfqLineId").GetInt64();

        await RefusedAsync(new { rfqId = draft.Id(), supplierId = world.One.Id }, HttpStatusCode.BadRequest, "supplier_quotation.rfq_unavailable", "rfqId");
        await RefusedAsync(new { rfqId = rfq.Id(), supplierId = 1L }, HttpStatusCode.BadRequest, "supplier_quotation.supplier_unavailable", "supplierId");
        await RefusedAsync(new { }, HttpStatusCode.BadRequest, "validation_failed", "rfqId", "supplierId");
        await RefusedAsync(new { rfqId = rfq.Id(), supplierId = world.One.Id, lines = new object[] { new { rfqLineId = line, unitPrice = -1 } } }, HttpStatusCode.BadRequest, "validation_failed");
        await RefusedAsync(new { rfqId = rfq.Id(), supplierId = world.One.Id, lines = new object[] { new { rfqLineId = line, unitPrice = 5, currency = "dollars" } } }, HttpStatusCode.BadRequest, "validation_failed");
        await RefusedAsync(new { rfqId = rfq.Id(), supplierId = world.One.Id, lines = new object[] { new { rfqLineId = 1, unitPrice = 5 } } }, HttpStatusCode.Conflict, "supplier_quotation.lines_changed");
        await RefusedAsync(new { rfqId = rfq.Id(), supplierId = world.One.Id, fileIds = new[] { 1L } }, HttpStatusCode.BadRequest, "supplier_quotation.file_unavailable", "fileIds");

        // Nothing of the refusals was kept, and no number was used up.
        (await ReadAsync(world.Buyer, world, Quotations)).GetProperty("totalCount").GetInt32().ShouldBe(0);
        (await AddAsync(world, rfq, world.One)).Text("number").ShouldBe($"SQ-{TimeProvider.System.GetUtcNow():yy}-00001");

        async Task RefusedAsync(object body, HttpStatusCode status, string code, params string[] fields)
        {
            using var response = await world.Buyer.PostAsync(Quotations, body, world.Company, world.Branch);
            var problem = await response.ProblemAsync(status, code);
            if (fields.Length > 0)
            {
                problem.FieldsOf().ShouldBe(fields, ignoreOrder: true);
            }
        }
    }

    [Fact]
    public async Task A_quotation_is_seen_with_its_own_right_in_the_branch_of_its_RFQ_and_by_nobody_else()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        var url = At(Quotations, quotation.Id());

        // Everybody who may open RFQs sees the suppliers' names there, and nothing of what they quote.
        var reader = await PersonAsync(world, PermissionCodes.Operations.Activity.Rfqs.Rfq.View, PermissionCodes.Operations.Activity.Rfqs.Rfq.Send);
        foreach (var path in new[] { Quotations, url, $"{url}/revision-draft", $"{url}/revisions/0/sheet?format=pdf", $"{Quotations}/rfq-options", $"{Quotations}/supplier-options?rfqId={rfq.Id()}", $"{Quotations}/export?format=xlsx" })
        {
            using var response = await reader.GetAsync(path, world.Company, world.Branch);
            await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // Somebody who may only look can look, and change nothing.
        var viewer = await PersonAsync(world, $"{Page}.view");
        (await ReadAsync(viewer, world, url)).Flag("canReviseAndSend").ShouldBeFalse();
        await ForbiddenAsync(viewer.PostAsync(Quotations, new { rfqId = rfq.Id(), supplierId = world.Two.Id }, world.Company, world.Branch));
        await ForbiddenAsync(viewer.PutAsync(url, new { versionNumber = 0, rowVersion = 1 }, world.Company, world.Branch));
        await ForbiddenAsync(viewer.PostAsync($"{url}/check", null, world.Company, world.Branch));
        await ForbiddenAsync(viewer.DeleteAsync(url, world.Company, world.Branch));
        await ForbiddenAsync(ReviseAsync(world, quotation, Again(VersionOf(quotation, 0)), by: viewer));
        await ForbiddenAsync(ReviseAsync(world, quotation, Again(VersionOf(quotation, 0)), send: true, by: viewer));
        await ForbiddenAsync(viewer.DeleteAsync($"{url}/revisions/1", world.Company, world.Branch));
        await ForbiddenAsync(UploadAsync(world, "offer.pdf", Pdf, viewer));

        // Somebody who works in another branch of the same company does not know it is there; with no branch selected each sees the branches they have.
        var elsewhere = await AdminPerson.CreateAsync(platform, Quoting());
        elsewhere.UseCompany(world.Company, allBranches: false);
        elsewhere.AddBranch(world.Company, world.OtherBranch);
        using (var hidden = await elsewhere.GetAsync(url, world.Company, world.OtherBranch))
        {
            await hidden.ProblemAsync(HttpStatusCode.NotFound, "supplier_quotation.not_found");
        }

        using (var none = await elsewhere.GetAsync(Quotations, world.Company))
        {
            (await none.ReadJsonAsync()).GetProperty("totalCount").GetInt32().ShouldBe(0);
        }

        using (var mine = await world.Buyer.GetAsync(Quotations, world.Company))
        {
            (await mine.ReadJsonAsync()).GetProperty("totalCount").GetInt32().ShouldBe(1);
        }

        // And nowhere is anything said of how to reach the supplier.
        using var read = await world.Buyer.GetAsync(url, world.Company, world.Branch);
        var text = await read.Content.ReadAsStringAsync(Ct);
        foreach (var secret in SecretWords)
        {
            text.ShouldNotContain(secret, Case.Insensitive);
        }

        static async Task ForbiddenAsync(Task<HttpResponseMessage> asking)
        {
            using var response = await asking;
            await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }
    }

    // ---- changing and checking --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_answers_are_changed_against_the_version_that_was_read_and_what_came_in_is_marked_as_checked()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m, 100m);
        var url = At(Quotations, quotation.Id());
        var version = VersionOf(quotation, 0);

        JsonElement saved = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () =>
        {
            using var response = await world.Buyer.PutAsync(
                url,
                new { versionNumber = 0, rowVersion = version.GetProperty("rowVersion").GetUInt32(), supplierReference = "A-1", lines = new object[] { new { number = 1, unitPrice = 11.75, currency = "USD" }, new { number = 2, unitPrice = 100, currency = "USD" } } },
                world.Company,
                world.Branch);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            saved = await response.ReadJsonAsync();
        });

        LinesOf(VersionOf(saved, 0))[0].GetProperty("unitPrice").GetDecimal().ShouldBe(11.75m);
        var entry = entries.ShouldHaveSingleItem();
        entry.Description.ShouldBe($"Changed the supplier's quotation number and the answers for item 1 in the original of supplier quotation '{quotation.Text("number")}'");
        Logged(entries).ShouldNotContain("11.75");

        // What was read a moment ago is no longer there to be changed.
        using (var stale = await world.Buyer.PutAsync(url, new { versionNumber = 0, rowVersion = version.GetProperty("rowVersion").GetUInt32(), supplierReference = "B" }, world.Company, world.Branch))
        {
            await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        }

        using (var unknown = await world.Buyer.PutAsync(url, new { versionNumber = 1, rowVersion = 1 }, world.Company, world.Branch))
        {
            await unknown.ProblemAsync(HttpStatusCode.NotFound, "supplier_quotation.version_not_found");
        }

        // Saving what is already there writes nothing.
        var held = VersionOf(saved, 0).GetProperty("rowVersion").GetUInt32();
        (await ActivityWatch.DuringAsync(platform, async () =>
        {
            using var same = await world.Buyer.PutAsync(url, new { versionNumber = 0, rowVersion = held, supplierReference = " A-1 " }, world.Company, world.Branch);
            same.StatusCode.ShouldBe(HttpStatusCode.OK, await same.Content.ReadAsStringAsync(Ct));
            VersionOf(await same.ReadJsonAsync(), 0).GetProperty("rowVersion").GetUInt32().ShouldBe(held);
        })).ShouldBeEmpty();

        var checking = await ActivityWatch.DuringAsync(platform, async () =>
        {
            using var response = await world.Buyer.PostAsync($"{url}/check", null, world.Company, world.Branch);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            var done = await response.ReadJsonAsync();
            (done.Text("status"), done.Text("checkedByName")).ShouldBe(("checked", $"Test {world.Buyer.Username}"));
        });
        checking.ShouldHaveSingleItem().Type.ShouldBe("CheckSupplierQuotation");
    }

    [Fact]
    public async Task Files_are_judged_by_what_they_hold_and_attached_only_by_whoever_uploaded_them()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        var url = At(Quotations, quotation.Id());

        using var uploaded = await UploadAsync(world, "Their offer.pdf", Pdf);
        uploaded.StatusCode.ShouldBe(HttpStatusCode.Created, await uploaded.Content.ReadAsStringAsync(Ct));
        var file = await uploaded.ReadJsonAsync();
        (file.Text("fileName"), file.Text("kind"), file.IsNull("versionNumber")).ShouldBe(("Their offer.pdf", "person", true));

        using (var program = await UploadAsync(world, "offer.pdf", [0x4D, 0x5A, 0x90, 0x00, 0x03]))
        {
            ((int)program.StatusCode).ShouldBeInRange(400, 422, "it says it is a PDF and is not");
        }

        // Another person who may do the same cannot put in what is not theirs.
        var colleague = await PersonAsync(world, Quoting());
        using (var theirs = await colleague.PutAsync(url, Body(quotation, file.Id()), world.Company, world.Branch))
        {
            await theirs.ProblemAsync(HttpStatusCode.BadRequest, "supplier_quotation.file_unavailable");
        }

        using (var saved = await world.Buyer.PutAsync(url, Body(quotation, file.Id()), world.Company, world.Branch))
        {
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
            quotation = await saved.ReadJsonAsync();
        }

        var attached = quotation.GetProperty("files").EnumerateArray().Single();
        (attached.Id(), attached.GetProperty("versionNumber").GetInt32(), attached.Flag("canUsePrices")).ShouldBe((file.Id(), 0, false));
        using (var download = await colleague.GetAsync($"{url}/files/{file.Id()}", world.Company, world.Branch))
        {
            download.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await download.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Pdf);
            download.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        }

        // A list that is left out leaves the files; an empty one takes them away.
        using (var untouched = await world.Buyer.PutAsync(url, new { versionNumber = 0, rowVersion = VersionOf(quotation, 0).GetProperty("rowVersion").GetUInt32(), remarks = "Later" }, world.Company, world.Branch))
        {
            quotation = await untouched.ReadJsonAsync();
            quotation.GetProperty("files").GetArrayLength().ShouldBe(1);
        }

        using (var cleared = await world.Buyer.PutAsync(url, Body(quotation), world.Company, world.Branch))
        {
            (await cleared.ReadJsonAsync()).GetProperty("files").GetArrayLength().ShouldBe(0);
        }

        using var gone = await world.Buyer.GetAsync($"{url}/files/{file.Id()}", world.Company, world.Branch);
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        static object Body(JsonElement quotation, params long[] files) =>
            new { versionNumber = 0, rowVersion = VersionOf(quotation, 0).GetProperty("rowVersion").GetUInt32(), remarks = VersionOf(quotation, 0).Text("remarks"), fileIds = files };
    }

    // ---- revisions that are only recorded ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_revision_keeps_what_was_asked_and_answered_before_it_and_the_RFQ_stays_as_it_was_approved()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m, 100m, 3m);

        // Quantity up, one item left out, one added, another day and other terms: "about all things".
        var draft = await ReadAsync(world.Buyer, world, $"{At(Quotations, quotation.Id())}/revision-draft");
        (draft.GetProperty("number").GetInt32(), draft.Text("subject")).ShouldBe((1, $"Revision 1 of our request for quotation {rfq.Text("number")}"));
        LinesOf(draft)[0].GetProperty("previousUnitPrice").GetDecimal().ShouldBe(12.5m);
        var lines = Again(VersionOf(quotation, 0));
        lines[0]["quantity"] = 25;
        lines.RemoveAt(2);
        lines.Add(new Dictionary<string, object?> { ["description"] = "SILICA GEL, SPARE", ["quantity"] = 5, ["unitId"] = world.OtherUnit });

        AddedRevisions made = default!;
        var entries = await ActivityWatch.DuringAsync(platform, async () => made = AddedRevisions.Of(await RevisedAsync(ReviseAsync(world, quotation, lines, body: "Agreed on the telephone.", replyBy: "2027-02-01", currency: "EUR"))));

        made.Made.Select(one => (one.GetProperty("number").GetInt32(), one.Flag("toBeSent"), one.Text("supplierCode"))).ShouldBe([(1, false, world.One.Code)]);
        var revised = made.Quotation;
        (revised.Text("status"), revised.GetProperty("latestRevision").GetInt32(), revised.GetProperty("versions").GetArrayLength()).ShouldBe(("revision_asked", 1, 2));
        var latest = VersionOf(revised, 1);
        (latest.Text("sending"), latest.Text("currency"), latest.Text("replyBy"), latest.Flag("canSend"), latest.Flag("canRemove"), latest.Flag("isAnswered")).ShouldBe(("recorded", "EUR", "2027-02-01", false, true, false));
        LinesOf(latest).Select(line => (line.GetProperty("number").GetInt32(), line.Text("description"), line.GetProperty("quantity").GetDecimal()))
            .ShouldBe([(1, "BREATHER, OLTC", 25m), (2, "VALVE, RELIEF, 36", 4m), (4, "SILICA GEL, SPARE", 5m)], "an item keeps its number, and the number of the one that was left out is not given to another");
        LinesOf(latest)[0].GetProperty("changes").EnumerateArray().Select(change => change.GetString()).ShouldBe(["Quantity was 10"]);
        LinesOf(latest)[1].GetProperty("changes").GetArrayLength().ShouldBe(0);
        LinesOf(latest)[2].GetProperty("changes").EnumerateArray().Select(change => change.GetString()).ShouldBe(["New item"]);
        LinesOf(latest)[2].IsNull("rfqLineId").ShouldBeTrue();
        latest.GetProperty("leftOut").EnumerateArray().Select(left => left.GetInt32()).ShouldBe([3]);
        latest.GetProperty("askedDifferently").EnumerateArray().Select(term => term.GetString()).ShouldContain(term => term!.Contains("USD", StringComparison.Ordinal));
        (LinesOf(latest)[0].GetProperty("previousUnitPrice").GetDecimal(), LinesOf(latest)[0].IsNull("unitPrice")).ShouldBe((12.5m, true));

        // What was asked and answered before is there as it was, and the RFQ too.
        var original = VersionOf(revised, 0);
        LinesOf(original).Select(line => (line.GetProperty("quantity").GetDecimal(), line.GetProperty("unitPrice").GetDecimal())).ShouldBe([(10m, 12.5m), (4m, 100m), (2m, 3m)]);
        original.Flag("canAnswer").ShouldBeFalse("it has its prices, and there is a later version");
        (await ReadAsync(world.Buyer, world, At(Rfqs, rfq.Id()))).GetProperty("lines").EnumerateArray().Select(line => line.GetProperty("quantity").GetDecimal()).ShouldBe([10m, 4m, 2m]);
        entries.Where(entry => entry.Entity == "SupplierQuotation").ShouldHaveSingleItem().Description.ShouldBe($"Recorded Revision 1 of supplier quotation '{quotation.Text("number")}'");
        Logged(entries).ShouldNotContain("Agreed on the telephone");

        // The answer to it makes the quotation new again; the total is the latest version's.
        using (var answered = await world.Buyer.PutAsync(
            At(Quotations, quotation.Id()),
            new { versionNumber = 1, rowVersion = latest.GetProperty("rowVersion").GetUInt32(), lines = new object[] { new { number = 1, unitPrice = 11, currency = "EUR" } } },
            world.Company,
            world.Branch))
        {
            answered.StatusCode.ShouldBe(HttpStatusCode.OK, await answered.Content.ReadAsStringAsync(Ct));
            (await answered.ReadJsonAsync()).Text("status").ShouldBe("new");
        }

        var row = (await ReadAsync(world.Buyer, world, Quotations)).GetProperty("items").EnumerateArray().Single();
        (row.GetProperty("latestRevision").GetInt32(), row.GetProperty("itemCount").GetInt32(), row.GetProperty("pricedCount").GetInt32()).ShouldBe((1, 3, 1));
        row.GetProperty("totals").EnumerateArray().Select(total => (total.Text("currency"), total.GetProperty("amount").GetDecimal())).ShouldBe([("EUR", 275m)]);

        // An earlier version that has its prices stays.
        using var late = await world.Buyer.PutAsync(At(Quotations, quotation.Id()), new { versionNumber = 0, rowVersion = original.GetProperty("rowVersion").GetUInt32(), remarks = "Changed after the fact" }, world.Company, world.Branch);
        await late.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.version_stays");
    }

    [Fact]
    public async Task A_late_answer_still_goes_into_the_original_while_that_has_no_prices()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var quotation = await AddAsync(world, rfq, world.One);
        var revised = AddedRevisions.Of(await RevisedAsync(ReviseAsync(world, quotation, Again(VersionOf(quotation, 0))))).Quotation;
        VersionOf(revised, 0).Flag("canAnswer").ShouldBeTrue();

        using var response = await world.Buyer.PutAsync(
            At(Quotations, quotation.Id()),
            new { versionNumber = 0, rowVersion = VersionOf(revised, 0).GetProperty("rowVersion").GetUInt32(), lines = new object[] { new { number = 2, unitPrice = 90, currency = "USD" } } },
            world.Company,
            world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var answered = await response.ReadJsonAsync();
        LinesOf(VersionOf(answered, 0))[1].GetProperty("unitPrice").GetDecimal().ShouldBe(90m);
        VersionOf(answered, 0).Flag("canAnswer").ShouldBeFalse();
        answered.Text("status").ShouldBe("revision_asked", "the supplier has still not said anything about the revision");
        LinesOf(VersionOf(answered, 1))[1].GetProperty("previousUnitPrice").GetDecimal().ShouldBe(90m);
    }

    [Fact]
    public async Task The_same_changes_reach_the_other_suppliers_that_are_ticked_each_on_its_own_items_and_version()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var one = await AddAsync(world, rfq, world.One, 12.5m);
        var two = await AddAsync(world, rfq, world.Two, 13m);

        // The second already has a revision of its own, with another quantity for the second item.
        var own = Again(VersionOf(two, 0));
        own[1]["quantity"] = 6;
        two = AddedRevisions.Of(await RevisedAsync(ReviseAsync(world, two, own))).Quotation;

        var draft = await ReadAsync(world.Buyer, world, $"{At(Quotations, one.Id())}/revision-draft");
        var other = draft.GetProperty("others").EnumerateArray().Single();
        (other.Text("code"), other.Text("name"), other.GetProperty("nextNumber").GetInt32(), other.IsNull("cannotSendBecause")).ShouldBe((world.Two.Code, world.Two.Name, 2, true));

        var lines = Again(VersionOf(one, 0));
        lines[0]["quantity"] = 30;
        var made = AddedRevisions.Of(await RevisedAsync(ReviseAsync(world, one, lines, body: "Revision 1: the quantity is 30 now.", also: [world.Two])));
        made.Made.Select(each => (each.Text("supplierCode"), each.GetProperty("number").GetInt32())).ShouldBe([(world.One.Code, 1), (world.Two.Code, 2)]);

        var theirs = VersionOf(await QuotationAsync(world, two.Id()), 2);
        LinesOf(theirs).Select(line => line.GetProperty("quantity").GetDecimal()).ShouldBe([30m, 6m, 2m], "what was changed for the first, and nothing of what the second had of its own");
        theirs.Text("body").ShouldBe("Revision 2: the quantity is 30 now.", "each is told the number of its own revision");
        LinesOf(theirs)[0].GetProperty("previousUnitPrice").GetDecimal().ShouldBe(13m, "and nobody is shown another's price");

        // A supplier that was not asked for this RFQ cannot be ticked.
        using var stranger = await ReviseAsync(world, made.Quotation, Again(VersionOf(made.Quotation, 1)), also: [world.One with { Id = 1 }]);
        await stranger.ProblemAsync(HttpStatusCode.BadRequest, "supplier_quotation.supplier_not_asked");
    }

    [Fact]
    public async Task A_revision_is_made_from_the_latest_version_once_and_can_be_taken_away_while_nothing_hangs_on_it()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        var lines = Again(VersionOf(quotation, 0));

        var revised = AddedRevisions.Of(await RevisedAsync(ReviseAsync(world, quotation, lines))).Quotation;

        // Somebody who still had the original open is told that there is a newer version.
        using (var second = await ReviseAsync(world, quotation, lines))
        {
            await second.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.newer_version");
        }

        using (var nothing = await ReviseAsync(world, revised, []))
        {
            nothing.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await nothing.Content.ReadAsStringAsync(Ct));
        }

        using (var original = await world.Buyer.DeleteAsync($"{At(Quotations, quotation.Id())}/revisions/0", world.Company, world.Branch))
        {
            await original.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.revision_stays");
        }

        using (var removed = await world.Buyer.DeleteAsync($"{At(Quotations, quotation.Id())}/revisions/1", world.Company, world.Branch))
        {
            removed.StatusCode.ShouldBe(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync(Ct));
            var answer = await removed.ReadJsonAsync();
            answer.Flag("quotationRemoved").ShouldBeFalse();
            (answer.GetProperty("quotation").GetProperty("latestRevision").GetInt32(), answer.GetProperty("quotation").Text("status")).ShouldBe((0, "new"));
        }

        // Its number is free again, and one that has been answered stays.
        revised = AddedRevisions.Of(await RevisedAsync(ReviseAsync(world, await QuotationAsync(world, quotation.Id()), lines))).Quotation;
        revised.GetProperty("latestRevision").GetInt32().ShouldBe(1);
        using (var answered = await world.Buyer.PutAsync(
            At(Quotations, quotation.Id()),
            new { versionNumber = 1, rowVersion = VersionOf(revised, 1).GetProperty("rowVersion").GetUInt32(), lines = new object[] { new { number = 1, unitPrice = 1, currency = "USD" } } },
            world.Company,
            world.Branch))
        {
            answered.StatusCode.ShouldBe(HttpStatusCode.OK, await answered.Content.ReadAsStringAsync(Ct));
        }

        using var stays = await world.Buyer.DeleteAsync($"{At(Quotations, quotation.Id())}/revisions/1", world.Company, world.Branch);
        await stays.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.revision_stays");
    }

    [Fact]
    public async Task The_sheet_of_a_version_can_be_downloaded_and_a_revisions_says_which_it_is_and_what_changed()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        var lines = Again(VersionOf(quotation, 0));
        lines[0]["quantity"] = 25;
        await RevisedAsync(ReviseAsync(world, quotation, lines, currency: "EUR"));

        foreach (var (format, type) in new[] { ("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), ("pdf", "application/pdf") })
        {
            using var response = await world.Buyer.GetAsync($"{At(Quotations, quotation.Id())}/revisions/1/sheet?format={format}", world.Company, world.Branch);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            response.Content.Headers.ContentType?.MediaType.ShouldBe(type);
            response.Content.Headers.ContentDisposition?.FileName?.Trim('"').ShouldBe($"{rfq.Text("number")} revision 1 {world.One.Code}.{format}");
            var text = string.Join('\n', await TextOfAsync(new Identity.Application.Abstractions.EmailAttachment($"sheet.{format}", type, await response.Content.ReadAsByteArrayAsync(Ct))));
            text.ShouldContain("REVISION 1", Case.Insensitive);
            text.ShouldContain("Quantity was 10", Case.Insensitive);
            foreach (var kept in (string[])[CustomerName, CustomerRfqNumber, "12.5", .. SecretWords])
            {
                text.ShouldNotContain(kept, Case.Insensitive, "a sheet goes to a supplier: it holds nothing of the customer and no price");
            }
        }

        using var unknown = await world.Buyer.GetAsync($"{At(Quotations, quotation.Id())}/revisions/1/sheet?format=doc", world.Company, world.Branch);
        await unknown.ProblemAsync(HttpStatusCode.BadRequest, "supplier_quotation.unknown_format");
    }

    // ---- the list, and what is deleted ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_filtered_searched_sorted_exported_and_printed()
    {
        var world = await SetUpAsync(platform);
        var first = await ApprovedRfqAsync(world, "First");
        var second = await ApprovedRfqAsync(world, "Second");
        var a = await AddAsync(world, first, world.One, 12.5m);
        var b = await AddAsync(world, first, world.Two, 1000m);
        var c = await AddAsync(world, second, world.One);
        using (var check = await world.Buyer.PostAsync($"{At(Quotations, b.Id())}/check", null, world.Company, world.Branch))
        {
            check.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await RevisedAsync(ReviseAsync(world, c, Again(VersionOf(c, 0))));

        (await ListedAsync("sortBy=createdAt&sortDirection=desc")).ShouldBe([c.Id(), b.Id(), a.Id()]);
        (await ListedAsync("status=new")).ShouldBe([a.Id()]);
        (await ListedAsync("status=checked")).ShouldBe([b.Id()]);
        (await ListedAsync("status=revision_asked")).ShouldBe([c.Id()]);
        (await ListedAsync("status=supplier_to_choose")).ShouldBeEmpty();
        (await ListedAsync($"rfqId={first.Id()}&sortBy=number&sortDirection=asc")).ShouldBe([a.Id(), b.Id()]);
        (await ListedAsync($"supplierId={world.One.Id}&sortBy=number&sortDirection=asc")).ShouldBe([a.Id(), c.Id()]);
        (await ListedAsync("search=hidden%20supplies")).ShouldBe([b.Id()], "a supplier is found by its name, which is shown");
        (await ListedAsync($"search={second.Text("number")}")).ShouldBe([c.Id()]);
        using (var wrong = await world.Buyer.GetAsync($"{Quotations}?status=odd", world.Company, world.Branch))
        {
            await wrong.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        }

        using (var export = await world.Buyer.GetAsync($"{Quotations}/export?format=xlsx&rfqId={first.Id()}&sortBy=number&sortDirection=asc", world.Company, world.Branch))
        {
            export.StatusCode.ShouldBe(HttpStatusCode.OK, await export.Content.ReadAsStringAsync(Ct));
            var text = await TextOfAsync(new Identity.Application.Abstractions.EmailAttachment("list.xlsx", export.Content.Headers.ContentType!.MediaType!, await export.Content.ReadAsByteArrayAsync(Ct)));
            text.ShouldContain($"{world.Two.Code} · {world.Two.Name}");
            text.ShouldContain("10,000.00 USD");
            text.ShouldContain("Checked");
            text.ShouldNotContain(second.Text("number")!);
        }

        using var print = await world.Buyer.GetAsync($"{Quotations}/print?status=revision_asked", world.Company, world.Branch);
        print.StatusCode.ShouldBe(HttpStatusCode.OK, await print.Content.ReadAsStringAsync(Ct));
        print.Content.Headers.ContentType?.MediaType.ShouldBe("application/pdf");

        async Task<long[]> ListedAsync(string query) =>
            [.. (await ReadAsync(world.Buyer, world, $"{Quotations}?{query}")).GetProperty("items").EnumerateArray().Select(row => row.Id())];
    }

    [Fact]
    public async Task A_deleted_quotation_comes_back_with_everything_in_it_unless_another_took_its_place()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        var first = await AddAsync(world, rfq, world.One, 12.5m);
        await RevisedAsync(ReviseAsync(world, first, Again(VersionOf(first, 0))));
        var other = await AddAsync(world, rfq, world.Two, 9m);

        await DeleteAsync(first);
        using (var gone = await world.Buyer.GetAsync(At(Quotations, first.Id()), world.Company, world.Branch))
        {
            await gone.ProblemAsync(HttpStatusCode.NotFound, "supplier_quotation.not_found");
        }

        var deleted = await ReadAsync(world.Buyer, world, $"{At(Quotations, first.Id())}?includeDeleted=true");
        (deleted.Flag("isDeleted"), deleted.GetProperty("versions").GetArrayLength(), VersionOf(deleted, 1).Flag("canAnswer")).ShouldBe((true, 2, false));
        await DeleteAsync(other);
        (await ReadAsync(world.Buyer, world, $"{Quotations}?status=deleted&sortBy=deletedAt&sortDirection=desc")).GetProperty("items").EnumerateArray().Select(row => row.Id()).ShouldBe([other.Id(), first.Id()]);

        using (var restored = await world.Buyer.PostAsync($"{At(Quotations, first.Id())}/restore", null, world.Company, world.Branch))
        {
            restored.StatusCode.ShouldBe(HttpStatusCode.OK, await restored.Content.ReadAsStringAsync(Ct));
            var back = await restored.ReadJsonAsync();
            LinesOf(VersionOf(back, 0))[0].GetProperty("unitPrice").GetDecimal().ShouldBe(12.5m);
        }

        // The place of the other was taken meanwhile, so it stays deleted.
        await AddAsync(world, rfq, world.Two);
        using var refused = await world.Buyer.PostAsync($"{At(Quotations, other.Id())}/restore", null, world.Company, world.Branch);
        await refused.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.already_there");

        async Task DeleteAsync(JsonElement quotation)
        {
            using var response = await world.Buyer.DeleteAsync(At(Quotations, quotation.Id()), world.Company, world.Branch);
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
        }
    }

    [Fact]
    public async Task What_a_quotation_names_cannot_be_deleted()
    {
        var world = await SetUpAsync(platform);
        var rfq = await ApprovedRfqAsync(world);
        await AddAsync(world, rfq, world.One, 12.5m);

        using var supplier = await world.Creator.DeleteAsync(At(Suppliers, world.One.Id), world.Company, world.Branch);
        await supplier.ProblemAsync(HttpStatusCode.Conflict, "supplier.has_quotation");
        using var unit = await world.Creator.DeleteAsync(At("/api/v1/procurement/units-of-measure", world.Unit), world.Company, world.Branch);
        unit.StatusCode.ShouldBe(HttpStatusCode.Conflict, await unit.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>What making a revision answers: the ones that were made, and the quotation as it then is.</summary>
    private sealed record AddedRevisions(JsonElement[] Made, JsonElement Quotation)
    {
        public static AddedRevisions Of(JsonElement answer) => new([.. answer.GetProperty("made").EnumerateArray()], answer.GetProperty("quotation"));
    }
}
