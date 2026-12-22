using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.QuotationKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Revisions as they are sent to suppliers (docs/adr/0066, 0067): from the organization's one mailbox, each supplier its own mail with its own sheet and a reference that says which version it is; once,
/// whoever asks; and what is left in the quotation, in the RFQ and in the log.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class SupplierRevisionMailTests(PlatformFixture platform) : IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        await MailTestKit.ClearOrganizationAsync();
        platform.Delivery.Reset();
    }

    public async ValueTask DisposeAsync()
    {
        await MailTestKit.ClearOrganizationAsync();
        platform.Delivery.Reset();
    }

    private async Task<QuotationWorld> ReadyAsync()
    {
        await MailTestKit.SendThroughAMailServerAsync(platform);
        return await SetUpAsync(platform);
    }

    private static string Sending(long quotation, int number) => $"{At(Quotations, quotation)}/revisions/{number.ToString(CultureInfo.InvariantCulture)}/send";

    private static Task<HttpResponseMessage> SendAsync(QuotationWorld world, long quotation, int number, bool acknowledge = false, AdminPerson? by = null) =>
        (by ?? world.Buyer).PostAsync(Sending(quotation, number), new { acknowledgeWarnings = acknowledge }, world.Company, world.Branch);

    private static async Task<JsonElement> SentAsync(QuotationWorld world, long quotation, int number, bool acknowledge = false, AdminPerson? by = null)
    {
        using var response = await SendAsync(world, quotation, number, acknowledge, by);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>The lines of a version with one of them changed.</summary>
    private static List<Dictionary<string, object?>> With(JsonElement version, int number, string field, object? value)
    {
        var lines = Again(version);
        lines.Single(line => (int)line["number"]! == number)[field] = value;
        return lines;
    }

    [Fact]
    public async Task A_revision_goes_to_each_supplier_as_a_mail_of_its_own_with_its_reference_and_a_sheet_that_marks_what_changed()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var number = rfq.Text("number")!;
        var plan = await SendEnquiriesAsync(world, rfq.Id(), world.One, world.Two);
        var enquiryOne = SupplierOf(plan, world.One).GetProperty("enquiryId").GetInt64();
        var enquiryTwo = SupplierOf(plan, world.Two).GetProperty("enquiryId").GetInt64();
        var quotation = await AddAsync(world, rfq, world.One, 12.5m, 100m);

        // The mail of the enquiry is the first of the quotation's mails, as it was sent.
        var first = quotation.GetProperty("mails").EnumerateArray().Single();
        (first.Text("direction"), first.GetProperty("versionNumber").GetInt32()).ShouldBe(("sent", 0));
        first.Text("subject").ShouldNotBeNull().ShouldEndWith($"[Ref {enquiryOne}]");
        platform.Delivery.Reset();

        // Twelve instead of ten of the item both supply; the other supplier gets the same change.
        var made = await RevisedAsync(ReviseAsync(world, quotation, With(VersionOf(quotation, 0), 1, "quantity", 12), send: true, body: $"Please quote again for {number}, revision 1.", replyBy: "2027-02-01", also: [world.Two]));
        var revisions = made.GetProperty("made").EnumerateArray().ToList();
        revisions.Select(one => (one.Text("supplierCode"), one.GetProperty("number").GetInt32(), one.Flag("toBeSent"), one.GetProperty("warningCount").GetInt32()))
            .ShouldBe([(world.One.Code, 1, true, 0), (world.Two.Code, 1, true, 0)]);
        VersionOf(made.GetProperty("quotation"), 1).Text("sending").ShouldBe("not_sent");
        VersionOf(made.GetProperty("quotation"), 1).Flag("canSend").ShouldBeTrue();
        platform.Delivery.All.ShouldBeEmpty("making a revision sends nothing");

        var quotationTwo = revisions[1].GetProperty("quotationId").GetInt64();
        JsonElement one = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => one = await SentAsync(world, quotation.Id(), 1));
        await SentAsync(world, quotationTwo, 1);

        var version = VersionOf(one, 1);
        (version.Text("sending"), version.GetProperty("attempts").GetInt32(), version.Flag("canSend"), version.Flag("canRemove")).ShouldBe(("sent", 1, false, false));
        version.IsNull("sentAt").ShouldBeFalse();
        version.Text("sentByName").ShouldNotBeNullOrEmpty();
        one.Text("status").ShouldBe("revision_asked");
        one.GetProperty("mails").EnumerateArray().Select(mail => (mail.Text("direction"), mail.GetProperty("versionNumber").GetInt32())).ShouldBe([("sent", 0), ("sent", 1)]);

        // One mail each, from the one mailbox, to that supplier's own address.
        var mails = platform.Delivery.All;
        mails.Select(mail => (mail.Route.SenderAddress, mail.Message.To)).ShouldBe([(MailTestKit.OrganizationAddress, world.One.Mail), (MailTestKit.OrganizationAddress, world.Two.Mail)]);
        mails[0].Message.Subject.ShouldBe($"Revision 1 of request for quotation {number} [Ref {enquiryOne}-1]");
        mails[1].Message.Subject.ShouldBe($"Revision 1 of request for quotation {number} [Ref {enquiryTwo}-1]");
        mails[0].Message.Body.ShouldBe($"Please quote again for {number}, revision 1.");
        mails[0].Message.Attachments.Select(file => file.FileName).ShouldBe([$"{number} revision 1 {world.One.Code}.xlsx", $"{number} revision 1 {world.One.Code}.pdf"]);

        foreach (var (mail, supplier, mine, notMine) in new[] { (mails[0], world.One, "VALVE, RELIEF, 36", "GASKET"), (mails[1], world.Two, "GASKET, FLANGE", "VALVE") })
        {
            foreach (var file in mail.Message.Attachments)
            {
                var text = string.Join('\n', await TextOfAsync(file));
                text.ShouldContain("Revision 1");
                text.ShouldContain("BREATHER, OLTC");
                text.ShouldContain(mine);
                text.ShouldNotContain(notMine);
                text.ShouldContain(supplier.Code);
                text.ShouldContain("Quantity was 10", Case.Sensitive, "what is asked differently is marked");
                text.ShouldNotContain(CustomerName, Case.Insensitive);
                text.ShouldNotContain(CustomerRfqNumber);
            }
        }

        // The log says it once, with the supplier by its ID.
        var logged = entries.Where(entry => entry.Type == "SendSupplierRevision").ShouldHaveSingleItem();
        logged.Description.ShouldBe($"Sent Revision 1 of RFQ '{number}' to supplier '{world.One.Code}' (supplier quotation '{quotation.Text("number")}')");
        var everything = JsonSerializer.Serialize(entries.Select(entry => new { entry.Description, entry.Old, entry.New, entry.Metadata }));
        foreach (var secret in new[] { world.One.Name, "Please quote again", ".xlsx" }.Concat(SecretWords))
        {
            everything.ShouldNotContain(secret, Case.Insensitive);
        }

        // The sheet that can be downloaded is the very one that was sent, and the RFQ is what was approved.
        using var sheet = await world.Buyer.GetAsync($"{At(Quotations, quotation.Id())}/revisions/1/sheet?format=xlsx", world.Company, world.Branch);
        (await sheet.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(mails[0].Message.Attachments[0].Content);
        var after = await ReadAsync(world.Creator, world, At(Rfqs, rfq.Id()));
        after.GetProperty("lines").EnumerateArray().First().GetProperty("quantity").GetDecimal().ShouldBe(10);

        // It is sent once.
        using var again = await SendAsync(world, quotation.Id(), 1);
        await again.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.revision_not_to_be_sent");
        platform.Delivery.All.Count.ShouldBe(2);
    }

    [Fact]
    public async Task What_the_mail_service_refuses_is_kept_without_the_address_and_can_be_sent_again_or_taken_back()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        await SendEnquiriesAsync(world, rfq.Id(), world.One);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        platform.Delivery.Reset();
        await RevisedAsync(ReviseAsync(world, quotation, With(VersionOf(quotation, 0), 1, "quantity", 12), send: true));

        platform.Delivery.Refuse($"550 5.1.1 <{world.One.Mail}> user unknown");
        using (var refused = await SendAsync(world, quotation.Id(), 1))
        {
            var problem = await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "mail.delivery_failed");
            (problem.Text("detail") ?? string.Empty).ShouldNotContain("secret-trading", Case.Insensitive);
        }

        var failed = VersionOf(await QuotationAsync(world, quotation.Id()), 1);
        (failed.Text("sending"), failed.GetProperty("attempts").GetInt32(), failed.Flag("canSend"), failed.Flag("canRemove")).ShouldBe(("failed", 1, true, true));
        failed.Text("lastError").ShouldNotBeNull().ShouldContain("user unknown");
        failed.Text("lastError")!.ShouldNotContain("secret-trading", Case.Insensitive);

        // While it waits to be sent there is no next one.
        using (var next = await ReviseAsync(world, await QuotationAsync(world, quotation.Id()), Again(failed), send: true))
        {
            await next.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.not_sent_yet");
        }

        platform.Delivery.Reset();
        var sent = VersionOf(await SentAsync(world, quotation.Id(), 1), 1);
        (sent.Text("sending"), sent.GetProperty("attempts").GetInt32(), sent.IsNull("lastError")).ShouldBe(("sent", 2, true));
        platform.Delivery.All.Count.ShouldBe(1);

        // What went out is not taken away any more.
        using var removed = await world.Buyer.DeleteAsync($"{At(Quotations, quotation.Id())}/revisions/1", world.Company, world.Branch);
        await removed.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.revision_stays");
    }

    [Fact]
    public async Task Naming_the_customer_in_a_revision_is_warned_about_and_sent_only_when_the_person_says_so()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        await SendEnquiriesAsync(world, rfq.Id(), world.One);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        platform.Delivery.Reset();

        // Said before anything is kept, with the places, so that the words can still be changed.
        var naming = With(VersionOf(quotation, 0), 1, "specification", $"As agreed with {CustomerName}");
        using (var unread = await ReviseAsync(world, quotation, naming, send: true))
        {
            var problem = await unread.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.needs_acknowledgement");
            problem.Text("detail").ShouldBe($"What would be sent names the customer. Supplier {world.One.Code}: Item 1, specification. Change the words, or confirm that it goes as it is.");
        }

        (await QuotationAsync(world, quotation.Id())).GetProperty("latestRevision").GetInt32().ShouldBe(0, "nothing was made");

        var made = await RevisedAsync(ReviseAsync(world, quotation, naming, send: true, acknowledge: true));
        made.GetProperty("made").EnumerateArray().Single().GetProperty("warningCount").GetInt32().ShouldBe(1);
        VersionOf(made.GetProperty("quotation"), 1).GetProperty("warnings").EnumerateArray().Select(warning => (warning.Text("code"), warning.Text("where")))
            .ShouldBe([("customer_named", "Item 1, specification")]);

        using (var unread = await SendAsync(world, quotation.Id(), 1))
        {
            await unread.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.needs_acknowledgement");
        }

        platform.Delivery.All.ShouldBeEmpty();
        VersionOf(await SentAsync(world, quotation.Id(), 1, acknowledge: true), 1).Text("sending").ShouldBe("sent");
        platform.Delivery.All.Count.ShouldBe(1);

        // One that is only recorded goes to nobody, so there is nothing to confirm.
        var recorded = await RevisedAsync(ReviseAsync(world, await QuotationAsync(world, quotation.Id()), naming));
        recorded.GetProperty("made").EnumerateArray().Single().GetProperty("warningCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Two_people_sending_the_same_revision_send_it_once()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        await SendEnquiriesAsync(world, rfq.Id(), world.One);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        platform.Delivery.Reset();
        await RevisedAsync(ReviseAsync(world, quotation, With(VersionOf(quotation, 0), 1, "quantity", 12), send: true));

        platform.Delivery.TakeTime(TimeSpan.FromMilliseconds(700));
        var first = SendAsync(world, quotation.Id(), 1);
        await Task.Delay(250, Ct);
        using (var second = await SendAsync(world, quotation.Id(), 1))
        {
            await second.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.being_sent");
        }

        using (var done = await first)
        {
            done.StatusCode.ShouldBe(HttpStatusCode.OK, await done.Content.ReadAsStringAsync(Ct));
        }

        platform.Delivery.All.Count.ShouldBe(1);

        // The mail left, but what came of it was lost on the way back: a colleague who asks again later sends nothing twice.
        await AdminDb.ExecuteAsync(
            "UPDATE administration.supplier_quotation_revisions SET sending = 'Sending', sent_at = null, modified_at = now() - interval '10 minutes' WHERE quotation_id = @id AND number = 1",
            ("id", quotation.Id()));
        platform.Delivery.TakeTime(TimeSpan.Zero);
        var colleague = await AdminPerson.ForUserAsync(platform, await TestAccounts.CreateUserAsync(platform.Identity.Services), [PermissionCodes.Operations.Activity.Rfqs.Rfq.Send, PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View]);
        colleague.UseCompany(world.Company);
        colleague.AddBranch(world.Company, world.Branch);
        VersionOf(await SentAsync(world, quotation.Id(), 1, by: colleague), 1).Text("sending").ShouldBe("sent");
        platform.Delivery.All.Count.ShouldBe(1);
    }

    /// <summary>The window is closed, or the connection breaks off, just as the mail goes. An enquiry and a revision are both sent once, and say so afterwards.</summary>
    [Fact]
    public async Task A_person_who_goes_away_while_the_mail_is_sent_breaks_nothing_off()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await PlanEnquiriesAsync(world, rfq.Id(), world.One);
        platform.Delivery.TakeTime(TimeSpan.FromMilliseconds(400));

        var confirmed = new { acknowledgeWarnings = true };
        await world.Buyer.PostAndLeaveAsync(SendingOf(rfq.Id(), plan, world.One), confirmed, () => platform.Delivery.Begun == 1, world.Company, world.Branch);
        await Soon.TrueAsync(async () => SupplierOf(await ReadAsync(world.Buyer, world, Enquiries(rfq.Id())), world.One).Text("status") == "sent", "nobody wrote down that the enquiry had gone");
        platform.Delivery.All.Count.ShouldBe(1);
        using (var again = await world.Buyer.PostAsync(SendingOf(rfq.Id(), plan, world.One), confirmed, world.Company, world.Branch))
        {
            await again.ProblemAsync(HttpStatusCode.Conflict, "rfq_enquiry.already_sent");
        }

        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        await RevisedAsync(ReviseAsync(world, quotation, With(VersionOf(quotation, 0), 1, "quantity", 12), send: true));
        platform.Delivery.Reset();
        platform.Delivery.TakeTime(TimeSpan.FromMilliseconds(400));
        await world.Buyer.PostAndLeaveAsync(Sending(quotation.Id(), 1), confirmed, () => platform.Delivery.Begun == 1, world.Company, world.Branch);
        await Soon.TrueAsync(async () => VersionOf(await QuotationAsync(world, quotation.Id()), 1).Text("sending") == "sent", "nobody wrote down that the revision had gone");
        platform.Delivery.All.Count.ShouldBe(1);
        (await QuotationAsync(world, quotation.Id())).GetProperty("mails").EnumerateArray().Select(mail => mail.GetProperty("versionNumber").GetInt32()).ShouldBe([0, 1]);
    }

    /// <summary>A mail that may have gone is neither sent nor failed: were it called failed, somebody would change its words and send others under the same id, which goes nowhere.</summary>
    [Fact]
    public async Task While_nobody_knows_whether_a_mail_has_gone_it_stays_on_its_way_and_asking_again_finds_out()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await PlanEnquiriesAsync(world, rfq.Id(), world.One);
        var enquiry = SupplierOf(plan, world.One).GetProperty("enquiryId").GetInt64();
        var confirmed = new { acknowledgeWarnings = true };

        // The first try failed and was made again, by somebody whose answer is still out.
        platform.Delivery.Refuse("The mail service is busy.");
        using (var refused = await world.Buyer.PostAsync(SendingOf(rfq.Id(), plan, world.One), confirmed, world.Company, world.Branch))
        {
            await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "mail.delivery_failed");
        }

        platform.Delivery.Reset();
        await OnItsWayAsync($"rfq-enquiry-{enquiry.ToString(CultureInfo.InvariantCulture)}", since: "0 minutes");
        using (var unknown = await world.Buyer.PostAsync(SendingOf(rfq.Id(), plan, world.One), confirmed, world.Company, world.Branch))
        {
            await unknown.ProblemAsync(HttpStatusCode.UnprocessableEntity, "mail.in_progress");
        }

        var card = SupplierOf(await ReadAsync(world.Buyer, world, Enquiries(rfq.Id())), world.One);
        (card.Text("status"), card.IsNull("lastError")).ShouldBe(("sending", true));
        platform.Delivery.All.ShouldBeEmpty();

        // That one was lost with its server. Asked again when it can no longer be on its way, it goes, once.
        await OnItsWayAsync($"rfq-enquiry-{enquiry.ToString(CultureInfo.InvariantCulture)}", since: "10 minutes");
        await AdminDb.ExecuteAsync("UPDATE administration.rfq_enquiries SET modified_at = now() - interval '10 minutes' WHERE id = @id", ("id", enquiry));
        using (var sent = await world.Buyer.PostAsync(SendingOf(rfq.Id(), plan, world.One), confirmed, world.Company, world.Branch))
        {
            SupplierOf(await sent.ReadJsonAsync(), world.One).Text("status").ShouldBe("sent");
        }

        platform.Delivery.All.Count.ShouldBe(1);

        // The same for a revision; and while it is on its way there is no next one.
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        await RevisedAsync(ReviseAsync(world, quotation, With(VersionOf(quotation, 0), 1, "quantity", 12), send: true));
        platform.Delivery.Refuse("The mail service is busy.");
        using (var refused = await SendAsync(world, quotation.Id(), 1))
        {
            await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "mail.delivery_failed");
        }

        platform.Delivery.Reset();
        var id = (await AdminDb.RowsAsync("SELECT id FROM administration.supplier_quotation_revisions WHERE quotation_id = @id AND number = 1", ("id", quotation.Id())))[0][0];
        await OnItsWayAsync($"supplier-revision-{id}", since: "0 minutes");
        using (var unknown = await SendAsync(world, quotation.Id(), 1))
        {
            await unknown.ProblemAsync(HttpStatusCode.UnprocessableEntity, "mail.in_progress");
        }

        var held = await QuotationAsync(world, quotation.Id());
        (VersionOf(held, 1).Text("sending"), VersionOf(held, 1).Flag("canSend"), VersionOf(held, 1).Flag("canRemove")).ShouldBe(("sending", false, false));
        using (var next = await ReviseAsync(world, held, Again(VersionOf(held, 1)), send: true))
        {
            await next.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.being_sent");
        }

        await OnItsWayAsync($"supplier-revision-{id}", since: "10 minutes");
        await AdminDb.ExecuteAsync("UPDATE administration.supplier_quotation_revisions SET modified_at = now() - interval '10 minutes' WHERE quotation_id = @id AND number = 1", ("id", quotation.Id()));
        VersionOf(await QuotationAsync(world, quotation.Id()), 1).Flag("canSend").ShouldBeTrue("somebody has to be able to find out");
        VersionOf(await SentAsync(world, quotation.Id(), 1), 1).Text("sending").ShouldBe("sent");
        platform.Delivery.All.Count.ShouldBe(1);
    }

    /// <summary>Another request for the same mail was begun this long ago, and has not said how it ended.</summary>
    private static Task OnItsWayAsync(string request, string since) =>
        AdminDb.ExecuteAsync($"UPDATE identity.mail_dispatches SET status = 'sending', started_at = now() - interval '{since}', finished_at = null, failure_reason = null WHERE request_id = @request", ("request", request));

    [Fact]
    public async Task The_sheet_of_a_revision_that_takes_the_customers_name_out_does_not_bring_it_back()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        await SendEnquiriesAsync(world, rfq.Id(), world.One);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);

        // The first revision named the customer, and the person let it go like that.
        var naming = Again(VersionOf(quotation, 0));
        (naming[0]["manufacturerName"], naming[0]["partNumber"]) = ($"Approved by {CustomerName}", $"{CustomerRfqNumber}-1");
        using (var unread = await ReviseAsync(world, quotation, naming, send: true, deliveryTerms: $"DDU, {CustomerName}, gate 4"))
        {
            (await unread.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.needs_acknowledgement")).Text("detail")
                .ShouldBe($"What would be sent names the customer. Supplier {world.One.Code}: The delivery terms; Item 1, manufacturer; Item 1, part number. Change the words, or confirm that it goes as it is.");
        }

        await RevisedAsync(ReviseAsync(world, quotation, naming, send: true, deliveryTerms: $"DDU, {CustomerName}, gate 4", acknowledge: true));
        await SentAsync(world, quotation.Id(), 1, acknowledge: true);
        platform.Delivery.Reset();

        // The second takes all of it out, and has nothing to confirm.
        var held = await QuotationAsync(world, quotation.Id());
        var clean = Again(VersionOf(held, 1));
        (clean[0]["manufacturerName"], clean[0]["partNumber"], clean[0]["quantity"]) = ("Shared Maker", "SM-1", 12);
        await RevisedAsync(ReviseAsync(world, held, clean, send: true, deliveryTerms: "FCA"));
        var sent = await SentAsync(world, quotation.Id(), 2);

        var mail = platform.Delivery.All.ShouldHaveSingleItem();
        foreach (var file in mail.Message.Attachments)
        {
            var text = string.Join('\n', await TextOfAsync(file));
            text.ShouldContain("Quantity was 10", Case.Sensitive, file.FileName);
            text.ShouldContain("Delivery terms changed", Case.Sensitive, file.FileName);
            text.ShouldNotContain(CustomerName, Case.Insensitive, file.FileName);
            text.ShouldNotContain(CustomerRfqNumber, Case.Insensitive, file.FileName);

            // The PDF breaks these into two lines, in its narrow column.
            if (file.FileName.EndsWith(".xlsx", StringComparison.Ordinal))
            {
                text.ShouldContain("Manufacturer changed");
                text.ShouldContain("Part number changed");
            }
        }

        // The company's own people read what it was.
        VersionOf(sent, 2).GetProperty("askedDifferently").EnumerateArray().Select(words => words.GetString()).ShouldContain($"Delivery terms were DDU, {CustomerName}, gate 4");
    }

    [Fact]
    public async Task A_quotation_that_was_only_made_to_hold_a_revision_goes_with_it_and_can_be_brought_back()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        await SendEnquiriesAsync(world, rfq.Id(), world.One, world.Two);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        var made = await RevisedAsync(ReviseAsync(world, quotation, With(VersionOf(quotation, 0), 1, "quantity", 12), send: true, also: [world.Two]));
        var other = made.GetProperty("made").EnumerateArray().Select(one => one.GetProperty("quotationId").GetInt64()).Single(id => id != quotation.Id());

        foreach (var (id, isGone) in new[] { (quotation.Id(), false), (other, true) })
        {
            using var removed = await world.Buyer.DeleteAsync($"{At(Quotations, id)}/revisions/1", world.Company, world.Branch);
            removed.StatusCode.ShouldBe(HttpStatusCode.OK, await removed.Content.ReadAsStringAsync(Ct));
            (await removed.ReadJsonAsync()).Flag("quotationRemoved").ShouldBe(isGone);
        }

        (await ReadAsync(world.Buyer, world, $"{Quotations}?rfqId={rfq.Id()}")).GetProperty("items").EnumerateArray().Select(row => row.Id()).ShouldBe([quotation.Id()]);

        // Like any quotation that was deleted: with what the supplier was asked at first.
        var back = await RevisedAsync(world.Buyer.PostAsync($"{At(Quotations, other)}/restore", null, world.Company, world.Branch));
        (back.Text("supplierCode"), back.GetProperty("latestRevision").GetInt32(), back.GetProperty("versions").GetArrayLength(), LinesOf(VersionOf(back, 0)).Length).ShouldBe((world.Two.Code, 0, 1, 2));
    }

    [Fact]
    public async Task A_revision_that_was_answered_without_being_sent_is_in_nobodys_way()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        await SendEnquiriesAsync(world, rfq.Id(), world.One, world.Two);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        await RevisedAsync(ReviseAsync(world, quotation, With(VersionOf(quotation, 0), 1, "quantity", 12), send: true));

        // It waits to be sent: the next one waits for that, here and where it is offered with another supplier's.
        var held = await QuotationAsync(world, quotation.Id());
        using (var next = await ReviseAsync(world, held, Again(VersionOf(held, 1)), send: true))
        {
            await next.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.not_sent_yet");
        }

        var other = await AddAsync(world, rfq, world.Two, 3m);
        var draft = await ReadAsync(world.Buyer, world, $"{At(Quotations, other.Id())}/revision-draft");
        draft.GetProperty("others").EnumerateArray().Single().Text("cannotSendBecause").ShouldBe("Revision 1 has not been sent yet. Send it, or remove it, before you make the next one.");

        // The supplier was told on the telephone and answered there: a person puts that in, so the revision can neither be taken away nor stand in the way.
        var version = VersionOf(held, 1);
        using (var answered = await world.Buyer.PutAsync(
            At(Quotations, quotation.Id()),
            new { versionNumber = 1, rowVersion = version.GetProperty("rowVersion").GetInt64(), lines = new[] { new { number = 1, unitPrice = 11m, currency = "USD" } } },
            world.Company,
            world.Branch))
        {
            answered.StatusCode.ShouldBe(HttpStatusCode.OK, await answered.Content.ReadAsStringAsync(Ct));
        }

        held = await QuotationAsync(world, quotation.Id());
        VersionOf(held, 1).Flag("canRemove").ShouldBeFalse();
        draft = await ReadAsync(world.Buyer, world, $"{At(Quotations, other.Id())}/revision-draft");
        draft.GetProperty("others").EnumerateArray().Single().IsNull("cannotSendBecause").ShouldBeTrue();
        var made = await RevisedAsync(ReviseAsync(world, held, Again(VersionOf(held, 1)), send: true));
        made.GetProperty("made").EnumerateArray().Single().GetProperty("number").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Sending_takes_the_right_to_send_enquiries_and_only_a_revision_that_waits_for_it_is_sent()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        await SendEnquiriesAsync(world, rfq.Id(), world.One);
        var quotation = await AddAsync(world, rfq, world.One, 12.5m);
        platform.Delivery.Reset();
        await RevisedAsync(ReviseAsync(world, quotation, With(VersionOf(quotation, 0), 1, "quantity", 12)));

        // The right to work with quotations is not the right to write to suppliers.
        var keeper = await PersonAsync(world, Quoting());
        using (var refused = await SendAsync(world, quotation.Id(), 1, by: keeper))
        {
            await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        (await ReadAsync(keeper, world, At(Quotations, quotation.Id()))).Flag("canReviseAndSend").ShouldBeFalse();

        using (var original = await SendAsync(world, quotation.Id(), 0))
        {
            await original.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.original_is_sent_from_rfq");
        }

        using (var recorded = await SendAsync(world, quotation.Id(), 1))
        {
            await recorded.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.revision_not_to_be_sent");
        }

        using (var missing = await SendAsync(world, quotation.Id(), 2))
        {
            await missing.ProblemAsync(HttpStatusCode.NotFound, "supplier_quotation.version_not_found");
        }

        using (var unknown = await SendAsync(world, quotation.Id() + 123456, 1))
        {
            await unknown.ProblemAsync(HttpStatusCode.NotFound, "supplier_quotation.not_found");
        }

        platform.Delivery.All.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_supplier_no_enquiry_went_to_is_known_by_its_quotation_and_the_mail_it_gets_later_joins_it()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var number = rfq.Text("number")!;

        // What the second supplier said on the telephone was put in before anybody wrote to it.
        var quotation = await AddAsync(world, rfq, world.Two, 12.5m, null, 3m);
        var asked = VersionOf(quotation, 0);
        LinesOf(asked).Length.ShouldBe(3);
        var made = await RevisedAsync(ReviseAsync(world, quotation, With(asked, 1, "quantity", 12), send: true));
        VersionOf(made.GetProperty("quotation"), 1).Flag("canSend").ShouldBeTrue();
        await SentAsync(world, quotation.Id(), 1);
        platform.Delivery.All.ShouldHaveSingleItem().Message.Subject.ShouldBe($"Revision 1 of request for quotation {number} [Ref {quotation.Id()}-1]");
        platform.Delivery.Reset();

        // The enquiry that is sent from the RFQ afterwards is one of its mails, and its sheet has the items under the numbers they have there.
        var plan = await SendEnquiriesAsync(world, rfq.Id(), world.Two);
        var card = SupplierOf(plan, world.Two);
        var held = card.GetProperty("quotation");
        (held.Id(), held.Text("number"), held.GetProperty("latestRevision").GetInt32(), held.Text("status")).ShouldBe((quotation.Id(), quotation.Text("number"), 1, "revision_asked"));
        SupplierOf(plan, world.One).IsNull("quotation").ShouldBeTrue();

        var after = await QuotationAsync(world, quotation.Id());
        var enquiry = card.GetProperty("enquiryId").GetInt64();
        after.GetProperty("mails").EnumerateArray().Select(mail => (mail.GetProperty("versionNumber").GetInt32(), mail.Text("subject")!.Split('[')[^1])).ShouldBe([(1, $"Ref {quotation.Id()}-1]"), (0, $"Ref {enquiry}]")]);
        after.GetProperty("mails").EnumerateArray().Last().Text("text").ShouldNotBeNullOrEmpty();
        VersionOf(after, 0).Text("sending").ShouldBe("sent");

        var sheet = await TextOfAsync(platform.Delivery.All.ShouldHaveSingleItem().Message.Attachments.Single(file => file.FileName.EndsWith(".xlsx", StringComparison.Ordinal)));
        sheet.IndexOf("GASKET, FLANGE").ShouldBeGreaterThan(0);
        sheet[..sheet.IndexOf("GASKET, FLANGE")].Last(text => text.All(char.IsAsciiDigit)).ShouldBe("3", string.Join(" | ", sheet));

        // Somebody who may not read quotations is not told of them on the RFQ either.
        var viewer = await PersonAsync(world, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        SupplierOf(await ReadAsync(viewer, world, Enquiries(rfq.Id())), world.Two).IsNull("quotation").ShouldBeTrue();
    }
}
