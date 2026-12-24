using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Mail;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Identity;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.Services.IntegrationTests.Support.ComparisonKit;
using static CompanyERP.Services.IntegrationTests.Support.CostSheetKit;
using static CompanyERP.Services.IntegrationTests.Support.ProposalKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What the customer answers by mail (docs/adr/0071), from the organization's mailbox to the Mails tab of the proposal and the bell of whoever sent it: each mail on the version it answers, once, and never taken
/// for a supplier's quotation; and nothing concluded from it. The same mailbox and the same reading as for suppliers (<see cref="SupplierRepliesTests"/>).
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ProposalRepliesTests(PlatformFixture platform) : IAsyncLifetime
{
    private const string Mailbox = $"{QuotationKit.RfqSettings}/mailbox";

    private static readonly byte[] Letter = SampleFiles.Pdf(["Our remarks on your proposal"]);

    public ValueTask InitializeAsync() => ClearAsync();

    public ValueTask DisposeAsync() => ClearAsync();

    private async ValueTask ClearAsync()
    {
        await MailTestKit.ClearOrganizationAsync();
        await AdminDb.ExecuteAsync("DELETE FROM administration.supplier_reply_inboxes");
        platform.Delivery.Reset();
        platform.Mailbox.Reset();
    }

    /// <param name="Sender">Who sent it to the customer. Somebody else made it.</param>
    private sealed record Offered(CostWorld World, JsonElement Rfq, JsonElement Proposal, AdminPerson Sender)
    {
        public string Number => Proposal.Text("number")!;

        public string RfqNumber => Rfq.Text("number")!;
    }

    /// <summary>
    /// The plan's example with a proposal that nobody has sent yet, whose number and whose RFQ's number no other company has: every company counts its own, and a mail that names nothing else would rightly be
    /// left alone.
    /// </summary>
    private async Task<Offered> ReadyAsync()
    {
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        var world = await ProposalKit.SetUpAsync(platform);
        var (rfq, _, _) = await ApprovedAsync(world, side: new CustomerSide("Aisha Rahman", CustomerMail, "Habshan"));
        var made = await OfferAsync(world, rfq);
        var (number, rfqNumber) = (Rare("PRP", made.Id()), Rare("RFQ", rfq.Id()));
        await AdminDb.ExecuteAsync("UPDATE administration.rfqs SET number = @number WHERE id = @id", ("number", rfqNumber), ("id", rfq.Id()));
        await AdminDb.ExecuteAsync(
            "UPDATE administration.proposal_revisions SET subject = replace(subject, @old, @number), body = replace(body, @old, @number) WHERE proposal_id = @id",
            ("old", made.Text("number")!),
            ("number", number),
            ("id", made.Id()));
        await AdminDb.ExecuteAsync("UPDATE administration.proposals SET number = @number WHERE id = @id", ("number", number), ("id", made.Id()));

        // A real person of Identity: the mail service sends for nobody else.
        var sender = await AdminPerson.ForUserAsync(platform, await TestAccounts.CreateUserAsync(platform.Identity.Services), Offering());
        sender.UseCompany(world.Company, allBranches: false);
        sender.AddBranch(world.Company, world.Branch);
        return new Offered(
            world,
            await QuotationKit.ReadAsync(world.Quoted.Creator, world.Quoted, QuotationKit.At(QuotationKit.Rfqs, rfq.Id())),
            await ProposalAsync(world, made),
            sender);

        static string Rare(string kind, long id) => string.Create(CultureInfo.InvariantCulture, $"{kind}-26-{id:D9}");
    }

    /// <summary>Sends the latest version and puts the copy of the mail into the mailbox, as the mail service does.</summary>
    private async Task<(Offered Offered, DeliveredMail Mail)> SendAsync(Offered offered, Action<ProposalForm>? change = null)
    {
        platform.Delivery.Reset();
        var form = ProposalForm.Ready(offered.Proposal);
        change?.Invoke(form);
        var sent = await OkAsync(offered.Sender.PostAsync($"{ProposalKit.At(offered.Proposal)}/send", form.Body(), offered.World.Company, offered.World.Branch));
        var mail = platform.Delivery.All.ShouldHaveSingleItem();
        platform.Mailbox.KeepCopyOf(mail);
        platform.Delivery.Reset();
        return (offered with { Proposal = sent }, mail);
    }

    private async Task<(Offered Offered, DeliveredMail Mail)> SentAsync() => await SendAsync(await ReadyAsync());

    /// <summary>Has the mailbox read, as a person does with Check now, and answers how it stands.</summary>
    private static async Task<JsonElement> CheckAsync(Offered offered)
    {
        using var response = await offered.World.Quoted.Creator.PostAsync($"{Mailbox}/check", null, offered.World.Company, offered.World.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static Task<JsonElement> NowAsync(Offered offered) => ProposalAsync(offered.World, offered.Proposal);

    private static (string? Direction, int Version)[] MailsIn(JsonElement proposal) => [.. MailsOf(proposal).Select(mail => (mail.Text("direction"), mail.GetProperty("revision").GetInt32()))];

    private static string[] NotesOf(JsonElement mail) => [.. mail.GetProperty("notes").EnumerateArray().Select(note => note.Text("code")!)];

    /// <summary>How many mails each supplier quotation of the RFQ holds. The two were made by hand, so none until a supplier writes.</summary>
    private static async Task<int[]> QuotationMailsAsync(Offered offered)
    {
        var page = await QuotationKit.ReadAsync(offered.World.Buyer, offered.World.Quoted, $"{QuotationKit.Quotations}?rfqId={offered.Rfq.Id().ToString(CultureInfo.InvariantCulture)}&sortBy=createdAt&sortDirection=asc");
        var counts = new List<int>();
        foreach (var row in page.GetProperty("items").EnumerateArray())
        {
            counts.Add((await QuotationKit.QuotationAsync(offered.World.Quoted, row.Id())).GetProperty("mails").GetArrayLength());
        }

        return [.. counts];
    }

    // ---- an answer --------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_the_customer_answers_is_put_with_its_proposal_once_and_only_whoever_sent_it_is_told()
    {
        var (offered, mail) = await SentAsync();
        var (world, number) = (offered.World, offered.Number);

        // Somebody who is told of what suppliers write, and who may see proposals as well.
        var (role, _) = await QuotationKit.RoleAsync(platform);
        await QuotationKit.ChooseRolesAsync(world.Quoted, approver: world.Quoted.Role, told: [role]);
        var colleague = await QuotationKit.PersonAsync(world.Quoted, [.. Offering(), PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View]);
        colleague.HoldRole(role);

        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"RE: {mail.Message.Subject}", "Dear Sir,\n\nplease give us 5% less on the valve.\n\nRegards")
        {
            FromName = "Aisha Rahman",
            Files = [new MailFile("Our remarks.pdf", Letter, "application/pdf"), new MailFile("terms.pdf", "MZ this is a program"u8.ToArray(), "application/pdf")],
        });
        JsonElement status = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => status = await CheckAsync(offered));
        (status.IsNull("problem"), status.GetProperty("unfiledCount").GetInt32()).ShouldBe((true, 0));

        // What they wrote is there to read, and decides nothing.
        var proposal = await NowAsync(offered);
        (proposal.Text("status"), Shown(proposal).Text("sending"), proposal.IsNull("repliedAt")).ShouldBe(("sent", "sent", false));
        MailsIn(proposal).ShouldBe([("sent", 0), ("received", 0)]);
        var answer = MailsOf(proposal).Last();
        (answer.Text("senderName"), answer.Text("senderAddress"), answer.Flag("senderIsUnknown"), answer.Flag("senderCheckFailed"), answer.Text("subject")).ShouldBe(("Aisha Rahman", CustomerMail, false, false, $"RE: {mail.Message.Subject}"));
        answer.Text("text").ShouldNotBeNull().ShouldContain("5% less on the valve");
        NotesOf(answer).ShouldBe(["file_not_kept"]);
        var file = FilesOf(proposal, "mail").ShouldHaveSingleItem();
        (file.Text("fileName"), file.GetProperty("revision").GetInt32(), file.GetProperty("mailId").GetInt64(), file.Flag("canRemove")).ShouldBe(("Our remarks.pdf", 0, answer.Id(), false));
        using (var kept = await world.Buyer.GetAsync(FileAt(proposal, file), world.Company, world.Branch))
        {
            (await kept.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Letter);
        }

        await RefusedAsync(world.Buyer.DeleteAsync(FileAt(proposal, file), world.Company, world.Branch), HttpStatusCode.Conflict, "proposal.file_stays");
        (await QuotationMailsAsync(offered)).ShouldBe([0, 0], "it is no supplier's");

        // Whoever sent it is told: neither whoever made it, nor those who are told of suppliers.
        var told = (await BellAsync(offered.Sender)).ShouldHaveSingleItem();
        (told.Text("kind"), told.Text("title"), told.Text("body"), told.Text("link"))
            .ShouldBe(("proposal.replied", $"{QuotationKit.CustomerName} replied to {number}", "1 file came with it.", $"/operations/proposals?view={offered.Proposal.Id().ToString(CultureInfo.InvariantCulture)}"));
        (await BellAsync(world.Buyer)).Select(one => one.Text("kind")).ShouldBe(["cost_sheet.approved"]);
        (await BellAsync(colleague)).ShouldBeEmpty();
        var row = (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Proposals}?sortBy=repliedAt&sortDirection=desc")).GetProperty("items").EnumerateArray().First();
        (row.Text("number"), row.IsNull("repliedAt")).ShouldBe((number, false));

        // The log says that it came, for whom and to what; not what they wrote, nor who.
        var logged = entries.Where(entry => entry.Type == "ReceiveProposalReply").ShouldHaveSingleItem();
        (logged.Description, logged.RecordId, logged.CompanyId, logged.BranchId).ShouldBe(($"Received a reply of the customer to proposal '{number}' (Original)", ActivityWatch.Id(offered.Proposal.Id()), world.Company, world.Branch));
        logged.UserId.ShouldBeOneOf(null, SystemIdentity.SystemUserId);
        var everything = Logged(entries);
        foreach (var secret in new[] { "Aisha", "gulf-gas", "5% less", "remarks", "terms.pdf", "Dear Sir" })
        {
            everything.ShouldNotContain(secret, Case.Insensitive);
        }

        // Read again, by this process or by one that remembers nothing, it is there once.
        await CheckAsync(offered);
        using (var other = ActivatorUtilities.CreateInstance<SupplierReplyReader>(platform.Administration.Services))
        {
            (await other.ReadAsync(Ct)).ShouldBe(ReplyRound.Read);
        }

        MailsIn(await NowAsync(offered)).Length.ShouldBe(2);
        (await BellAsync(offered.Sender)).Length.ShouldBe(1);
    }

    [Fact]
    public async Task Without_the_reference_the_number_and_the_address_say_whose_a_mail_is()
    {
        var (offered, _) = await SentAsync();
        var world = offered.World;

        // The number of the proposal was told to the customer only, so whoever names it writes for the customer; that nobody knows the address is pointed out.
        platform.Mailbox.Receive(new IncomingMail("projects@elsewhere.example", "Your offer", $"About {offered.Number.ToLowerInvariant()}: can you deliver in May?") { FromName = "Omar" });
        await CheckAsync(offered);
        var stranger = MailsOf(await NowAsync(offered)).Last();
        (stranger.Text("direction"), stranger.Text("senderName"), stranger.Flag("senderIsUnknown")).ShouldBe(("received", "Omar", true));
        (await BellAsync(offered.Sender)).ShouldHaveSingleItem().Text("body").ShouldBe("Open it to read what they wrote. It came from an address that is not on record for this customer.");

        // The same number of our RFQ, once from the customer and once from a supplier: each to its own. A mail that names nothing of ours stays where it is, unmentioned.
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"Question about {offered.RfqNumber}", "When will we have it?"));
        platform.Mailbox.Receive(new IncomingMail(world.One.Mail, $"Our offer for {offered.RfqNumber}", "As agreed on the telephone."));
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"Your offer for {QuotationKit.CustomerRfqNumber}", "Any news?"));
        (await CheckAsync(offered)).GetProperty("unfiledCount").GetInt32().ShouldBe(0);
        var proposal = await NowAsync(offered);
        MailsIn(proposal).ShouldBe([("sent", 0), ("received", 0), ("received", 0)]);
        MailsOf(proposal).Last().Text("text").ShouldBe("When will we have it?");
        (await QuotationMailsAsync(offered)).ShouldBe([1, 0]);
        proposal.GetRawText().ShouldNotContain("As agreed on the telephone");
    }

    /// <summary>The gap this closes: such a mail used to become a supplier's quotation with the supplier left to choose.</summary>
    [Fact]
    public async Task What_the_customer_writes_before_it_was_sent_anything_is_counted_and_made_no_quotation()
    {
        var offered = await ReadyAsync();
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"Status of {offered.RfqNumber}?", "We are waiting."));
        (await CheckAsync(offered)).GetProperty("unfiledCount").GetInt32().ShouldBe(1);
        MailsOf(await NowAsync(offered)).ShouldBeEmpty();
        (await QuotationMailsAsync(offered)).ShouldBe([0, 0]);
        (await BellAsync(offered.Sender)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_answer_lands_on_the_version_it_names_or_on_the_one_its_writer_had()
    {
        var (offered, first) = await SentAsync();
        var world = offered.World;
        var sheet = (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}?rfqId={offered.Rfq.Id().ToString(CultureInfo.InvariantCulture)}")).GetProperty("items")[0];
        await OkAsync(RevisingAsync(world, offered.Proposal, "5% less on the valve"));
        await ApproveAsync(world, await SheetAsync(world, sheet));
        var before = TimeProvider.System.GetUtcNow();
        var (revised, second) = await SendAsync(offered with { Proposal = await NowAsync(offered) });

        // A late answer to the first; one to the second; two that name no version, of which one was written before the second came; and one that names a version nobody has sent.
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"RE: {first.Message.Subject}", "To the first"));
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"RE: {second.Message.Subject}", "To the second"));
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, offered.Number, "Written before") { At = before });
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, offered.Number, "Written after"));
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"RE: {MailReferences.Append(offered.Number, offered.Proposal.Id(), 7)}", "To none"));
        await CheckAsync(offered);

        var mails = MailsOf(await NowAsync(offered)).Where(mail => mail.Text("direction") == "received").ToDictionary(mail => mail.Text("text")!, mail => (mail.GetProperty("revision").GetInt32(), string.Join(' ', NotesOf(mail))));
        mails.ShouldBe(
            new Dictionary<string, (int, string)> { ["To the first"] = (0, string.Empty), ["To the second"] = (1, string.Empty), ["Written before"] = (0, string.Empty), ["Written after"] = (1, string.Empty), ["To none"] = (1, "version_unknown") },
            ignoreOrder: true);
        (await BellAsync(offered.Sender)).Select(note => note.Text("title")).Distinct().ShouldBe([$"{QuotationKit.CustomerName} replied to {offered.Number}, Revision 1", $"{QuotationKit.CustomerName} replied to {offered.Number}"], ignoreOrder: true);
        revised.Proposal.GetProperty("latestRevision").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task An_answer_after_the_end_is_kept_and_told_and_opens_nothing()
    {
        var (offered, mail) = await SentAsync();
        await OkAsync(FinalisingAsync(offered.World, offered.Proposal, "4500012345"));
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"RE: {mail.Message.Subject}", "One more thing.") { IsJunk = true });
        await CheckAsync(offered);
        var proposal = await NowAsync(offered);
        (proposal.Text("status"), MailsIn(proposal).Length, NotesOf(MailsOf(proposal).Last()).Single()).ShouldBe(("finalised", 2, "from_junk"));
        (await BellAsync(offered.Sender)).ShouldHaveSingleItem().Text("kind").ShouldBe("proposal.replied");
    }

    // ---- what goes out ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_mail_that_came_back_is_said_and_goes_out_again_to_another_address_with_the_same_files()
    {
        var (offered, mail) = await SentAsync();
        var (world, number) = (offered.World, offered.Number);

        // A notice about somebody a person forwarded it to says nothing about the customer.
        platform.Mailbox.Receive(new IncomingMail("postmaster@outlook.example", $"Undeliverable: FW: {mail.Message.Subject}", "Your message to friend@elsewhere.example couldn't be delivered."));
        await CheckAsync(offered);
        Shown(await NowAsync(offered)).Text("sending").ShouldBe("sent");

        platform.Mailbox.Receive(new IncomingMail("postmaster@outlook.example", $"Undeliverable: {mail.Message.Subject}", $"Your message to {CustomerMail} couldn't be delivered."));
        var entries = await ActivityWatch.DuringAsync(platform, () => CheckAsync(offered));
        var proposal = await NowAsync(offered);
        (proposal.Text("status"), Shown(proposal).Text("sending"), Shown(proposal).Flag("canBeSent"), Shown(proposal).Flag("mailIsChangeable"), Shown(proposal).Flag("isChangeable")).ShouldBe(("sent", "undelivered", true, true, false));
        MailsIn(proposal).ShouldBe([("sent", 0)], "a notice is no answer");
        var told = (await BellAsync(offered.Sender)).ShouldHaveSingleItem();
        (told.Text("kind"), told.Text("title"), told.Text("body")).ShouldBe(("proposal.undelivered", $"{number} could not be delivered to {QuotationKit.CustomerName}", ProposalTexts.CameBack));
        entries.ShouldHaveSingleItem().Description.ShouldBe($"The original of proposal '{number}' could not be delivered to the customer");

        // One of the addresses may have got it, so what it says stays, and so does the cost sheet. The address and the words of the mail can be put right.
        var changed = ProposalForm.Of(proposal);
        changed.PaymentTerms = "Cash";
        await RefusedAsync(ProposalKit.SavingAsync(world, proposal, changed), HttpStatusCode.Conflict, "proposal.not_changeable");
        var sheet = (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}?rfqId={offered.Rfq.Id().ToString(CultureInfo.InvariantCulture)}")).GetProperty("items")[0];
        await RefusedAsync(TakingBackAsync(world, await SheetAsync(world, sheet)), HttpStatusCode.Conflict, "cost_sheet.proposal_sent");

        var (again, second) = await SendAsync(offered with { Proposal = proposal }, form =>
        {
            form.Recipient = "buying@gulf-gas.example";
            form.Text = $"Our proposal {number}, once more.";
        });
        (second.Message.To, second.Message.Subject).ShouldBe(("buying@gulf-gas.example", mail.Message.Subject), "an answer to either is an answer to this version");
        second.Message.Attachments.Select(file => Convert.ToHexString(file.Content)).ShouldBe(mail.Message.Attachments.Select(file => Convert.ToHexString(file.Content)), "it is the same document");
        (Shown(again.Proposal).Text("sending"), Shown(again.Proposal).IsNull("lastError"), FilesOf(again.Proposal, "document").Length).ShouldBe(("sent", true, 2));
        MailsIn(again.Proposal).ShouldBe([("sent", 0), ("sent", 0)]);

        // The new address is the customer's from now on; and once it has answered, a late notice changes nothing.
        platform.Mailbox.Receive(new IncomingMail("buying@gulf-gas.example", $"RE: {second.Message.Subject}", "Thank you."));
        await CheckAsync(offered);
        platform.Mailbox.Receive(new IncomingMail("postmaster@outlook.example", $"Undeliverable: {second.Message.Subject}", "Your message to buying@gulf-gas.example couldn't be delivered."));
        await CheckAsync(offered);
        proposal = await NowAsync(offered);
        (Shown(proposal).Text("sending"), MailsOf(proposal).Last().Flag("senderIsUnknown")).ShouldBe(("sent", false));
        (await BellAsync(offered.Sender)).Select(note => note.Text("kind")).ShouldBe(["proposal.replied", "proposal.undelivered"]);
    }

    [Fact]
    public async Task What_our_own_people_write_to_the_customer_is_kept_and_nobody_is_told()
    {
        const string Colleague = "colleague@example.test";
        var (offered, mail) = await SentAsync();
        platform.Mailbox.SendByHand(CustomerMail, $"{offered.Number}: a reminder", "Did you have time to look at it?", new MailFile("Drawing.pdf", Letter));
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"FW: {mail.Message.Subject}", "May we call you about it?") { To = [CustomerMail, MailTestKit.OrganizationAddress] });
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"FW: {mail.Message.Subject}", "What do you think of these prices?") { To = ["friend@example.test", MailTestKit.OrganizationAddress] });
        var entries = await ActivityWatch.DuringAsync(platform, () => CheckAsync(offered));
        await CheckAsync(offered);

        var proposal = await NowAsync(offered);
        MailsIn(proposal).ShouldBe([("sent", 0), ("sent", 0), ("sent", 0)], "the copy of the application's own mail is not a fourth");
        MailsOf(proposal).Skip(1).Select(one => one.Text("text")).ShouldBe(["Did you have time to look at it?", "May we call you about it?"]);
        FilesOf(proposal, "mail").Single().Text("fileName").ShouldBe("Drawing.pdf");
        proposal.IsNull("repliedAt").ShouldBeTrue();
        proposal.GetRawText().ShouldNotContain("What do you think of these prices");
        (await BellAsync(offered.Sender)).ShouldBeEmpty();
        entries.Select(entry => entry.Description).ShouldBe(Enumerable.Repeat($"Kept a mail that was written to the customer by hand, with the original of proposal '{offered.Number}'", 2));

        // What the customer answered a colleague, who hands it in, is the customer's.
        platform.Mailbox.Receive(new IncomingMail(Colleague, $"FW: RE: {mail.Message.Subject}", "They sent it to me.") { FromName = "A Colleague" });
        await CheckAsync(offered);
        MailsIn(await NowAsync(offered)).Last().ShouldBe(("received", 0));
        (await BellAsync(offered.Sender)).ShouldHaveSingleItem().Text("kind").ShouldBe("proposal.replied");
    }

    /// <summary>Whoever may not see proposals reads nothing of what a customer wrote, wherever they look.</summary>
    [Fact]
    public async Task What_the_customer_wrote_is_for_those_who_may_see_proposals()
    {
        var (offered, mail) = await SentAsync();
        platform.Mailbox.Receive(new IncomingMail(CustomerMail, $"RE: {mail.Message.Subject}", "A word in confidence.") { Files = [new MailFile("Letter.pdf", Letter)] });
        await CheckAsync(offered);
        var proposal = await NowAsync(offered);
        var other = await QuotationKit.PersonAsync(offered.World.Quoted, PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View, PermissionCodes.Operations.Activity.CostSheets.CostSheet.View);
        await RefusedAsync(other.GetAsync(ProposalKit.At(proposal), offered.World.Company, offered.World.Branch), HttpStatusCode.Forbidden, "auth.permission_denied");
        await RefusedAsync(other.GetAsync(FileAt(proposal, FilesOf(proposal, "mail")[0]), offered.World.Company, offered.World.Branch), HttpStatusCode.Forbidden, "auth.permission_denied");
        (await QuotationKit.ReadAsync(offered.World.Buyer, offered.World.Quoted, Proposals)).GetRawText().ShouldNotContain("in confidence", Case.Insensitive, "the list says when, not what");
    }

    private static async Task<JsonElement> RefusedAsync(Task<HttpResponseMessage> asking, HttpStatusCode status, string code)
    {
        using var response = await asking;
        return await response.ProblemAsync(status, code);
    }
}
