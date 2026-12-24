using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static CompanyERP.Services.IntegrationTests.Support.QuotationKit;
using EnquirySheetNames = CompanyERP.Administration.Domain.Operations.EnquirySheetNames;
using EnquiryTexts = CompanyERP.Administration.Domain.Operations.EnquiryTexts;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What suppliers answer by mail (docs/adr/0066, 0067), from the organization's mailbox to the supplier's quotation and the bell of the roles that were chosen: each mail on the version it answers, once, with
/// its files and the prices of our sheet; what cannot be told is left to a person and never guessed; and what is no business of the application leaves no trace.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class SupplierRepliesTests(PlatformFixture platform) : IAsyncLifetime
{
    private const string Mailbox = $"{RfqSettings}/mailbox";

    private static readonly byte[] Pdf = SampleFiles.Pdf(["Terms of the offer", "Delivery ex works"]);

    public ValueTask InitializeAsync() => ClearAsync();

    public ValueTask DisposeAsync() => ClearAsync();

    private async ValueTask ClearAsync()
    {
        await MailTestKit.ClearOrganizationAsync();
        await AdminDb.ExecuteAsync("DELETE FROM administration.supplier_reply_inboxes");
        platform.Delivery.Reset();
        platform.Mailbox.Reset();
    }

    private async Task<QuotationWorld> ReadyAsync()
    {
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        return await SetUpAsync(platform);
    }

    /// <summary>
    /// An approved RFQ whose number no other company has. Every company counts its own, so the RFQs of the tests share their numbers, and a mail that names nothing else would rightly be left alone.
    /// </summary>
    private static async Task<JsonElement> RareRfqAsync(QuotationWorld world)
    {
        var rfq = await ApprovedRfqAsync(world);
        await NumberAsync(rfq.Id(), RareNumber(rfq.Id()));
        return await ReadAsync(world.Creator, world, At(Rfqs, rfq.Id()));
    }

    private static string RareNumber(long id) => string.Create(CultureInfo.InvariantCulture, $"RFQ-26-{id:D9}");

    private static Task NumberAsync(long rfq, string number) =>
        AdminDb.ExecuteAsync("UPDATE administration.rfqs SET number = @number WHERE id = @id", ("number", number), ("id", rfq));

    /// <summary>Has the mailbox read, as a person does with Check now, and answers how it stands.</summary>
    private static async Task<JsonElement> CheckAsync(QuotationWorld world)
    {
        using var response = await world.Creator.PostAsync($"{Mailbox}/check", null, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>Sends the enquiries and puts the copies of the mails into the mailbox, as the mail service does; answers the mails in the order of the suppliers.</summary>
    private async Task<IReadOnlyList<DeliveredMail>> AskAsync(QuotationWorld world, JsonElement rfq, params QuotationSupplier[] suppliers)
    {
        platform.Delivery.Reset();
        await SendEnquiriesAsync(world, rfq.Id(), suppliers);
        return KeepCopies();
    }

    private IReadOnlyList<DeliveredMail> KeepCopies()
    {
        var sent = platform.Delivery.All;
        foreach (var mail in sent)
        {
            platform.Mailbox.KeepCopyOf(mail);
        }

        platform.Delivery.Reset();
        return sent;
    }

    private static byte[] SheetOf(DeliveredMail mail) => mail.Message.Attachments.Single(file => file.FileName.EndsWith(".xlsx", StringComparison.Ordinal)).Content;

    private static MailFile Filled(DeliveredMail mail, params decimal?[] prices) => new("Our offer.xlsx", FilledSheet.Priced(SheetOf(mail), prices));

    private static async Task<List<JsonElement>> QuotationsOfAsync(QuotationWorld world, long rfq)
    {
        var page = await ReadAsync(world.Buyer, world, $"{Quotations}?rfqId={rfq.ToString(CultureInfo.InvariantCulture)}");
        var found = new List<JsonElement>();
        foreach (var row in page.GetProperty("items").EnumerateArray())
        {
            found.Add(await QuotationAsync(world, row.Id()));
        }

        return found;
    }

    private static async Task<JsonElement> OnlyQuotationAsync(QuotationWorld world, long rfq) => (await QuotationsOfAsync(world, rfq)).ShouldHaveSingleItem();

    private static async Task<List<JsonElement>> ToldAsync(AdminPerson person) =>
        [.. (await (await person.GetAsync(Notifications)).ReadJsonAsync()).GetProperty("items").EnumerateArray()];

    /// <summary>What a person is told of quotations that arrived, the newest first.</summary>
    private static async Task<List<JsonElement>> ArrivedAsync(AdminPerson person) => (await ToldAsync(person)).FindAll(item => item.Text("kind") == "quotation.received");

    private static (string? Direction, int? Version)[] MailsOf(JsonElement quotation) =>
        [.. quotation.GetProperty("mails").EnumerateArray().Select(mail => (mail.Text("direction"), mail.IsNull("versionNumber") ? (int?)null : mail.GetProperty("versionNumber").GetInt32()))];

    private static decimal?[] PricesOf(JsonElement version) => [.. LinesOf(version).Select(line => line.IsNull("unitPrice") ? (decimal?)null : line.GetProperty("unitPrice").GetDecimal())];

    private static string[] NotesOf(JsonElement of) => [.. of.GetProperty("notes").EnumerateArray().Select(note => note.Text("code")!)];

    private static JsonElement FileOf(JsonElement quotation, string name) => quotation.GetProperty("files").EnumerateArray().Single(file => file.Text("fileName") == name);

    private static string PricesFrom(JsonElement quotation, string file) =>
        $"{At(Quotations, quotation.Id())}/files/{FileOf(quotation, file).Id().ToString(CultureInfo.InvariantCulture)}/prices";

    /// <summary>The answers of a version as the person had them on the screen: what is written over is that, and nothing newer.</summary>
    private static long SeenOf(JsonElement quotation, int version) => VersionOf(quotation, version).GetProperty("rowVersion").GetInt64();

    /// <summary>Asks the supplier again, for twelve of the first item, and puts the copy of the mail into the mailbox.</summary>
    private async Task<DeliveredMail> AskAgainAsync(QuotationWorld world, JsonElement quotation)
    {
        platform.Delivery.Reset();
        var latest = quotation.GetProperty("latestRevision").GetInt32();
        var lines = Again(VersionOf(quotation, latest));
        lines[0]["quantity"] = 12;
        await RevisedAsync(ReviseAsync(world, quotation, lines, send: true));
        var url = $"{At(Quotations, quotation.Id())}/revisions/{(latest + 1).ToString(CultureInfo.InvariantCulture)}/send";
        await RevisedAsync(world.Buyer.PostAsync(url, new { acknowledgeWarnings = true }, world.Company, world.Branch));
        return KeepCopies().ShouldHaveSingleItem();
    }

    private static async Task<int> UnfiledAsync(QuotationWorld world) => (await ReadAsync(world.Creator, world, Mailbox)).GetProperty("unfiledCount").GetInt32();

    /// <summary>Somebody who may look at quotations and holds these roles.</summary>
    private static async Task<AdminPerson> HolderAsync(QuotationWorld world, params long[] roles)
    {
        var person = await PersonAsync(world, PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View);
        foreach (var role in roles)
        {
            person.HoldRole(role);
        }

        return person;
    }

    // ---- a quotation -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_sheet_that_comes_back_filled_in_becomes_a_quotation_with_its_prices_and_the_chosen_roles_are_told_once()
    {
        var world = await ReadyAsync();
        var (first, _) = await RoleAsync(platform);
        var (second, _) = await RoleAsync(platform);
        await ChooseRolesAsync(world, approver: world.Role, told: [first, second]);
        var holder = await HolderAsync(world, first, second);
        var elsewhere = await HolderAsync(world, first);
        elsewhere.RemoveBranch(world.Company, world.Branch);
        elsewhere.AddBranch(world.Company, world.OtherBranch);
        var without = await HolderAsync(world);

        var rfq = await ApprovedRfqAsync(world);
        var number = rfq.Text("number")!;
        var asked = (await AskAsync(world, rfq, world.One))[0];
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}", "Dear buyer,\n\nplease find our offer attached.\n\nKind regards")
        {
            FromName = "Their Sales Desk",
            Files = [Filled(asked, 12.5m, 100m), new MailFile("Terms.pdf", Pdf, "application/pdf")],
        });

        JsonElement status = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => status = await CheckAsync(world));

        (status.Flag("isEnabled"), status.Text("address"), status.Flag("isReading"), status.IsNull("problem"), status.GetProperty("unfiledCount").GetInt32())
            .ShouldBe((true, MailTestKit.OrganizationAddress, false, true, 0));
        status.IsNull("lastReadAt").ShouldBeFalse();

        var quotation = await OnlyQuotationAsync(world, rfq.Id());
        (quotation.Text("status"), quotation.Text("source"), quotation.Text("supplierCode"), quotation.Text("supplierName"), quotation.IsNull("createdByName")).ShouldBe(("new", "mail", world.One.Code, world.One.Name, true));
        quotation.IsNull("receivedAt").ShouldBeFalse();
        quotation.GetProperty("branchId").GetInt64().ShouldBe(world.Branch);

        // The mail that asked and the one that answered, with what the supplier wrote and who it says it is.
        MailsOf(quotation).ShouldBe([("sent", 0), ("received", 0)]);
        var answer = quotation.GetProperty("mails").EnumerateArray().Last();
        (answer.Text("senderName"), answer.Text("senderAddress"), answer.Flag("senderIsUnknown"), answer.Flag("senderCheckFailed")).ShouldBe(("Their Sales Desk", world.One.Mail, false, false));
        answer.Text("text").ShouldNotBeNull().ShouldContain("please find our offer attached");
        NotesOf(answer).ShouldBeEmpty();
        quotation.GetProperty("files").EnumerateArray().Select(file => (file.Text("fileName"), file.Text("kind"))).ShouldBe([("Our offer.xlsx", "mail"), ("Terms.pdf", "mail")]);

        // Its prices are on the version it answers, in the currency the sheet says.
        var version = VersionOf(quotation, 0);
        PricesOf(version).ShouldBe([12.5m, 100m]);
        LinesOf(version).Select(line => line.Text("currency")).ShouldBe(["USD", "USD"]);
        version.GetProperty("pricesFromFileId").GetInt64().ShouldBe(FileOf(quotation, "Our offer.xlsx").Id());
        version.GetProperty("totals").EnumerateArray().Select(total => (total.Text("currency"), total.GetProperty("amount").GetDecimal())).ShouldBe([("USD", 525m)]);

        // One notice, though the person holds two of the roles; none for somebody of another branch, or who holds none of them.
        var told = (await ToldAsync(holder)).ShouldHaveSingleItem();
        (told.Text("kind"), told.Text("title"), told.Text("link")).ShouldBe((
            "quotation.received",
            $"Supplier quotation for {number} arrived from {world.One.Code} · {world.One.Name}",
            $"/operations/supplier-quotations?view={quotation.Id().ToString(CultureInfo.InvariantCulture)}"));
        told.Text("body").ShouldBe($"{quotation.Text("number")}. Prices were read for 2 of 2 items.");
        (await ToldAsync(elsewhere)).ShouldBeEmpty();
        (await ToldAsync(without)).ShouldBeEmpty();

        // The log names the supplier by its ID, says that nobody in particular did it, and nothing of what the mail holds.
        var logged = entries.Where(entry => entry.Type == "ReceiveSupplierQuotation").ShouldHaveSingleItem();
        logged.Description.ShouldBe($"Received a reply of supplier '{world.One.Code}' to RFQ '{number}' (Original): supplier quotation '{quotation.Text("number")}'");
        (logged.CompanyId, logged.BranchId).ShouldBe((world.Company, world.Branch));
        logged.UserId.ShouldBeOneOf(null, SystemIdentity.SystemUserId);
        var everything = JsonSerializer.Serialize(entries.Select(entry => new { entry.Description, entry.Old, entry.New, entry.Metadata }));
        foreach (var secret in new[] { world.One.Name, "Their Sales Desk", "please find our offer", "Our offer.xlsx", "Terms.pdf", "12.5" }.Concat(SecretWords))
        {
            everything.ShouldNotContain(secret, Case.Insensitive);
        }

        // Reading again finds nothing new, and does not open what it has seen.
        var opened = platform.Mailbox.Opened;
        await CheckAsync(world);
        platform.Mailbox.Opened.ShouldBe(opened);
        MailsOf(await OnlyQuotationAsync(world, rfq.Id())).Length.ShouldBe(2);
        (await ToldAsync(holder)).Count.ShouldBe(1);

        // Nor does another process, which remembers nothing: it looks at them once more, and files none twice.
        using var other = Reader();
        (await other.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        platform.Mailbox.Opened.ShouldBeGreaterThan(opened);
        MailsOf(await OnlyQuotationAsync(world, rfq.Id())).Length.ShouldBe(2);
        (await ToldAsync(holder)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_person_who_made_the_RFQ_is_told_of_every_answer_once_whatever_roles_are_chosen()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var number = rfq.Text("number")!;
        var asked = (await AskAsync(world, rfq, world.One))[0];
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [Filled(asked, 12.5m, 100m)] });
        await CheckAsync(world);

        // No role is chosen: the person who made the RFQ is told, and nobody else is, not even the one who sent the enquiry.
        var first = (await ArrivedAsync(world.Creator)).ShouldHaveSingleItem();
        var quotation = await OnlyQuotationAsync(world, rfq.Id());
        (first.Text("title"), first.Text("body"), first.Text("link")).ShouldBe((
            $"Supplier quotation for {number} arrived from {world.One.Code} · {world.One.Name}",
            $"{quotation.Text("number")}. Prices were read for 2 of 2 items.",
            $"/operations/supplier-quotations?view={quotation.Id().ToString(CultureInfo.InvariantCulture)}"));
        (await ArrivedAsync(world.Buyer)).ShouldBeEmpty();

        // They hold a chosen role as well: still one notice for each answer. Whoever holds the role reads it on their own.
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(world, approver: world.Role, told: [role]);
        world.Creator.HoldRole(role);
        var holder = await HolderAsync(world, role);
        var again = await AskAgainAsync(world, quotation);
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {again.Message.Subject}") { Files = [Filled(again, 9m, 95m)] });
        await CheckAsync(world);
        var told = await ArrivedAsync(world.Creator);
        told.Select(item => item.Text("title")).ShouldBe(
            [$"Supplier quotation for {number}, Revision 1 arrived from {world.One.Code} · {world.One.Name}", first.Text("title")]);
        using var read = await world.Creator.PostAsync($"{Notifications}/{told[0].Id().ToString(CultureInfo.InvariantCulture)}/read", null);
        read.IsSuccessStatusCode.ShouldBeTrue();
        (await ArrivedAsync(world.Creator))[0].Flag("isRead").ShouldBeTrue();
        (await ArrivedAsync(holder)).ShouldHaveSingleItem().Flag("isRead").ShouldBeFalse();
    }

    [Fact]
    public async Task The_person_who_made_the_RFQ_is_not_told_once_they_no_longer_work_in_its_branch()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = (await AskAsync(world, rfq, world.One))[0];
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [Filled(asked, 12.5m, 100m)] });
        await CheckAsync(world);
        (await ArrivedAsync(world.Creator)).Count.ShouldBe(1);

        world.Creator.UseCompany(world.Company, allBranches: false);
        world.Creator.AddBranch(world.Company, world.OtherBranch);
        (await ArrivedAsync(world.Creator)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Each_answer_to_a_revision_lands_on_the_version_it_names_and_what_was_said_before_stays()
    {
        var world = await ReadyAsync();
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(world, approver: world.Role, told: [role]);
        var holder = await HolderAsync(world, role);
        var rfq = await ApprovedRfqAsync(world);
        var number = rfq.Text("number")!;
        var asked = await AskAsync(world, rfq, world.One, world.Two);
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked[0].Message.Subject}") { Files = [Filled(asked[0], 10m, 100m)] });
        await CheckAsync(world);
        var one = await OnlyQuotationAsync(world, rfq.Id());

        // Twelve instead of ten, asked of both suppliers.
        var lines = Again(VersionOf(one, 0));
        lines[0]["quantity"] = 12;
        var made = await RevisedAsync(ReviseAsync(world, one, lines, send: true, also: [world.Two]));
        foreach (var revision in made.GetProperty("made").EnumerateArray())
        {
            using var sent = await world.Buyer.PostAsync($"{At(Quotations, revision.GetProperty("quotationId").GetInt64())}/revisions/1/send", new { acknowledgeWarnings = true }, world.Company, world.Branch);
            sent.StatusCode.ShouldBe(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync(Ct));
        }

        var again = KeepCopies();

        // The first answers the revision; the second only the original, late; and the first once more, in words alone.
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {again[0].Message.Subject}") { Files = [Filled(again[0], 9m, 95m)] });
        platform.Mailbox.Receive(new IncomingMail("someone.else@hidden-supplies.example", $"AW: {asked[1].Message.Subject}") { Files = [Filled(asked[1], 11m, 3m)] });
        await CheckAsync(world);

        var quotations = await QuotationsOfAsync(world, rfq.Id());
        one = quotations.Single(quotation => quotation.Text("supplierCode") == world.One.Code);
        PricesOf(VersionOf(one, 0)).ShouldBe([10m, 100m], "what was quoted first is what was quoted first");
        PricesOf(VersionOf(one, 1)).ShouldBe([9m, 95m]);
        LinesOf(VersionOf(one, 1))[0].GetProperty("previousUnitPrice").GetDecimal().ShouldBe(10m);
        MailsOf(one).ShouldBe([("sent", 0), ("received", 0), ("sent", 1), ("received", 1)]);
        one.Text("status").ShouldBe("new");

        var two = quotations.Single(quotation => quotation.Text("supplierCode") == world.Two.Code);
        PricesOf(VersionOf(two, 0)).ShouldBe([11m, 3m], "it answered what it was asked first");
        PricesOf(VersionOf(two, 1)).ShouldBe([null, null]);
        MailsOf(two).ShouldBe([("sent", 0), ("sent", 1), ("received", 0)]);
        two.GetProperty("mails").EnumerateArray().Last().Flag("senderIsUnknown").ShouldBeTrue("nobody has written that address down for this supplier");

        (await ToldAsync(holder)).Select(item => item.Text("title")).ShouldBe(
            [
                $"Supplier quotation for {number} arrived from {world.Two.Code} · {world.Two.Name}",
                $"Supplier quotation for {number}, Revision 1 arrived from {world.One.Code} · {world.One.Name}",
                $"Supplier quotation for {number} arrived from {world.One.Code} · {world.One.Name}",
            ],
            ignoreOrder: true);
        (await ToldAsync(holder)).Single(item => item.Text("title")!.Contains(world.Two.Code, StringComparison.Ordinal)).Text("body").ShouldNotBeNull().ShouldContain("an address that is not on record");

        // A third mail of the first, without a sheet: it joins the version it answers, and the roles are told again.
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {again[0].Message.Subject}", "The delivery is four weeks."));
        await CheckAsync(world);
        one = await QuotationAsync(world, one.Id());
        MailsOf(one).Length.ShouldBe(5);
        PricesOf(VersionOf(one, 1)).ShouldBe([9m, 95m]);
        (await ToldAsync(holder)).Count.ShouldBe(4);
        (await ToldAsync(holder))[0].Text("body").ShouldNotBeNull().ShouldContain("No prices were read");
    }

    [Fact]
    public async Task Prices_that_are_there_are_never_written_over_by_a_mail_and_a_person_decides_what_becomes_of_the_new_ones()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = (await AskAsync(world, rfq, world.One))[0];
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [Filled(asked, 10m, 100m)] });
        await CheckAsync(world);

        // Better prices, unasked, for the same version; for the second item it says nothing this time.
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [new MailFile("Better offer.xlsx", FilledSheet.Priced(SheetOf(asked), [9m, null]))] });
        await CheckAsync(world);
        var quotation = await OnlyQuotationAsync(world, rfq.Id());
        PricesOf(VersionOf(quotation, 0)).ShouldBe([10m, 100m]);
        NotesOf(quotation.GetProperty("mails").EnumerateArray().Last()).ShouldBe(["prices_not_taken"]);
        var better = FileOf(quotation, "Better offer.xlsx");
        (better.Flag("canUsePrices"), better.GetProperty("fillsVersion").GetInt32(), better.Flag("canRecordAsRevision")).ShouldBe((true, 0, true));
        FileOf(quotation, "Our offer.xlsx").Flag("canUsePrices").ShouldBeFalse("they are in already");

        // As a revision of its own: what was quoted first stays, and the mail goes with the prices it brought.
        var url = PricesFrom(quotation, "Better offer.xlsx");
        var asRevision = new { asNewRevision = true, rowVersion = SeenOf(quotation, 0) };
        var viewer = await HolderAsync(world);
        using (var refused = await viewer.PostAsync(url, asRevision, world.Company, world.Branch))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        List<Seen> entries = [];
        JsonElement revised = default;
        entries = await ActivityWatch.DuringAsync(platform, async () => revised = await RevisedAsync(world.Buyer.PostAsync(url, asRevision, world.Company, world.Branch)));
        revised.GetProperty("latestRevision").GetInt32().ShouldBe(1);
        PricesOf(VersionOf(revised, 0)).ShouldBe([10m, 100m]);
        PricesOf(VersionOf(revised, 1)).ShouldBe([9m, null]);
        VersionOf(revised, 1).Text("sending").ShouldBe("recorded");
        MailsOf(revised).ShouldBe([("sent", 0), ("received", 0), ("received", 1)]);
        FileOf(revised, "Better offer.xlsx").GetProperty("versionNumber").GetInt32().ShouldBe(1);
        JsonSerializer.Serialize(entries.Select(entry => new { entry.Description, entry.New })).ShouldNotContain("Better offer", Case.Insensitive);

        // Once.
        using (var twice = await world.Buyer.PostAsync(url, asRevision, world.Company, world.Branch))
        {
            await twice.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.no_prices");
        }

        // Over what is there: only because a person says so, and what the sheet does not speak of stays and is pointed out.
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [new MailFile("Last offer.xlsx", FilledSheet.Priced(SheetOf(asked), [null, 80m]))] });
        await CheckAsync(world);
        quotation = await OnlyQuotationAsync(world, rfq.Id());
        PricesOf(VersionOf(quotation, 1)).ShouldBe([9m, null], "the sheet is that of the original, which has its prices");
        FileOf(quotation, "Last offer.xlsx").Flag("canUsePrices").ShouldBeFalse("an earlier version that has prices is what was once said");
        using var never = await world.Buyer.PostAsync(PricesFrom(quotation, "Last offer.xlsx"), new { rowVersion = SeenOf(quotation, 0) }, world.Company, world.Branch);
        never.StatusCode.ShouldBe(HttpStatusCode.Conflict, await never.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_prices_of_a_second_sheet_can_take_the_place_of_the_first_when_a_person_says_so()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = (await AskAsync(world, rfq, world.One))[0];
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [Filled(asked, 10m, 100m)] });
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [new MailFile("Corrected.xlsx", FilledSheet.Priced(SheetOf(asked), [9m, null]))] });
        await CheckAsync(world);
        var quotation = await OnlyQuotationAsync(world, rfq.Id());
        var url = PricesFrom(quotation, "Corrected.xlsx");

        // While the person was thinking about it, somebody else typed another price: what is written over is what was seen, and nothing newer.
        var seen = SeenOf(quotation, 0);
        var typed = new { versionNumber = 0, rowVersion = seen, lines = new[] { new { number = 1, unitPrice = 10.5m, currency = "USD" }, new { number = 2, unitPrice = 100m, currency = "USD" } } };
        await RevisedAsync(world.Buyer.PutAsync(At(Quotations, quotation.Id()), typed, world.Company, world.Branch));
        using (var stale = await world.Buyer.PostAsync(url, new { asNewRevision = false, rowVersion = seen }, world.Company, world.Branch))
        {
            await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        }

        foreach (var body in new object?[] { null, new { asNewRevision = false } })
        {
            using var unsaid = await world.Buyer.PostAsync(url, body, world.Company, world.Branch);
            (await unsaid.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("rowVersion").ShouldBe(["Send the version of the answers you are changing."]);
        }

        quotation = await OnlyQuotationAsync(world, rfq.Id());
        PricesOf(VersionOf(quotation, 0)).ShouldBe([10.5m, 100m]);

        var changed = await RevisedAsync(world.Buyer.PostAsync(url, new { asNewRevision = false, rowVersion = SeenOf(quotation, 0) }, world.Company, world.Branch));

        changed.GetProperty("latestRevision").GetInt32().ShouldBe(0);
        PricesOf(VersionOf(changed, 0)).ShouldBe([9m, 100m]);
        NotesOf(VersionOf(changed, 0)).ShouldBe(["kept_from_before"]);
        VersionOf(changed, 0).Text("answeredByName").ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task What_a_sheet_does_not_say_plainly_is_left_empty_and_pointed_out()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = await AskAsync(world, rfq, world.One, world.Two);
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked[0].Message.Subject}")
        {
            Files = [new MailFile("Quote.xlsx", FilledSheet.Of(SheetOf(asked[0]), new Dictionary<int, Dictionary<string, object?>>
            {
                [1] = new() { [EnquirySheetNames.UnitPrice] = "see page 2", [EnquirySheetNames.CountryOfOrigin] = "Italy" },
                [2] = new() { [EnquirySheetNames.UnitPrice] = 100.25m, [EnquirySheetNames.DeliveryDays] = "6 weeks", [EnquirySheetNames.OfferedPartNumber] = "RV-36" },
            }))],
        });

        // Our sheet of another supplier, in the mail of this one, is not taken; and a mail with an empty sheet says so.
        platform.Mailbox.Receive(new IncomingMail(world.Two.Mail, $"RE: {asked[1].Message.Subject}") { Files = [Filled(asked[0], 1m, 1m), new MailFile("Ours.xlsx", SheetOf(asked[1]))] });
        await CheckAsync(world);

        var quotations = await QuotationsOfAsync(world, rfq.Id());
        var one = VersionOf(quotations.Single(quotation => quotation.Text("supplierCode") == world.One.Code), 0);
        PricesOf(one).ShouldBe([null, 100.25m]);
        LinesOf(one)[0].Text("countryOfOrigin").ShouldBe("Italy");
        (LinesOf(one)[1].Text("currency"), LinesOf(one)[1].IsNull("deliveryDays"), LinesOf(one)[1].Text("offeredPartNumber")).ShouldBe(("USD", true, "RV-36"));
        NotesOf(one).ShouldBe(["price_not_a_number", "currency_assumed", "delivery_not_a_number"], ignoreOrder: true);

        var two = quotations.Single(quotation => quotation.Text("supplierCode") == world.Two.Code);
        PricesOf(VersionOf(two, 0)).ShouldBe([null, null]);
        NotesOf(two.GetProperty("mails").EnumerateArray().Last()).ShouldBe(["sheet_of_another", "sheet_without_prices"], ignoreOrder: true);
        FileOf(two, "Our offer.xlsx").Flag("canUsePrices").ShouldBeFalse();
    }

    [Fact]
    public async Task Files_are_judged_by_their_bytes_and_what_is_not_kept_is_named()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = (await AskAsync(world, rfq, world.One))[0];
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}")
        {
            IsJunk = true,
            Headers = [new MailHeader("Received", "x"), new MailHeader("Authentication-Results", "spf=pass; dkim=none; dmarc=fail action=none")],
            Files =
            [
                new MailFile("logo.png", ImageSamples.Png(), "image/png", IsInline: true),
                new MailFile("offer.pdf", "MZ this is a program"u8.ToArray(), "application/pdf"),
                new MailFile("Terms.pdf", Pdf, "application/pdf"),
                new MailFile("catalogue.zip", [], "application/zip", Kind: MailboxAttachmentKinds.Link),
                new MailFile("Forwarded offer", [], Kind: MailboxAttachmentKinds.Mail),
            ],
        });
        await CheckAsync(world);

        var quotation = await OnlyQuotationAsync(world, rfq.Id());
        quotation.GetProperty("files").EnumerateArray().Select(file => file.Text("fileName")).ShouldBe(["Terms.pdf"]);
        var mail = quotation.GetProperty("mails").EnumerateArray().Last();
        mail.Flag("senderCheckFailed").ShouldBeTrue();
        NotesOf(mail).ShouldBe(["file_not_kept", "pictures_in_text", "from_junk"]);
        var words = string.Join('\n', mail.GetProperty("notes").EnumerateArray().Select(note => note.Text("message")));
        foreach (var named in new[] { "'offer.pdf' (not a kind of file that is kept)", "'catalogue.zip' (a link to a file that is kept elsewhere)", "'Forwarded offer' (another mail)", "'logo.png'" })
        {
            words.ShouldContain(named);
        }

        // The file that was kept is the one that came.
        using var file = await world.Buyer.GetAsync($"{At(Quotations, quotation.Id())}/files/{FileOf(quotation, "Terms.pdf").Id().ToString(CultureInfo.InvariantCulture)}", world.Company, world.Branch);
        (await file.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Pdf);
    }

    // ---- who it is from --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_supplier_nobody_can_tell_is_left_for_a_person_to_choose_and_its_next_mail_joins_it()
    {
        var world = await ReadyAsync();
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(world, approver: world.Role, told: [role]);
        var holder = await HolderAsync(world, role);
        var rfq = await RareRfqAsync(world);
        var number = rfq.Text("number")!;
        await AskAsync(world, rfq, world.One, world.Two);
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"Offer for {number}") { Files = [new MailFile("Offer.pdf", Pdf)] });
        platform.Mailbox.Receive(new IncomingMail("AGENT@unheard-of.example", $"Offer for {number}, continued", "One more thing."));
        await CheckAsync(world);

        var waiting = await OnlyQuotationAsync(world, rfq.Id());
        (waiting.Text("status"), waiting.IsNull("supplierId"), waiting.IsNull("supplierCode")).ShouldBe(("supplier_to_choose", true, true));
        MailsOf(waiting).ShouldBe([("received", 0), ("received", 0)]);
        LinesOf(VersionOf(waiting, 0)).ShouldBeEmpty("what a supplier was asked is known once it is known which one it is");
        var told = await ToldAsync(holder);
        told.Count.ShouldBe(2);
        told[0].Text("title").ShouldBe($"Somebody replied to {number}, and which supplier it is could not be told");
        JsonSerializer.Serialize(told).ShouldNotContain("unheard-of", Case.Insensitive, "an address is in no notice");

        using var chosen = await world.Buyer.PutAsync($"{At(Quotations, waiting.Id())}/supplier", new { supplierId = world.Two.Id }, world.Company, world.Branch);
        chosen.StatusCode.ShouldBe(HttpStatusCode.OK, await chosen.Content.ReadAsStringAsync(Ct));
        var quotation = await chosen.ReadJsonAsync();
        (quotation.Text("supplierCode"), quotation.Text("status")).ShouldBe((world.Two.Code, "new"));
        LinesOf(VersionOf(quotation, 0)).Length.ShouldBe(2);

        // From now on that address is known to write for this supplier, for this RFQ.
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"{number}: a last word"));
        await CheckAsync(world);
        quotation = await OnlyQuotationAsync(world, rfq.Id());
        quotation.GetProperty("mails").EnumerateArray().Count(mail => mail.Text("direction") == "received").ShouldBe(3);
    }

    [Fact]
    public async Task The_mails_of_a_supplier_that_turns_out_to_have_a_quotation_move_there_when_a_person_says_so()
    {
        var world = await ReadyAsync();
        var rfq = await RareRfqAsync(world);
        var number = rfq.Text("number")!;
        await AskAsync(world, rfq, world.One, world.Two);

        // Somebody nobody knows writes before the revision goes out, and again after it.
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"Offer for {number}") { Files = [new MailFile("Offer.pdf", Pdf)] });
        await CheckAsync(world);
        var waiting = await OnlyQuotationAsync(world, rfq.Id());
        var held = await AddAsync(world, rfq, world.Two, 11m, 3m);
        await AskAgainAsync(world, held);
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"{number}, once more", "With our terms.") { Files = [new MailFile("Terms.pdf", Pdf)] });
        await CheckAsync(world);
        MailsOf(await QuotationAsync(world, waiting.Id())).ShouldBe([("received", 0), ("received", 0)]);

        // It is the second supplier, which has a quotation: nothing moves until the person has said yes to that.
        var url = $"{At(Quotations, waiting.Id())}/supplier";
        using (var has = await world.Buyer.PutAsync(url, new { supplierId = world.Two.Id }, world.Company, world.Branch))
        {
            (await has.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.supplier_has_one")).FieldErrors("supplierId")
                .ShouldBe([$"Supplier {world.Two.Code} already has quotation {held.Text("number")} for this RFQ. The mails can be moved there."]);
        }

        (await QuotationAsync(world, waiting.Id())).Text("status").ShouldBe("supplier_to_choose");
        var merged = await RevisedAsync(world.Buyer.PutAsync(url, new { supplierId = world.Two.Id, merge = true }, world.Company, world.Branch));

        // Each is with the version its sender could know of; what was typed in stays, and the quotation is new again.
        (merged.Id(), merged.Text("status"), merged.GetProperty("latestRevision").GetInt32()).ShouldBe((held.Id(), "new", 1));
        MailsOf(merged).ShouldBe([("sent", 0), ("received", 0), ("sent", 1), ("received", 1)]);
        (FileOf(merged, "Offer.pdf").GetProperty("versionNumber").GetInt32(), FileOf(merged, "Terms.pdf").GetProperty("versionNumber").GetInt32()).ShouldBe((0, 1));
        PricesOf(VersionOf(merged, 0)).ShouldBe([11m, 3m]);
        using (var gone = await world.Buyer.GetAsync(At(Quotations, waiting.Id()), world.Company, world.Branch))
        {
            gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        // It was only a place for them, and is empty: there is nothing to bring back.
        using (var back = await world.Buyer.PostAsync($"{At(Quotations, waiting.Id())}/restore", null, world.Company, world.Branch))
        {
            await back.ProblemAsync(HttpStatusCode.Conflict, "supplier_quotation.mails_moved");
        }

        // From now on that address writes for this supplier.
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"{number}: a last word"));
        await CheckAsync(world);
        MailsOf(await OnlyQuotationAsync(world, rfq.Id())).ShouldBe([("sent", 0), ("received", 0), ("sent", 1), ("received", 1), ("received", 1)]);
    }

    [Fact]
    public async Task An_answer_that_names_no_version_is_about_the_one_its_sender_knew_when_it_wrote()
    {
        var world = await ReadyAsync();
        var rfq = await RareRfqAsync(world);
        var number = rfq.Text("number")!;
        await AskAsync(world, rfq, world.One);
        var quotation = await AddAsync(world, rfq, world.One, 10m, 100m);
        var before = TimeProvider.System.GetUtcNow();
        await AskAgainAsync(world, quotation);

        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"Our offer for {number}", "Written before the revision came.") { At = before });
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"Our offer for {number}", "Written with the revision on the table."));
        await CheckAsync(world);

        MailsOf(await QuotationAsync(world, quotation.Id())).ShouldBe([("sent", 0), ("received", 0), ("sent", 1), ("received", 1)]);
    }

    /// <summary>People of the organization write from addresses of their own as well, with the mailbox in copy.</summary>
    [Fact]
    public async Task What_a_colleague_writes_to_the_supplier_is_ours_and_what_a_colleague_hands_in_is_the_suppliers()
    {
        const string Colleague = "colleague@example.test";
        var world = await ReadyAsync();
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(world, approver: world.Role, told: [role]);
        var holder = await HolderAsync(world, role);
        var rfq = await RareRfqAsync(world);
        var number = rfq.Text("number")!;
        var asked = await AskAsync(world, rfq, world.One, world.Two);
        string[] supplierAndMailbox = [world.One.Mail, MailTestKit.OrganizationAddress];

        // A reminder answers nothing, and what is said to somebody else about it is theirs.
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"FW: {asked[0].Message.Subject}", "When may we expect your offer?") { To = supplierAndMailbox });
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"FW: {asked[0].Message.Subject}", "Do you know these people?") { To = ["friend@example.test", MailTestKit.OrganizationAddress] });
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"{number}: any news?", "Has anybody answered?"));
        await CheckAsync(world);
        (await QuotationsOfAsync(world, rfq.Id())).ShouldBeEmpty();
        (await ToldAsync(holder)).ShouldBeEmpty();

        // The suppliers answered the colleague, who hands it in: one with the reference of the mail that asked, one with our sheet alone.
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"FW: RE: {asked[0].Message.Subject}", "They sent it to me.") { FromName = "A Colleague" });
        platform.Mailbox.Receive(new IncomingMail(Colleague, "Their offer", "See the sheet.") { FromName = "A Colleague", Files = [Filled(asked[1], 11m, 3m)] });
        await CheckAsync(world);
        var quotations = await QuotationsOfAsync(world, rfq.Id());
        var one = quotations.Single(quotation => quotation.Text("supplierCode") == world.One.Code);
        MailsOf(one).ShouldBe([("sent", 0), ("received", 0)]);
        var handedIn = one.GetProperty("mails").EnumerateArray().Last();
        (handedIn.Text("senderName"), handedIn.Flag("senderIsUnknown")).ShouldBe(("A Colleague", true));
        PricesOf(VersionOf(quotations.Single(quotation => quotation.Text("supplierCode") == world.Two.Code), 0)).ShouldBe([11m, 3m]);
        var told = await ToldAsync(holder);
        told.Count.ShouldBe(2);
        told.ShouldAllBe(item => item.Text("body")!.Contains("It came from an address that is not on record for this supplier.", StringComparison.Ordinal));

        // Now that there is a quotation, what the colleague writes to the supplier is kept with it, as a mail of ours; and by handing one in the colleague has not become the supplier.
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"RE: {asked[0].Message.Subject}", "Could you do better on the valve?") { To = supplierAndMailbox });
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"{number}: shall we take them?", "What do you think?"));
        await CheckAsync(world);
        one = await QuotationAsync(world, one.Id());
        MailsOf(one).ShouldBe([("sent", 0), ("received", 0), ("sent", 0)]);
        one.GetProperty("mails").EnumerateArray().Last().Text("text").ShouldBe("Could you do better on the valve?");
        (await ToldAsync(holder)).Count.ShouldBe(2, "of what we write nobody is told");
        JsonSerializer.Serialize(await QuotationsOfAsync(world, rfq.Id())).ShouldNotContain("What do you think");
    }

    [Fact]
    public async Task A_number_that_stands_for_RFQs_of_two_companies_is_not_guessed_but_counted_and_told()
    {
        var one = await ReadyAsync();
        var two = await SetUpAsync(platform);
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(one, approver: one.Role, told: [role]);
        await ChooseRolesAsync(two, approver: two.Role, told: [role]);
        var holder = await HolderAsync(one, role);
        holder.UseCompany(two.Company);
        var first = await ApprovedRfqAsync(one);
        var second = await ApprovedRfqAsync(two);
        second.Text("number").ShouldBe(first.Text("number"), "each company counts its own");
        var number = RareNumber(first.Id());
        await NumberAsync(first.Id(), number);
        await NumberAsync(second.Id(), number);

        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"Offer for {number}"));
        var status = await CheckAsync(one);
        status.GetProperty("unfiledCount").GetInt32().ShouldBe(1);
        status.IsNull("lastUnfiledAt").ShouldBeFalse();
        (await QuotationsOfAsync(one, first.Id())).ShouldBeEmpty();
        (await QuotationsOfAsync(two, second.Id())).ShouldBeEmpty();
        var told = await ToldAsync(holder);
        told.Select(item => (item.Text("kind"), item.Text("title"), item.Text("link"))).Distinct().ShouldBe([("quotation.inbox_problem", $"A mail that names {number} could not be filed", "/operations/rfq-settings")]);
        told.Count.ShouldBe(2, "one for each company");

        // It is counted once, however often it is looked at.
        using (var other = Reader())
        {
            (await other.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        }

        (await CheckAsync(one)).GetProperty("unfiledCount").GetInt32().ShouldBe(1);
        (await ToldAsync(holder)).Count.ShouldBe(2);

        // Its reference would have told; and once somebody has looked, the counting starts afresh.
        using var looked = await one.Creator.PostAsync($"{Mailbox}/looked", null, one.Company, one.Branch);
        looked.StatusCode.ShouldBe(HttpStatusCode.OK, await looked.Content.ReadAsStringAsync(Ct));
        (await looked.ReadJsonAsync()).GetProperty("unfiledCount").GetInt32().ShouldBe(0);
        var asked = (await AskAsync(two, second, two.One))[0];
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"RE: {asked.Message.Subject}"));
        (await CheckAsync(one)).GetProperty("unfiledCount").GetInt32().ShouldBe(0);
        (await OnlyQuotationAsync(two, second.Id())).Text("supplierCode").ShouldBe(two.One.Code);
        (await QuotationsOfAsync(one, first.Id())).ShouldBeEmpty();
    }

    [Fact]
    public async Task Mails_that_nobody_can_place_are_each_counted_whenever_they_are_found()
    {
        var one = await ReadyAsync();
        var two = await SetUpAsync(platform);
        var first = await ApprovedRfqAsync(one);
        var second = await ApprovedRfqAsync(two);
        var number = RareNumber(first.Id());
        await NumberAsync(first.Id(), number);
        await NumberAsync(second.Id(), number);

        // Two of the very same moment.
        var at = TimeProvider.System.GetUtcNow();
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"Offer for {number}") { At = at });
        platform.Mailbox.Receive(new IncomingMail("other@unheard-of.example", $"Offer for {number}") { At = at });
        await CheckAsync(one);
        (await UnfiledAsync(one)).ShouldBe(2);

        // One that shows up in the mailbox later than the time it carries.
        platform.Mailbox.Receive(new IncomingMail("third@unheard-of.example", $"Offer for {number}") { At = at.AddMinutes(-3) });
        await CheckAsync(one);
        (await UnfiledAsync(one)).ShouldBe(3);

        // Another process finds them all once more, and counts none twice.
        using var other = Reader();
        (await other.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        (await UnfiledAsync(one)).ShouldBe(3);
    }

    [Fact]
    public async Task A_mail_that_is_not_about_an_RFQ_leaves_no_trace()
    {
        var world = await ReadyAsync();
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(world, approver: world.Role, told: [role]);
        var holder = await HolderAsync(world, role);
        var rfq = await RareRfqAsync(world);
        var number = rfq.Text("number")!;
        var asked = (await AskAsync(world, rfq, world.One))[0];
        platform.Mailbox.Receive(new IncomingMail("postmaster@elsewhere.example", "Undeliverable: Reset your password", "The mail to nobody@elsewhere.example could not be delivered."));
        platform.Mailbox.Receive(new IncomingMail(null, "Undeliverable: Your account", $"It said {number}."));
        platform.Mailbox.Receive(new IncomingMail("news@paper.example", "This week's news", "Nothing about any request."));
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"Automatic reply: {asked.Message.Subject}", "I am out of the office until Monday."));
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}", "We have received your mail.")
        {
            Headers = [new MailHeader("Received", "x"), new MailHeader("Auto-Submitted", "auto-replied")],
            Files = [new MailFile("Sales.vcf", "BEGIN:VCARD"u8.ToArray(), "text/vcard"), new MailFile("logo.png", ImageSamples.Png(), "image/png")],
        });
        platform.Mailbox.Receive(new IncomingMail("friend@example.test", $"FW: {number}", "Have you seen this?"));
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", "Offer for RFQ-26-99999", "For an RFQ nobody has."));
        platform.Mailbox.Receive(new IncomingMail("agent@unheard-of.example", $"RE: Request for quotation {number} [Ref 999999999]", "An answer to another installation that uses the same mailbox."));

        JsonElement status = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => status = await CheckAsync(world));

        (await QuotationsOfAsync(world, rfq.Id())).ShouldBeEmpty();
        status.GetProperty("unfiledCount").GetInt32().ShouldBe(0);
        entries.Where(entry => entry.CompanyId == world.Company).ShouldBeEmpty();
        (await ToldAsync(holder)).ShouldBeEmpty();
        SupplierOf(await ReadAsync(world.Buyer, world, Enquiries(rfq.Id())), world.One).Text("status").ShouldBe("sent");
    }

    // ---- what goes out ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_a_person_writes_to_the_supplier_by_hand_is_kept_once_and_nobody_is_told_of_it()
    {
        var world = await ReadyAsync();
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(world, approver: world.Role, told: [role]);
        var holder = await HolderAsync(world, role);
        var rfq = await RareRfqAsync(world);
        var number = rfq.Text("number")!;
        var asked = (await AskAsync(world, rfq, world.One))[0];
        platform.Mailbox.SendByHand(world.One.Mail, $"{number}: a reminder", "Written before there was a quotation.");
        await CheckAsync(world);
        (await QuotationsOfAsync(world, rfq.Id())).ShouldBeEmpty("a mail of ours makes no quotation");

        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [Filled(asked, 10m, 100m)] });
        await CheckAsync(world);
        platform.Mailbox.SendByHand(world.One.Mail, $"RE: RE: {asked.Message.Subject}", "Could you do better on the valve?", new MailFile("Drawing.pdf", Pdf));
        platform.Mailbox.SendByHand("colleague@example.test", $"FW: {asked.Message.Subject}", "What do you think of these prices?");
        await CheckAsync(world);
        await CheckAsync(world);

        var quotation = await OnlyQuotationAsync(world, rfq.Id());
        MailsOf(quotation).ShouldBe([("sent", 0), ("received", 0), ("sent", 0)]);
        var byHand = quotation.GetProperty("mails").EnumerateArray().Last();
        (byHand.Text("text"), byHand.Flag("senderIsUnknown")).ShouldBe(("Could you do better on the valve?", false));
        byHand.GetProperty("files").EnumerateArray().Select(file => file.Text("fileName")).ShouldBe(["Drawing.pdf"]);
        JsonSerializer.Serialize(quotation).ShouldNotContain("What do you think");
        (await ToldAsync(holder)).Count.ShouldBe(1, "of the supplier's reply, and of nothing we wrote");
    }

    [Fact]
    public async Task A_mail_that_comes_back_is_said_on_the_enquiry_or_the_revision_and_its_sender_is_told()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var number = rfq.Text("number")!;
        var asked = await AskAsync(world, rfq, world.One, world.Two);
        platform.Mailbox.Receive(new IncomingMail("postmaster@outlook.example", $"Undeliverable: {asked[0].Message.Subject}", $"Your message to {world.One.Mail} couldn't be delivered."));
        List<Seen> entries = [];
        entries = await ActivityWatch.DuringAsync(platform, () => CheckAsync(world));

        var plan = await ReadAsync(world.Buyer, world, Enquiries(rfq.Id()));
        (SupplierOf(plan, world.One).Text("status"), SupplierOf(plan, world.Two).Text("status")).ShouldBe(("undelivered", "sent"));
        (SupplierOf(plan, world.One).Text("lastError"), SupplierOf(plan, world.Two).Text("lastError")).ShouldBe((EnquiryTexts.CameBack, null), "the card says what to do, and nothing the other mail system wrote");
        (await QuotationsOfAsync(world, rfq.Id())).ShouldBeEmpty("a mail that came back is no quotation");
        var told = (await ToldAsync(world.Buyer)).ShouldHaveSingleItem();
        (told.Text("kind"), told.Text("title"), told.Text("link")).ShouldBe(("quotation.undelivered", $"{number} could not be delivered to {world.One.Code} · {world.One.Name}", $"/operations/rfqs?view={rfq.Id().ToString(CultureInfo.InvariantCulture)}"));
        told.Text("body").ShouldBe(EnquiryTexts.CameBack);
        entries.Where(entry => entry.Description.Contains("could not be delivered", StringComparison.Ordinal)).ShouldHaveSingleItem().Description.ShouldBe($"The enquiry of RFQ '{number}' to supplier '{world.One.Code}' could not be delivered");
        JsonSerializer.Serialize(told).ShouldNotContain("secret-trading");

        // It can be sent again, as a new mail; the notice about the first says nothing about the second.
        await SendEnquiriesAsync(world, rfq.Id(), world.One);
        platform.Delivery.All.ShouldHaveSingleItem().Message.To.ShouldBe(world.One.Mail);
        KeepCopies();
        using (var other = Reader())
        {
            (await other.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        }

        var again = SupplierOf(await ReadAsync(world.Buyer, world, Enquiries(rfq.Id())), world.One);
        (again.Text("status"), again.Text("lastError")).ShouldBe(("sent", null));
        (await ToldAsync(world.Buyer)).Count.ShouldBe(1);

        // The same for a revision, on the quotation.
        var quotation = await AddAsync(world, rfq, world.One, 10m, 100m);
        var made = await RevisedAsync(ReviseAsync(world, quotation, Again(VersionOf(quotation, 0)), send: true, body: "Please confirm your prices.", replyBy: "2027-02-01"));
        await RevisedAsync(world.Buyer.PostAsync($"{At(Quotations, quotation.Id())}/revisions/1/send", new { acknowledgeWarnings = true }, world.Company, world.Branch));
        var revision = KeepCopies()[0];
        platform.Mailbox.Receive(new IncomingMail(null, "Delivery has failed to these recipients or groups:", $"Subject: {revision.Message.Subject}") { Headers = [new MailHeader("Received", "x"), new MailHeader("X-MS-Exchange-Message-Is-Ndr", string.Empty)] });
        await CheckAsync(world);
        var returned = VersionOf(await QuotationAsync(world, quotation.Id()), 1);
        (returned.Text("sending"), returned.Text("lastError")).ShouldBe(("undelivered", EnquiryTexts.CameBack));
        (await ToldAsync(world.Buyer))[0].Text("title").ShouldBe($"Revision 1 of {number} could not be delivered to {world.One.Code} · {world.One.Name}");
        made.GetProperty("made").GetArrayLength().ShouldBe(1);
    }

    /// <summary>The reference stands on a mail that a person forwarded to somebody else, too.</summary>
    [Fact]
    public async Task A_notice_that_names_somebody_else_says_nothing_of_the_supplier_unless_its_addresses_may_have_been_changed()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = (await AskAsync(world, rfq, world.One))[0];
        var notice = new IncomingMail("postmaster@outlook.example", $"Undeliverable: FW: {asked.Message.Subject}", "Your message to friend@elsewhere.example couldn't be delivered.");
        platform.Mailbox.Receive(notice);
        await CheckAsync(world);
        SupplierOf(await ReadAsync(world.Buyer, world, Enquiries(rfq.Id())), world.One).Text("status").ShouldBe("sent");
        (await ToldAsync(world.Buyer)).ShouldBeEmpty();

        // Somebody has changed the supplier since the mail went: the address the notice names can be the one it had then.
        await AdminDb.ExecuteAsync("UPDATE administration.suppliers SET modified_at = now() WHERE id = @id", ("id", world.One.Id));
        platform.Mailbox.Receive(notice);
        await CheckAsync(world);
        SupplierOf(await ReadAsync(world.Buyer, world, Enquiries(rfq.Id())), world.One).Text("status").ShouldBe("undelivered");
        (await ToldAsync(world.Buyer)).ShouldHaveSingleItem().Text("kind").ShouldBe("quotation.undelivered");
    }

    /// <summary>One of the supplier's addresses may well have got it: what it was asked cannot be made undone, or changed behind its back.</summary>
    [Fact]
    public async Task What_came_back_and_cannot_be_sent_again_stays_what_the_supplier_was_asked()
    {
        var world = await ReadyAsync();
        var rfq = await RareRfqAsync(world);
        var asked = await AskAsync(world, rfq, world.One, world.Two);
        platform.Mailbox.Receive(new IncomingMail("postmaster@outlook.example", $"Undeliverable: {asked[0].Message.Subject}", $"Your message to {world.One.Mail} couldn't be delivered."));
        await CheckAsync(world);
        var plan = await ReadAsync(world.Buyer, world, Enquiries(rfq.Id()));
        platform.Delivery.Refuse("The mail service is busy.");
        using (var refused = await world.Buyer.PostAsync(SendingOf(rfq.Id(), plan, world.One), new { acknowledgeWarnings = true }, world.Company, world.Branch))
        {
            await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "mail.delivery_failed");
        }

        platform.Delivery.Reset();
        plan = await ReadAsync(world.Buyer, world, Enquiries(rfq.Id()));
        var card = SupplierOf(plan, world.One);
        (card.Text("status"), card.Flag("canBeSent")).ShouldBe(("undelivered", true));
        card.Text("lastError").ShouldNotBeNull().ShouldContain("The mail service is busy.");

        // Neither its items nor its words.
        var oneLine = new { supplierId = world.One.Id, lineIds = card.GetProperty("lines").EnumerateArray().Take(1).Select(line => line.GetProperty("rfqLineId").GetInt64()).ToArray() };
        using (var less = await world.Buyer.PutAsync(
            Enquiries(rfq.Id()),
            new { version = plan.Version(), subject = plan.Text("subject"), body = plan.Text("body"), replyBy = "2027-01-20", suppliers = new[] { oneLine } },
            world.Company,
            world.Branch))
        {
            await less.ProblemAsync(HttpStatusCode.Conflict, "rfq_enquiry.locked");
        }

        // It is still one of the suppliers that were asked: it can be sent a revision with the others, and its answer is known by our sheet, without any reference.
        var two = await AddAsync(world, rfq, world.Two, 11m, 3m);
        var draft = await ReadAsync(world.Buyer, world, $"{At(Quotations, two.Id())}/revision-draft");
        draft.GetProperty("others").EnumerateArray().Select(other => other.Text("code")).ShouldBe([world.One.Code]);
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, "Our offer") { Files = [Filled(asked[0], 10m, 100m)] });
        await CheckAsync(world);
        var one = (await QuotationsOfAsync(world, rfq.Id())).Single(quotation => quotation.Text("supplierCode") == world.One.Code);
        PricesOf(VersionOf(one, 0)).ShouldBe([10m, 100m]);
    }

    // ---- the reading itself ----------------------------------------------------------------------------------------------------------------

    /// <summary>A reader of its own, as another process has one: it shares the database and the mailbox, and remembers nothing.</summary>
    private SupplierReplyReader Reader(TimeProvider? time = null) =>
        time is null
            ? ActivatorUtilities.CreateInstance<SupplierReplyReader>(platform.Administration.Services)
            : ActivatorUtilities.CreateInstance<SupplierReplyReader>(platform.Administration.Services, time);

    [Fact]
    public async Task A_mailbox_that_cannot_be_read_is_said_at_once_and_told_after_an_hour_and_nothing_is_lost()
    {
        var world = await ReadyAsync();
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(world, approver: world.Role, told: [role]);
        var holder = await HolderAsync(world, role);
        var rfq = await ApprovedRfqAsync(world);
        var asked = (await AskAsync(world, rfq, world.One))[0];
        await CheckAsync(world);

        platform.Mailbox.Refuse("Access is denied to boss@example.test. Check credentials and try again.");
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        using var reader = Reader(clock);
        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Failed);
        var status = await ReadAsync(world.Creator, world, Mailbox);
        status.GetProperty("problem").Text("code").ShouldBe("mail.read_failed");
        status.GetProperty("problem").Text("message").ShouldBe("The mailbox could not be read. Access is denied to (address) Check credentials and try again.");
        status.IsNull("problemSince").ShouldBeFalse();
        status.IsNull("lastReadAt").ShouldBeFalse("it was read before");
        status.Flag("isReading").ShouldBeFalse();
        (await ToldAsync(holder)).ShouldBeEmpty("it may be over in a moment");

        clock.Advance(TimeSpan.FromMinutes(59));
        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Failed);
        (await ToldAsync(holder)).ShouldBeEmpty();
        clock.Advance(TimeSpan.FromMinutes(2));
        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Failed);
        clock.Advance(TimeSpan.FromHours(5));
        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Failed);
        var told = (await ToldAsync(holder)).ShouldHaveSingleItem("once, not every few minutes");
        (told.Text("kind"), told.Text("title"), told.Text("link")).ShouldBe(("quotation.inbox_problem", "The mailbox that suppliers answer to cannot be read", "/operations/rfq-settings"));
        JsonSerializer.Serialize(told).ShouldNotContain("boss@example.test");

        // What came in the meantime is there when it can be read again.
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}") { Files = [Filled(asked, 10m, 100m)] });
        platform.Mailbox.Refuse(null);
        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        (await OnlyQuotationAsync(world, rfq.Id())).Text("supplierCode").ShouldBe(world.One.Code);
        status = await ReadAsync(world.Creator, world, Mailbox);
        (status.IsNull("problem"), status.IsNull("problemSince")).ShouldBe((true, true));
    }

    [Fact]
    public async Task A_mail_whose_file_cannot_be_fetched_holds_up_no_other_and_is_kept_without_it_in_the_end()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = await AskAsync(world, rfq, world.One, world.Two);
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked[0].Message.Subject}") { Files = [new MailFile("Heavy.pdf", Pdf)] });
        platform.Mailbox.Receive(new IncomingMail(world.Two.Mail, $"RE: {asked[1].Message.Subject}") { Files = [Filled(asked[1], 11m, 3m)] });
        platform.Mailbox.Withhold("Heavy.pdf");
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        using var reader = Reader(clock);

        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        (await OnlyQuotationAsync(world, rfq.Id())).Text("supplierCode").ShouldBe(world.Two.Code, "the other one is filed");
        for (var tries = 2; tries <= 5; tries++)
        {
            clock.Advance(TimeSpan.FromMinutes(31));
            (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
            (await QuotationsOfAsync(world, rfq.Id())).Count.ShouldBe(1, "it is tried again, patiently");
        }

        clock.Advance(TimeSpan.FromMinutes(31));
        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        var one = (await QuotationsOfAsync(world, rfq.Id())).Single(quotation => quotation.Text("supplierCode") == world.One.Code);
        var mail = one.GetProperty("mails").EnumerateArray().Last();
        NotesOf(mail).ShouldBe(["file_not_kept"]);
        mail.GetProperty("notes")[0].Text("message").ShouldBe("Not kept here, and still in the mailbox: 'Heavy.pdf' (it could not be read).");
        one.GetProperty("files").GetArrayLength().ShouldBe(0);
        Directory.EnumerateFiles(platform.FilesFolder, "*", SearchOption.AllDirectories).ShouldNotBeEmpty();
    }

    /// <summary>Whose business such a mail is nobody can say, so every company that chose somebody to be told is told that there is one.</summary>
    [Fact]
    public async Task A_mail_that_cannot_be_opened_holds_up_no_other_and_is_counted_and_told_in_the_end()
    {
        var one = await ReadyAsync();
        var two = await SetUpAsync(platform);
        var (role, _) = await RoleAsync(platform);
        await ChooseRolesAsync(one, approver: one.Role, told: [role]);
        await ChooseRolesAsync(two, approver: two.Role, told: [role]);
        var holder = await HolderAsync(one, role);
        holder.UseCompany(two.Company);
        var rfq = await ApprovedRfqAsync(one);
        var asked = await AskAsync(one, rfq, one.One, one.Two);
        platform.Mailbox.Spoil(platform.Mailbox.Receive(new IncomingMail(one.One.Mail, $"RE: {asked[0].Message.Subject}")));
        platform.Mailbox.Spoil(platform.Mailbox.SendByHand("friend@example.test", "Lunch?", "At one."));
        platform.Mailbox.Receive(new IncomingMail(one.Two.Mail, $"RE: {asked[1].Message.Subject}") { Files = [Filled(asked[1], 11m, 3m)] });
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        using var reader = Reader(clock);

        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        (await OnlyQuotationAsync(one, rfq.Id())).Text("supplierCode").ShouldBe(one.Two.Code, "the other one is filed");
        var status = await ReadAsync(one.Creator, one, Mailbox);
        (status.IsNull("problem"), status.GetProperty("unfiledCount").GetInt32()).ShouldBe((true, 0));

        // It is tried again for an hour or so, and not before its time: it takes as long to fail each time.
        var opened = platform.Mailbox.Opened;
        (await reader.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        platform.Mailbox.Opened.ShouldBe(opened);
        await TryAgainAsync(reader, times: 4);
        platform.Mailbox.Opened.ShouldBe(opened + 8, "both of them, each time");
        (await UnfiledAsync(one)).ShouldBe(0);
        (await ProblemsAsync()).ShouldBeEmpty();

        // Then it is given up. One we wrote ourselves is nobody's answer, so only the other one is counted.
        await TryAgainAsync(reader, times: 1);
        (await UnfiledAsync(one)).ShouldBe(1);
        var told = await ProblemsAsync();
        told.Select(item => (item.Text("title"), item.Text("link"))).Distinct().ShouldBe([("A mail in the mailbox that suppliers answer to could not be opened", "/operations/rfq-settings")]);
        told.Count.ShouldBe(2, "one for each company");
        JsonSerializer.Serialize(told).ShouldNotContain("someone@supplier.example");
        await TryAgainAsync(reader, times: 2);
        platform.Mailbox.Opened.ShouldBe(opened + 10, "it is left alone from now on");

        // Another process, which knows nothing of that, tries as long, and tells nobody again.
        using var other = Reader(clock);
        await TryAgainAsync(other, times: 6);
        (await UnfiledAsync(one)).ShouldBe(1);
        (await ProblemsAsync()).Count.ShouldBe(2);

        async Task TryAgainAsync(SupplierReplyReader by, int times)
        {
            for (var at = 0; at < times; at++)
            {
                clock.Advance(TimeSpan.FromMinutes(31));
                (await by.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
            }
        }

        async Task<List<JsonElement>> ProblemsAsync() => (await ToldAsync(holder)).FindAll(item => item.Text("kind") == "quotation.inbox_problem");
    }

    /// <summary>The clock of the mail service, or of whoever wrote the mail, can be wrong. Were the reading to go on from there, it would pass over everything until then.</summary>
    [Fact]
    public async Task A_mail_with_a_time_to_come_is_filed_and_so_is_what_comes_after_it()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = await AskAsync(world, rfq, world.One, world.Two);
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked[0].Message.Subject}") { At = TimeProvider.System.GetUtcNow().AddDays(3) });
        await CheckAsync(world);
        (await OnlyQuotationAsync(world, rfq.Id())).Text("supplierCode").ShouldBe(world.One.Code);

        platform.Mailbox.Receive(new IncomingMail(world.Two.Mail, $"RE: {asked[1].Message.Subject}"));
        await CheckAsync(world);
        (await QuotationsOfAsync(world, rfq.Id())).Select(quotation => quotation.Text("supplierCode")).ShouldBe([world.One.Code, world.Two.Code], ignoreOrder: true);

        // The same for a process that starts anew from where the reading stands.
        platform.Mailbox.Receive(new IncomingMail(world.Two.Mail, $"RE: {asked[1].Message.Subject}", "One more word."));
        using var other = Reader();
        (await other.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        MailsOf((await QuotationsOfAsync(world, rfq.Id())).Single(quotation => quotation.Text("supplierCode") == world.Two.Code)).ShouldBe([("sent", 0), ("received", 0), ("received", 0)]);
    }

    [Fact]
    public async Task One_round_reads_at_a_time_and_one_that_was_cut_off_lets_go()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = (await AskAsync(world, rfq, world.One))[0];
        await CheckAsync(world);
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}"));

        // Another process reads at this moment.
        await AdminDb.ExecuteAsync("UPDATE administration.supplier_reply_inboxes SET lease_until = now() + interval '5 minutes'");
        var status = await CheckAsync(world);
        status.Flag("isReading").ShouldBeTrue();
        (await QuotationsOfAsync(world, rfq.Id())).ShouldBeEmpty();

        // It died, and its hold ran out.
        await AdminDb.ExecuteAsync("UPDATE administration.supplier_reply_inboxes SET lease_until = now() - interval '1 second'");
        (await CheckAsync(world)).Flag("isReading").ShouldBeFalse();
        (await QuotationsOfAsync(world, rfq.Id())).Count.ShouldBe(1);

        // Two that start at the very same moment: one reads, and nothing is filed twice.
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}", "The second."));
        using var one = Reader();
        using var two = Reader();
        var rounds = await Task.WhenAll(one.ReadAsync(Ct), two.ReadAsync(Ct));
        rounds.ShouldContain(ReplyRound.Read);
        await CheckAsync(world);
        MailsOf(await OnlyQuotationAsync(world, rfq.Id())).Length.ShouldBe(3);
    }

    [Fact]
    public async Task More_mails_than_are_read_at_once_are_all_read_in_one_round()
    {
        var world = await ReadyAsync();
        var rfq = await ApprovedRfqAsync(world);
        var asked = (await AskAsync(world, rfq, world.One))[0];
        for (var at = 0; at < 45; at++)
        {
            platform.Mailbox.Receive(new IncomingMail("news@paper.example", $"News {at.ToString(CultureInfo.InvariantCulture)}", "Nothing about any request."));
        }

        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"RE: {asked.Message.Subject}"));
        await CheckAsync(world);
        MailsOf(await OnlyQuotationAsync(world, rfq.Id())).ShouldBe([("sent", 0), ("received", 0)]);
    }

    [Fact]
    public async Task How_the_reading_stands_is_seen_with_the_settings_and_having_it_read_takes_the_right_to_change_them()
    {
        var world = await SetUpAsync(platform);
        var viewer = await PersonAsync(world, PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View);

        // Nothing is set up: it says so, in words to act on.
        var status = await ReadAsync(viewer, world, Mailbox);
        (status.Flag("isEnabled"), status.IsNull("address"), status.IsNull("lastReadAt")).ShouldBe((true, true, true));
        status.GetProperty("problem").Text("message").ShouldNotBeNullOrEmpty();

        // A mail server only takes mail to send.
        await MailTestKit.SendThroughAMailServerAsync(platform);
        status = await ReadAsync(viewer, world, Mailbox);
        (status.Text("address"), status.GetProperty("problem").Text("code")).ShouldBe((MailTestKit.OrganizationAddress, "mail.cannot_be_read"));

        foreach (var url in new[] { $"{Mailbox}/check", $"{Mailbox}/looked" })
        {
            using var refused = await viewer.PostAsync(url, null, world.Company, world.Branch);
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        var stranger = await PersonAsync(world, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        using var unseen = await stranger.GetAsync(Mailbox, world.Company, world.Branch);
        unseen.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
