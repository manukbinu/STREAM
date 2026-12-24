using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.ComparisonKit;
using static CompanyERP.Services.IntegrationTests.Support.CostSheetKit;
using static CompanyERP.Services.IntegrationTests.Support.ProposalKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The rounds a proposal goes through with its customer (docs/adr/0071), through real HTTP on the real databases: sent by mail or some other way, revised together with the price comparison and the cost sheet it
/// stands on, finalised or not accepted, and opened again; what holds what, and what nobody can do any more. The mail is taken by a mail service that keeps it (<see cref="CapturedDelivery"/>).
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ProposalRoundsTests(PlatformFixture platform) : IAsyncLifetime
{
    private static readonly byte[] Order = SampleFiles.Pdf(["Purchase order 4500012345"]);

    public ValueTask InitializeAsync() => ClearAsync();

    public ValueTask DisposeAsync() => ClearAsync();

    private async ValueTask ClearAsync()
    {
        await MailTestKit.ClearOrganizationAsync();
        platform.Delivery.Reset();
        platform.Mailbox.Reset();
    }

    private async Task<(CostWorld World, JsonElement Rfq, JsonElement Comparison, JsonElement Sheet, JsonElement Proposal)> ReadyAsync()
    {
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        return await OfferedAsync(platform);
    }

    // ---- the whole way ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task From_the_first_proposal_over_a_revision_to_the_order_and_open_again()
    {
        var (world, rfq, comparison, sheet, made) = await ReadyAsync();
        var (number, rfqNumber) = (made.Text("number")!, rfq.Text("number")!);

        // It goes to the customer from the organization's mailbox, with both files, and its subject ends in what a reply is found by.
        var form = ProposalForm.Ready(made);
        form.Cc = ["omar@gulf-gas.example"];
        JsonElement sent = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => sent = await SendAsync(world, made, form));
        var mail = platform.Delivery.All.ShouldHaveSingleItem();
        (mail.Route.SenderAddress, mail.Message.To, string.Join(',', mail.Message.Cc)).ShouldBe((MailTestKit.OrganizationAddress, CustomerMail, "omar@gulf-gas.example"));
        mail.Message.Subject.ShouldBe($"Proposal {number} for your RFQ {QuotationKit.CustomerRfqNumber} [Ref {made.Id()}]");
        mail.Message.Attachments.Select(file => file.FileName).ShouldBe([$"{number}.pdf", $"{number}.xlsx"]);
        (sent.Text("status"), Shown(sent).Text("sending"), Shown(sent).Flag("isChangeable"), Shown(sent).Flag("canBeSent"), Shown(sent).GetProperty("attempts").GetInt32(), sent.IsNull("sentAt")).ShouldBe(("sent", "sent", false, false, 1, false));
        MailsOf(sent).Select(one => (one.Text("direction"), one.GetProperty("revision").GetInt32(), one.Text("subject"), one.Text("text"))).ShouldBe([("sent", 0, mail.Message.Subject, form.Text)], "kept as it was sent");
        FilesOf(sent, "document").Length.ShouldBe(2);
        entries.Select(entry => (entry.Type, entry.Description)).ShouldBe(
        [
            ("Update", $"Changed the validity and the recipients in proposal '{number}'"),
            ("SendProposal", $"Sent proposal '{number}' (Original) of RFQ '{rfqNumber}' to the customer"),
        ]);

        // From now on the cost sheet holds what the customer has been told, and the comparison what that is made of.
        var held = await RefusedAsync(TakingBackAsync(world, await SheetAsync(world, sheet)), HttpStatusCode.Conflict, "cost_sheet.proposal_sent");
        held.Text("detail").ShouldNotBeNull().ShouldContain(number);
        await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(comparison)}/change-again", null, world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.cost_sheet_submitted");
        var late = ProposalForm.Of(sent);
        late.PaymentTerms = "Cash";
        await RefusedAsync(ProposalKit.SavingAsync(world, sent, late), HttpStatusCode.Conflict, "proposal.not_changeable");

        // The customer wants two valves more and a better price. All three records begin their next version in one save.
        JsonElement revised = default;
        entries = await ActivityWatch.DuringAsync(platform, async () => revised = await OkAsync(RevisingAsync(world, sent, "Two valves more, and 5% off")));
        entries.Select(entry => (entry.Entity, entry.Description)).ShouldBe(
        [
            ("PriceComparison", $"Started Revision 1 of price comparison '{comparison.Text("number")}' for proposal '{number}', as a copy"),
            ("CostSheet", $"Started Revision 1 of cost sheet '{sheet.Text("number")}' for proposal '{number}'"),
            ("Proposal", $"Started Revision 1 of proposal '{number}'"),
        ], ignoreOrder: true);
        (revised.Text("status"), revised.GetProperty("latestRevision").GetInt32(), Shown(revised).Text("changeNote"), revised.Flag("canRemoveRevision"), Shown(revised).Flag("isChangeable")).ShouldBe(("draft", 1, "Two valves more, and 5% off", true, true));
        VersionsOf(revised).ShouldBe([(1, "not_sent"), (0, "sent")]);
        Shown(revised).Text("subject").ShouldBe($"Revision 1 of proposal {number} for your RFQ {QuotationKit.CustomerRfqNumber}");
        (Shown(revised).Text("recipient"), Shown(revised).GetProperty("validityDays").GetInt32()).ShouldBe((CustomerMail, 30), "what was agreed on before is still there");
        CodesOf(revised, "problems").ShouldBe(["cost_sheet_open"]);
        Sums(revised).ShouldBe((null, null, null));

        // Quantities are the comparison's: it is opened, changed and completed again.
        var compared = await ComparisonKit.ReadAsync(world.Quoted, comparison);
        (compared.Text("status"), compared.GetProperty("revision").GetInt32(), Selected(compared).Length).ShouldBe(("completed", 1, 3));
        var open = await ChangeAgainAsync(world.Quoted, compared);
        var more = ComparisonForm.Of(open).Quantity(2, 4);
        await CompleteAsync(world.Quoted, open, ComparisonForm.Of(open).Quantity(2, 4).Restamped(await ComparisonKit.PreviewAsync(world.Quoted, open, more)));

        // The cost sheet kept everything that was set, shows what each item was sold for before, and is approved again.
        var costed = await SheetAsync(world, sheet);
        (costed.Text("status"), costed.GetProperty("revision").GetInt32(), Number(Figures(costed), "profitPercent"), Figures(costed).GetProperty("charges").GetArrayLength()).ShouldBe(("draft", 1, 10m, 1));
        Items(costed).Select(item => Number(item, "previousUnitPrice")).ShouldBe([15.73m, 1331m, 2.42m]);
        await RefusedAsync(SendingAsync(world, revised, ProposalForm.Of(revised)), HttpStatusCode.UnprocessableEntity, "proposal.not_ready");
        var approved = await ApproveAsync(world, costed, CostSheetForm.Of(costed).At(5));
        var total = Totals(approved).Total!.Value;
        total.ShouldNotBe(2940.30m);

        // What was looked at before is not what would go out now.
        await RefusedAsync(SendingAsync(world, revised, ProposalForm.Of(revised)), HttpStatusCode.Conflict, "proposal.prices_changed");
        revised = await ProposalAsync(world, revised);
        (Sums(revised).Total, ProposalKit.ItemOf(revised, 2).GetProperty("quantity").GetDecimal()).ShouldBe((total, 4m));
        platform.Delivery.Reset();
        var again = await SendAsync(world, revised, ProposalForm.Of(revised));
        platform.Delivery.All.ShouldHaveSingleItem().Message.Attachments.Select(file => file.FileName).ShouldBe([$"{number}-R1.pdf", $"{number}-R1.xlsx"]);
        platform.Delivery.All[0].Message.Subject.ShouldEndWith($" [Ref {made.Id()}-1]");
        again.GetProperty("versions").EnumerateArray().Select(version => (version.GetProperty("number").GetInt32(), version.Text("sending"), Number(version, "total"))).ShouldBe([(1, "sent", total), (0, "sent", 2940.30m)]);

        // The first version is what it was, in all three.
        var original = await ProposalAsync(world, made, revision: 0);
        (Sums(original), ProposalKit.ItemOf(original, 2).GetProperty("quantity").GetDecimal(), Shown(original).Flag("isChangeable"), Shown(original).Flag("canBeSent")).ShouldBe(((2940.30m, 147.02m, 3087.32m), 2m, false, false));
        Totals(await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{CostSheetKit.At(sheet)}?revision=0")).ShouldBe((2430m, 243m, 267.30m, 2940.30m));
        Item(await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{ComparisonKit.At(comparison)}?revision=0"), 2).GetProperty("quantity").GetDecimal().ShouldBe(2m);

        // The customer orders. Nothing about the three can be changed from then on, by whichever way.
        var order = await UploadAsync(world, "Order 4500012345.pdf", Order);
        JsonElement final = default;
        entries = await ActivityWatch.DuringAsync(platform, async () => final = await OkAsync(FinalisingAsync(world, again, " 4500012345 ", "2026-12-20", order.Id())));
        (final.Text("status"), final.Text("customerOrderNumber"), final.Text("customerOrderDate"), final.Text("decidedByName"), final.IsNull("decidedAt")).ShouldBe(("finalised", "4500012345", "2026-12-20", $"Test {world.Buyer.Username}", false));
        FilesOf(final, "order").Select(file => (file.Text("fileName"), file.GetProperty("revision").GetInt32(), file.Flag("canRemove"))).ShouldBe([("Order 4500012345.pdf", 1, false)]);
        entries.Single(entry => entry.Entity == "Proposal").Description.ShouldBe($"Finalised proposal '{number}' (Revision 1)");
        (await SheetAsync(world, sheet)).Text("status").ShouldBe("finalised");
        (await ComparisonKit.ReadAsync(world.Quoted, comparison)).Text("status").ShouldBe("finalised");
        await LockedAsync(world, comparison, sheet, final, "finalised");

        // Opening them again is a right of its own, and needs a reason.
        var closer = await QuotationKit.PersonAsync(world.Quoted, [.. Offering().Where(right => right != $"{ProposalKit.Page}.reopen")]);
        await RefusedAsync(closer.PostAsync($"{ProposalKit.At(final)}/reopen", new { version = final.Version(), reason = "They called" }, world.Company, world.Branch), HttpStatusCode.Forbidden, "auth.permission_denied");
        await RefusedAsync(ReopeningAsync(world, final, "  "), HttpStatusCode.BadRequest, "validation_failed", "reason");
        entries = await ActivityWatch.DuringAsync(platform, async () => final = await OkAsync(ReopeningAsync(world, final, "They called: one more change")));
        entries.Select(entry => (entry.Entity, entry.Type)).ShouldBe([("PriceComparison", "Update"), ("CostSheet", "Update"), ("Proposal", "ReopenProposal")], ignoreOrder: true);
        (final.Text("status"), final.Text("reopenReason"), final.IsNull("customerOrderNumber"), final.IsNull("customerOrderDate"), FilesOf(final, "order").Length).ShouldBe(("sent", "They called: one more change", true, true, 0));
        FilesOf(final, "person").Single().Text("fileName").ShouldBe("Order 4500012345.pdf", "the file is kept, as a file like any other");
        ((await SheetAsync(world, sheet)).Text("status"), (await ComparisonKit.ReadAsync(world.Quoted, comparison)).Text("status")).ShouldBe(("approved", "completed"));

        // And the work goes on with the next one.
        var third = await OkAsync(RevisingAsync(world, final, "Half of it by sea"));
        VersionsOf(third).ShouldBe([(2, "not_sent"), (1, "sent"), (0, "sent")]);
        Items(await SheetAsync(world, sheet)).Select(item => Number(item, "previousUnitPrice")).ShouldBe(Items(approved).Select(item => Number(item, "unitPrice")));
    }

    /// <summary>Everything that would change one of the three, asked by somebody who holds every right.</summary>
    private static async Task LockedAsync(CostWorld world, JsonElement comparison, JsonElement sheet, JsonElement proposal, string ending)
    {
        var (compared, costed) = (await ComparisonKit.ReadAsync(world.Quoted, comparison), await SheetAsync(world, sheet));
        var why = $"is locked, because its proposal is {ending}. Reopen the proposal first.";
        (await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(compared)}/change-again", null, world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.closed")).Text("detail").ShouldBe($"Price comparison {compared.Text("number")} {why}");
        await RefusedAsync(world.Buyer.PutAsync(ComparisonKit.At(compared), ComparisonForm.Of(compared).Body(), world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.closed");
        var completing = ComparisonForm.Of(compared);
        completing.Stamp = "one that is kept has none";
        await RefusedAsync(CompletingAsync(world.Quoted, compared, completing), HttpStatusCode.Conflict, "price_comparison.closed");
        (await RefusedAsync(TakingBackAsync(world, costed), HttpStatusCode.Conflict, "cost_sheet.closed")).Text("detail").ShouldBe($"Cost sheet {costed.Text("number")} {why}");
        await RefusedAsync(CostSheetKit.SavingAsync(world, costed, CostSheetForm.Of(costed)), HttpStatusCode.Conflict, "cost_sheet.closed");
        await RefusedAsync(SubmittingAsync(world, costed, CostSheetForm.Of(costed)), HttpStatusCode.Conflict, "cost_sheet.closed");
        await RefusedAsync(ApprovingAsync(world, costed), HttpStatusCode.Conflict, "cost_sheet.not_waiting_for_approval");
        await RefusedAsync(world.Buyer.DeleteAsync(CostSheetKit.At(costed), world.Company, world.Branch), HttpStatusCode.Conflict, "cost_sheet.in_use");
        await RefusedAsync(world.Buyer.DeleteAsync(ComparisonKit.At(compared), world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.in_use");

        var form = ProposalForm.Of(proposal);
        form.Way = "SAP Ariba";
        foreach (var refused in new[]
        {
            ProposalKit.SavingAsync(world, proposal, form), SendingAsync(world, proposal, form), MarkingAsync(world, proposal, form), RevisingAsync(world, proposal), FinalisingAsync(world, proposal),
            NotAcceptingAsync(world, proposal, "Too dear"), ProposalKit.PreviewingAsync(world, proposal, form),
        })
        {
            (await RefusedAsync(refused, HttpStatusCode.Conflict, "proposal.closed")).Text("detail").ShouldNotBeNull().ShouldStartWith($"Proposal {proposal.Text("number")} is {ending}");
        }

        await RefusedAsync(world.Buyer.DeleteAsync(ProposalKit.At(proposal), world.Company, world.Branch), HttpStatusCode.Conflict, "proposal.was_sent");
    }

    [Fact]
    public async Task One_that_the_customer_did_not_accept_says_why_and_locks_all_three()
    {
        var (world, _, comparison, sheet, made) = await OfferedAsync(platform);
        await RefusedAsync(NotAcceptingAsync(world, made, "Too dear"), HttpStatusCode.Conflict, "proposal.not_sent");
        await RefusedAsync(FinalisingAsync(world, made), HttpStatusCode.Conflict, "proposal.not_sent");
        await RefusedAsync(ReopeningAsync(world, made, "They called"), HttpStatusCode.Conflict, "proposal.not_closed");
        await RefusedAsync(RevisingAsync(world, made), HttpStatusCode.Conflict, "proposal.not_sent");

        var sent = await MarkAsync(world, made);
        await RefusedAsync(NotAcceptingAsync(world, sent, " "), HttpStatusCode.BadRequest, "validation_failed", "reason");
        JsonElement ended = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => ended = await OkAsync(NotAcceptingAsync(world, sent, "Another bidder was cheaper by 200.00")));
        (ended.Text("status"), ended.Text("notAcceptedReason")).ShouldBe(("not_accepted", "Another bidder was cheaper by 200.00"));
        entries.Single(entry => entry.Entity == "Proposal").Description.ShouldBe($"Marked proposal '{made.Text("number")}' (Original) as not accepted, with a reason");
        Logged(entries).ShouldNotContain("cheaper");
        await LockedAsync(world, comparison, sheet, ended, "marked as not accepted");

        var reopened = await OkAsync(ReopeningAsync(world, ended, "The other bidder withdrew"));
        (reopened.Text("status"), reopened.IsNull("notAcceptedReason"), reopened.Text("reopenReason")).ShouldBe(("sent", true, "The other bidder withdrew"));
        (await OkAsync(FinalisingAsync(world, reopened))).Text("status").ShouldBe("finalised", "an order has a number or it has none");
    }

    // ---- revisions ----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_revision_that_has_not_been_sent_is_taken_away_from_all_three_and_the_one_before_counts_again()
    {
        var (world, _, comparison, sheet, made) = await OfferedAsync(platform);
        await RefusedAsync(RemovingAsync(world, made, 0), HttpStatusCode.Conflict, "proposal.revision_stays");
        var sent = await MarkAsync(world, made);
        await RefusedAsync(RevisingAsync(world, sent, " "), HttpStatusCode.BadRequest, "validation_failed", "changeNote");
        var revised = await OkAsync(RevisingAsync(world, sent));
        await RefusedAsync(RevisingAsync(world, revised), HttpStatusCode.Conflict, "proposal.not_sent");
        await RefusedAsync(FinalisingAsync(world, revised), HttpStatusCode.Conflict, "proposal.not_sent");

        // Somebody has already put a file in, and handed the new cost sheet in: whoever approves was asked.
        var file = await UploadAsync(world, "Their letter.pdf", Order);
        revised = await OkAsync(AddingFilesAsync(world, revised, file.Id()));
        FilesOf(revised, "person").Single().GetProperty("revision").GetInt32().ShouldBe(1);
        await SubmitAsync(world, await SheetAsync(world, sheet));
        (await BellAsync(world.Manager)).ShouldHaveSingleItem().Text("kind").ShouldBe("cost_sheet.submitted");

        await RefusedAsync(RemovingAsync(world, revised, 0), HttpStatusCode.Conflict, "proposal.revision_stays");
        await RefusedAsync(RemovingAsync(world, revised, 2), HttpStatusCode.NotFound, "proposal.version_not_found");
        await RefusedAsync(RemovingAsync(world, sent, 1), HttpStatusCode.Conflict, "conflict.stale_record");
        JsonElement back = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => back = await OkAsync(RemovingAsync(world, revised, 1)));
        entries.Select(entry => entry.Entity).ShouldBe(["PriceComparison", "CostSheet", "Proposal"], ignoreOrder: true);
        entries.Single(entry => entry.Entity == "Proposal").Description.ShouldBe($"Removed Revision 1 of proposal '{made.Text("number")}', which had not been sent");

        (back.Text("status"), back.GetProperty("latestRevision").GetInt32(), back.Flag("canRemoveRevision"), Sums(back).Total).ShouldBe(("sent", 0, false, 2940.30m));
        VersionsOf(back).ShouldBe([(0, "another_way")]);
        FilesOf(back, "person").Select(kept => (kept.Text("fileName"), kept.GetProperty("revision").GetInt32())).ShouldBe([("Their letter.pdf", 0)], "what somebody put in is not lost with it");
        var costed = await SheetAsync(world, sheet);
        (costed.Text("status"), costed.GetProperty("latestRevision").GetInt32(), Totals(costed).Total).ShouldBe(("approved", 0, 2940.30m));
        var compared = await ComparisonKit.ReadAsync(world.Quoted, comparison);
        (compared.Text("status"), compared.GetProperty("latestRevision").GetInt32()).ShouldBe(("completed", 0));
        (await BellAsync(world.Manager)).ShouldBeEmpty("nobody is asked to approve what is no longer there");
        await RefusedAsync(TakingBackAsync(world, costed), HttpStatusCode.Conflict, "cost_sheet.proposal_sent");

        // The next one has the same number again.
        VersionsOf(await OkAsync(RevisingAsync(world, back, "Delivery in two lots"))).ShouldBe([(1, "not_sent"), (0, "another_way")]);
    }

    [Fact]
    public async Task Prices_nobody_has_looked_at_are_never_sent_and_an_unsent_one_leaves_the_cost_sheet_free()
    {
        var (world, _, comparison, sheet, made) = await OfferedAsync(platform);
        var seen = ProposalForm.Ready(made);
        seen.Way = "SAP Ariba";

        // Nobody has it yet, so the cost sheet can be taken back; the proposal then has no prices, whoever looks.
        var open = await OkAsync(TakingBackAsync(world, await SheetAsync(world, sheet)));
        var now = await ProposalAsync(world, made);
        (now.Version(), CodesOf(now, "problems").Single(), Sums(now), ItemsOf(now).Length).ShouldBe((made.Version(), "cost_sheet_open", (null, null, null), 3), "nothing of the proposal changed");
        await RefusedAsync(MarkingAsync(world, made, seen), HttpStatusCode.UnprocessableEntity, "proposal.not_ready");
        await RefusedAsync(PreviewDocumentAsync(world, made, "pdf"), HttpStatusCode.UnprocessableEntity, "proposal.not_ready");

        // Another profit is approved: whoever still looks at the old prices sends nothing.
        await ApproveAsync(world, open, CostSheetForm.Of(open).At(20));
        await RefusedAsync(MarkingAsync(world, made, seen), HttpStatusCode.Conflict, "proposal.prices_changed");
        now = await ProposalAsync(world, made);
        Sums(now).Total.ShouldBe(3207.60m);
        VersionsOf(now).ShouldBe([(0, "not_sent")]);
        Sums(await MarkAsync(world, now)).Total.ShouldBe(3207.60m);

        // The comparison is held through the cost sheet the whole time.
        await RefusedAsync(world.Buyer.PostAsync($"{ComparisonKit.At(comparison)}/change-again", null, world.Company, world.Branch), HttpStatusCode.Conflict, "price_comparison.cost_sheet_submitted");
    }

    [Fact]
    public async Task What_a_person_typed_for_another_offer_is_not_used_for_the_one_there_is_now()
    {
        var (world, rfq, comparison, sheet, made) = await OfferedAsync(platform);
        var saved = await OkAsync(ProposalKit.SavingAsync(world, made, ProposalForm.Ready(made).Say(1, "delivery_days", "21").Say(1, "description", "Breather, silica gel")));
        Number(ItemOf(saved, 1), "deliveryDays").ShouldBe(21m);

        // The gaskets are bought from the other supplier after all, who says nothing about when.
        var open = await OkAsync(TakingBackAsync(world, await SheetAsync(world, sheet)));
        var opened = await ChangeAgainAsync(world.Quoted, comparison);
        await CompleteAsync(world.Quoted, opened, ComparisonForm.Of(opened).Select(1, world.Two, "One supplier for all of it"));
        await ApproveAsync(world, await SheetAsync(world, open));

        var now = await ProposalAsync(world, made);
        (ItemOf(now, 1).IsNull("deliveryDays"), ItemOf(now, 1).Text("description")).ShouldBe((true, "Breather, silica gel"), "the description is of the item, whoever sells it");
        FiguresOf(now).GetProperty("warnings").EnumerateArray().Single().Text("message").ShouldBe("The delivery time that was typed for item 1 was for another offer, so it is not used any more. Look at what stands there now.");
        now.GetRawText().ShouldNotContain("One supplier for all of it", Case.Insensitive, "why a supplier was chosen is not for this page");
        rfq.Text("status").ShouldBe("approved");
    }

    // ---- sent by mail -------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_is_missing_for_a_mail_is_said_before_it_goes()
    {
        var (world, _, _, _, made) = await ReadyAsync();
        await RefusedAsync(SendingAsync(world, made, ProposalForm.Of(made)), HttpStatusCode.BadRequest, "proposal.no_recipient", "recipient");
        await WrongAsync("proposal.subject_lacks_number", "subject", form => form.Subject = "Our proposal");
        await WrongAsync("proposal.no_message", "body", form => form.Text = "  ");

        // Not valid for any time: that is asked about, and it goes when the person says so.
        var open = ProposalForm.Ready(made);
        open.ValidityDays = null;
        (await RefusedAsync(SendingAsync(world, made, open), HttpStatusCode.Conflict, "proposal.needs_acknowledgement")).Text("detail").ShouldBe("The proposal does not say how long it is valid.");
        platform.Delivery.Begun.ShouldBe(0);
        (await ProposalAsync(world, made)).Version().ShouldBe(made.Version(), "and nothing was saved of it");
        FiguresOf(await SendAsync(world, made, open.Yes())).IsNull("validUntil").ShouldBeTrue();

        async Task WrongAsync(string code, string field, Action<ProposalForm> change)
        {
            var form = ProposalForm.Ready(made);
            change(form);
            await RefusedAsync(SendingAsync(world, made, form), HttpStatusCode.BadRequest, code, field);
        }
    }

    [Fact]
    public async Task A_mail_that_was_refused_leaves_a_draft_that_can_be_put_right_and_sent()
    {
        var (world, _, _, sheet, made) = await ReadyAsync();
        platform.Delivery.Refuse($"550 5.1.1 <{CustomerMail}> user unknown");
        await RefusedAsync(SendingAsync(world, made, ProposalForm.Ready(made)), HttpStatusCode.UnprocessableEntity, "mail.delivery_failed");

        // Nothing went out, so nothing is kept of it: it is a draft like before, and says what went wrong, without the address.
        var failed = await ProposalAsync(world, made);
        (failed.Text("status"), Shown(failed).Text("sending"), Shown(failed).Flag("isChangeable"), Shown(failed).Flag("canBeSent"), FilesOf(failed).Length, MailsOf(failed).Length).ShouldBe(("draft", "failed", true, true, 0, 0));
        Shown(failed).Text("lastError").ShouldNotBeNull().ShouldNotContain(CustomerMail);
        (await AdminDb.RowsAsync("SELECT count(*) FROM administration.proposal_lines l JOIN administration.proposal_revisions r ON r.id = l.revision_id WHERE r.proposal_id = @id AND NOT l.is_deleted", ("id", made.Id())))[0][0].ShouldBe("0");
        await OkAsync(TakingBackAsync(world, await SheetAsync(world, sheet)));
        await ApproveAsync(world, await SheetAsync(world, sheet));

        platform.Delivery.Reset();
        failed = await ProposalAsync(world, made);
        var form = ProposalForm.Of(failed);
        form.Recipient = "buying@gulf-gas.example";
        var sent = await SendAsync(world, failed, form);
        (Shown(sent).Text("sending"), Shown(sent).IsNull("lastError"), Shown(sent).GetProperty("attempts").GetInt32()).ShouldBe(("sent", true, 2));
        platform.Delivery.All.ShouldHaveSingleItem().Message.To.ShouldBe("buying@gulf-gas.example");
        await RefusedAsync(SendingAsync(world, sent, ProposalForm.Of(sent)), HttpStatusCode.Conflict, "proposal.already_sent");
        platform.Delivery.All.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Asked_twice_at_the_same_moment_it_goes_once()
    {
        var (world, _, _, _, made) = await ReadyAsync();
        platform.Delivery.TakeTime(TimeSpan.FromMilliseconds(400));
        var answers = await Task.WhenAll(SendingAsync(world, made, ProposalForm.Ready(made)), SendingAsync(world, made, ProposalForm.Ready(made)));
        answers.Count(answer => answer.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        (await answers.Single(answer => answer.StatusCode != HttpStatusCode.OK).ProblemAsync(HttpStatusCode.Conflict)).StringProperty("code").ShouldBeOneOf("conflict.stale_record", "proposal.being_sent", "proposal.already_sent");
        platform.Delivery.All.Count.ShouldBe(1);
        var sent = await ProposalAsync(world, made);
        (sent.Text("status"), FilesOf(sent, "document").Length, MailsOf(sent).Length).ShouldBe(("sent", 2, 1));
    }

    [Fact]
    public async Task One_that_goes_another_way_is_kept_like_one_that_was_mailed()
    {
        var (world, rfq, _, _, made) = await OfferedAsync(platform);
        var form = ProposalForm.Ready(made);
        await RefusedAsync(MarkingAsync(world, made, form), HttpStatusCode.BadRequest, "validation_failed", "way");
        form.Way = " SAP Ariba ";

        // No mail is written, so none has to be: not even an address.
        (form.Recipient, form.Subject, form.Text) = (null, null, null);
        JsonElement sent = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => sent = await OkAsync(MarkingAsync(world, made, form)));
        (sent.Text("status"), Shown(sent).Text("sending"), Shown(sent).Text("sentWay"), Shown(sent).Text("sentByName"), MailsOf(sent).Length, FilesOf(sent, "document").Length).ShouldBe(("sent", "another_way", "SAP Ariba", $"Test {world.Buyer.Username}", 0, 2));
        entries.Single(entry => entry.Type == "SendProposal").Description.ShouldBe($"Marked proposal '{made.Text("number")}' (Original) of RFQ '{rfq.Text("number")}' as sent to the customer another way");
        platform.Delivery.Begun.ShouldBe(0);
        var again = ProposalForm.Of(sent);
        again.Way = "By hand";
        await RefusedAsync(MarkingAsync(world, sent, again), HttpStatusCode.Conflict, "proposal.already_sent");
        await RefusedAsync(SendingAsync(world, sent, again), HttpStatusCode.Conflict, "proposal.already_sent");
        await RefusedAsync(TakingBackAsync(world, await SheetAsync(world, (await QuotationKit.ReadAsync(world.Buyer, world.Quoted, $"{Sheets}?rfqId={rfq.Id()}")).GetProperty("items")[0])), HttpStatusCode.Conflict, "cost_sheet.proposal_sent");
    }

    [Fact]
    public async Task Of_two_people_at_the_same_moment_one_is_told()
    {
        var (world, _, _, sheet, made) = await OfferedAsync(platform);
        var colleague = await QuotationKit.PersonAsync(world.Quoted, Offering());

        // One sends the prices while the other takes the cost sheet back: never both.
        var costed = await SheetAsync(world, sheet);
        var form = ProposalForm.Ready(made);
        form.Way = "By hand";
        var race = await Task.WhenAll(
            colleague.PostAsync($"{ProposalKit.At(made)}/mark-sent", form.Body(), world.Company, world.Branch),
            TakingBackAsync(world, costed));
        race.Count(answer => answer.StatusCode == HttpStatusCode.OK).ShouldBe(1, string.Join('\n', await Task.WhenAll(race.Select(answer => answer.Content.ReadAsStringAsync(Ct)))));
        var (now, holds) = (await ProposalAsync(world, made), await SheetAsync(world, sheet));
        (now.Text("status"), holds.Text("status")).ShouldBeOneOf(("sent", "approved"), ("draft", "draft"));

        if (now.Text("status") == "draft")
        {
            await ApproveAsync(world, holds, CostSheetForm.Of(holds));
            now = await MarkAsync(world, await ProposalAsync(world, made));
        }

        // One finalises it while the other starts a revision.
        race = await Task.WhenAll(
            colleague.PostAsync($"{ProposalKit.At(now)}/finalise", new { version = now.Version() }, world.Company, world.Branch),
            RevisingAsync(world, now));
        race.Count(answer => answer.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        var ended = await ProposalAsync(world, made);
        (ended.Text("status"), ended.GetProperty("latestRevision").GetInt32()).ShouldBeOneOf(("finalised", 0), ("draft", 1));
    }

    // ---- the log and the bell -----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_log_says_what_was_done_and_nothing_of_the_money_the_words_or_the_people()
    {
        var (world, rfq, comparison, sheet, made) = await ReadyAsync();
        var typed = ProposalForm.Ready(made).Say(1, "description", "Breather of a special kind");
        typed.PaymentTerms = "2,940.30 in advance";
        typed.Terms = [("Penalty", "None at all.")];
        typed.Text = $"Dear all, this is {made.Text("number")}.";
        var entries = await ActivityWatch.DuringAsync(platform, async () =>
        {
            var saved = await OkAsync(ProposalKit.SavingAsync(world, made, typed));
            var sent = await SendAsync(world, saved, ProposalForm.Of(saved));
            var revised = await OkAsync(RevisingAsync(world, sent, "They want 5% off 2,940.30"));
            var costed = await SheetAsync(world, sheet);
            await ApproveAsync(world, costed, CostSheetForm.Of(costed).At(5));
            revised = await ProposalAsync(world, revised);
            var again = await SendAsync(world, revised, ProposalForm.Of(revised));
            var ended = await OkAsync(NotAcceptingAsync(world, again, "A rival asked 2,000.00"));
            await OkAsync(ReopeningAsync(world, ended, "The rival withdrew"));
        });

        entries.Where(entry => entry.Entity == "Proposal").Select(entry => entry.Type).ShouldBe(["Update", "SendProposal", "ReviseProposal", "SendProposal", "NotAcceptProposal", "ReopenProposal"]);
        entries.Where(entry => entry.Entity == "Proposal").ShouldAllBe(entry => entry.RecordId == ActivityWatch.Id(made.Id()) && entry.CompanyId == world.Company && entry.BranchId == world.Branch);
        entries.First(entry => entry.Entity == "Proposal").Description.ShouldBe(
            $"Changed the validity, the payment terms, the recipients, the message, the wording of item 1 and the terms and conditions in proposal '{made.Text("number")}'");

        // What identifies a record is a number too, so those are taken out before the search.
        var logged = Logged(entries);
        foreach (var known in new[]
        {
            made.Text("number")!, rfq.Text("number")!, comparison.Text("number")!, sheet.Text("number")!, ActivityWatch.Id(made.Id()), ActivityWatch.Id(rfq.Id()), ActivityWatch.Id(comparison.Id()), ActivityWatch.Id(sheet.Id()),
            ActivityWatch.Id(world.Company), ActivityWatch.Id(world.Branch), world.RoleName,
        })
        {
            logged = logged.Replace(known, "known", StringComparison.Ordinal);
        }

        foreach (var secret in new[]
        {
            "2940", "2,940", "3087", "3,087", "147.02", "15.73", "1331", "2.42", "2430", "2,000", "gulf-gas", "purchasing", "Dear all", "special kind", "Penalty", "None at all", "in advance", "They want", "rival", ".pdf", ".xlsx",
            world.One.Code, world.One.Name, world.Two.Name,
        })
        {
            logged.ShouldNotContain(secret, Case.Insensitive);
        }

        platform.Delivery.All.Count.ShouldBe(2);
        (await BellAsync(world.Buyer)).ShouldAllBe(note => !note.Text("kind")!.StartsWith("proposal", StringComparison.Ordinal), "nobody is told of what they do themselves");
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
}
