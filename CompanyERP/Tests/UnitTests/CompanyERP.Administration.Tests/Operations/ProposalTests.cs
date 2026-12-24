using System.Text.Json;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>A proposal and what belongs to it (docs/adr/0071): what the entities themselves decide, before any request is made, and what of it reaches the log.</summary>
public sealed class ProposalTests
{
    private const string RfqNumber = "RFQ-26-00012";

    private static readonly DateTimeOffset Morning = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);
    private static readonly StatusChange Ada = new(Morning, 42, "Ada Lovelace");
    private static readonly StatusChange Grace = new(Morning.AddHours(1), 43, "Grace Hopper");

    private static readonly ProposalContent Usual = new(30, 5, "30 days net", "DDU", "Karim Saeed", "buyer@gulf.test", ["office@gulf.test"], "Proposal PRP-26-00001 for your RFQ 6000158172", "Dear Karim Saeed,");

    private static CostSheet Sheet() => CostSheet.Create("CS-26-00001", PriceComparison.Create("PC-26-00001", Rfq.Create(RfqNumber, new RfqProfile(7), "Ada Lovelace"), Ada), Ada);

    private static CostSheet Approved()
    {
        var sheet = Sheet();
        sheet.Submit(9, "Managers", RfqNumber, Ada).IsSuccess.ShouldBeTrue();
        sheet.Approve(Grace).IsSuccess.ShouldBeTrue();
        sheet.TakeRaisedActivities();
        return sheet;
    }

    private static Proposal NewOne() => Proposal.Create("PRP-26-00001", Sheet(), Ada);

    private static Proposal Sent()
    {
        var proposal = NewOne();
        proposal.RecordSent(RfqNumber, Ada, byMail: true);
        proposal.TakeRaisedActivities();
        return proposal;
    }

    private static ProposalRevision Revision(ProposalContent? content = null) => ProposalRevision.FirstOf(NewOne(), content ?? Usual, "Ada Lovelace");

    private static ProposalResult Worked(bool approved = true) => Proposing.Work(
        new ProposalBasis(approved, "USD", [new ProposalBasisItem("rfq-101", 1, "00010", null, "Spiral gasket", null, "Flexitallic", null, 10, "EA", 14, true, approved ? 15.73m : null, approved ? 157.30m : null, null)]),
        new ProposalOffering(30, 5, []),
        new DateOnly(2026, 12, 23));

    private static RaisedActivity Only(Proposal proposal) => proposal.TakeRaisedActivities().ShouldHaveSingleItem();

    // ---- where it stands -------------------------------------------------------------------------------------------------------

    [Fact]
    public void It_is_a_draft_with_the_companys_own_number()
    {
        DocumentNumbers.Proposal(2026, 1).ShouldBe("PRP-26-00001");

        var proposal = NewOne();

        (proposal.Status, proposal.LatestRevision, proposal.IsClosed, proposal.CreatedByName, proposal.AuditLabel).ShouldBe((ProposalStatus.Draft, 0, false, "Ada Lovelace", "PRP-26-00001"));
        proposal.CanBeDeleted().IsSuccess.ShouldBeTrue();
        Should.Throw<DomainException>(() => Proposal.Create(" ", Sheet(), Ada));
    }

    [Theory]
    [InlineData(true, "Sent proposal 'PRP-26-00001' (Original) of RFQ 'RFQ-26-00012' to the customer")]
    [InlineData(false, "Marked proposal 'PRP-26-00001' (Original) of RFQ 'RFQ-26-00012' as sent to the customer another way")]
    public void Once_it_has_gone_to_the_customer_it_is_never_deleted(bool byMail, string logged)
    {
        var proposal = NewOne();

        proposal.RecordSent(RfqNumber, Grace, byMail);

        (proposal.Status, proposal.SentAt, proposal.Changes).ShouldBe((ProposalStatus.Sent, Grace.At, 1));
        var raised = Only(proposal);
        (raised.ActivityType, raised.Description).ShouldBe((ActivityNames.SendProposal, logged));
        proposal.CanBeDeleted().Error!.Code.ShouldBe("proposal.was_sent");

        // Not even while its next version is a draft.
        proposal.AddRevision().IsSuccess.ShouldBeTrue();
        proposal.Status.ShouldBe(ProposalStatus.Draft);
        proposal.CanBeDeleted().Error!.Message.ShouldBe("Proposal PRP-26-00001 has been sent to the customer, so it cannot be deleted. It can be marked as not accepted.");
    }

    [Fact]
    public void What_the_customer_writes_changes_no_status_and_the_latest_counts()
    {
        var proposal = Sent();

        proposal.RecordReply(Morning.AddDays(2), RfqNumber, 0);
        proposal.RecordReply(Morning.AddDays(1), RfqNumber, 0);

        (proposal.Status, proposal.RepliedAt, proposal.Changes).ShouldBe((ProposalStatus.Sent, Morning.AddDays(2), 3));
        var raised = proposal.TakeRaisedActivities();
        raised.Count.ShouldBe(2);
        (raised[0].ActivityType, raised[0].Description).ShouldBe((ActivityNames.ReceiveProposalReply, "Received a reply of the customer to proposal 'PRP-26-00001' (Original)"));
    }

    [Fact]
    public void A_revision_is_started_once_it_was_sent_and_can_be_taken_away_until_it_is_sent_itself()
    {
        var proposal = NewOne();
        proposal.AddRevision().Error!.Message.ShouldBe("Proposal PRP-26-00001 has not been sent to the customer yet.");
        proposal.RemoveLatestRevision().Error!.Code.ShouldBe("proposal.revision_stays");
        proposal.RecordSent(RfqNumber, Ada, byMail: true);
        proposal.RemoveLatestRevision().Error!.Code.ShouldBe("proposal.revision_stays");
        proposal.TakeRaisedActivities();

        proposal.AddRevision().IsSuccess.ShouldBeTrue();
        (proposal.Status, proposal.LatestRevision).ShouldBe((ProposalStatus.Draft, 1));
        var raised = Only(proposal);
        (raised.ActivityType, raised.Description).ShouldBe((ActivityNames.ReviseProposal, "Started Revision 1 of proposal 'PRP-26-00001'"));
        proposal.AddRevision().Error!.Message.ShouldBe("Revision 1 of proposal PRP-26-00001 has not been sent yet. Send it first, or remove it.");

        proposal.RemoveLatestRevision().IsSuccess.ShouldBeTrue();
        (proposal.Status, proposal.LatestRevision).ShouldBe((ProposalStatus.Sent, 0));
        Only(proposal).Description.ShouldBe("Removed Revision 1 of proposal 'PRP-26-00001', which had not been sent");

        for (var number = 1; number <= SupplierQuotationRevision.MaxRevisions; number++)
        {
            proposal.AddRevision().IsSuccess.ShouldBeTrue();
            proposal.RecordSent(RfqNumber, Ada, byMail: true);
        }

        proposal.AddRevision().Error!.Code.ShouldBe("proposal.too_many_revisions");
    }

    [Fact]
    public void It_is_finalised_with_the_customer_s_order_and_the_log_does_not_say_which()
    {
        var draft = NewOne();
        draft.Finalise(null, null, Ada).Error!.Code.ShouldBe("proposal.not_sent");
        var proposal = Sent();

        proposal.Finalise(" 4500012345 ", new DateOnly(2026, 12, 20), Grace).IsSuccess.ShouldBeTrue();

        (proposal.Status, proposal.IsClosed, proposal.CustomerOrderNumber, proposal.CustomerOrderDate).ShouldBe((ProposalStatus.Finalised, true, "4500012345", new DateOnly(2026, 12, 20)));
        (proposal.DecidedAt, proposal.DecidedBy, proposal.DecidedByName).ShouldBe((Grace.At, 43L, "Grace Hopper"));
        var raised = Only(proposal);
        (raised.ActivityType, raised.Description).ShouldBe((ActivityNames.FinaliseProposal, "Finalised proposal 'PRP-26-00001' (Original)"));
        raised.NewValues!.Value.GetProperty("withOrder").GetBoolean().ShouldBeTrue();
        Said(raised).ShouldNotContain("4500012345");

        // It has ended, and nothing goes on until it is reopened.
        foreach (var refused in new[] { proposal.Finalise(null, null, Ada), proposal.NotAccept("Too late", Ada), proposal.AddRevision() })
        {
            refused.Error!.Message.ShouldBe("Proposal PRP-26-00001 is finalised, so nothing about it can be changed. Somebody with the right to reopen proposals can open it again.");
        }
    }

    [Fact]
    public void Why_it_was_not_accepted_is_kept_and_not_logged()
    {
        var proposal = Sent();
        proposal.NotAccept(" ", Ada).Error!.Code.ShouldBe("proposal.reason_required");
        proposal.NotAccept(new string('x', Proposal.MaxReason + 1), Ada).Error!.Code.ShouldBe("proposal.reason_required");

        proposal.NotAccept(" They bought elsewhere,\r\n8% cheaper ", Grace).IsSuccess.ShouldBeTrue();

        (proposal.Status, proposal.IsClosed, proposal.NotAcceptedReason).ShouldBe((ProposalStatus.NotAccepted, true, "They bought elsewhere,\n8% cheaper"));
        var raised = Only(proposal);
        (raised.ActivityType, raised.Description).ShouldBe((ActivityNames.NotAcceptProposal, "Marked proposal 'PRP-26-00001' (Original) as not accepted, with a reason"));
        Said(raised).ShouldNotContain("cheaper");
        proposal.AddRevision().Error!.Message.ShouldStartWith("Proposal PRP-26-00001 is marked as not accepted");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reopened_it_is_with_the_customer_again_and_forgets_how_it_had_ended(bool finalised)
    {
        var proposal = Sent();
        proposal.Reopen("Why not", Ada).Error!.Code.ShouldBe("proposal.not_closed");
        (finalised ? proposal.Finalise("4500012345", new DateOnly(2026, 12, 20), Ada) : proposal.NotAccept("Too dear", Ada)).IsSuccess.ShouldBeTrue();
        proposal.TakeRaisedActivities();

        proposal.Reopen("", Grace).Error!.Code.ShouldBe("proposal.reason_required");
        proposal.Reopen("They asked for ten more", Grace).IsSuccess.ShouldBeTrue();

        (proposal.Status, proposal.IsClosed, proposal.ReopenReason, proposal.DecidedByName).ShouldBe((ProposalStatus.Sent, false, "They asked for ten more", "Grace Hopper"));
        (proposal.CustomerOrderNumber, proposal.CustomerOrderDate, proposal.NotAcceptedReason).ShouldBe((null, null, null));
        var raised = Only(proposal);
        (raised.ActivityType, raised.Description).ShouldBe((ActivityNames.ReopenProposal, "Reopened proposal 'PRP-26-00001', with a reason"));
        Said(raised).ShouldNotContain("ten more");
        proposal.AddRevision().IsSuccess.ShouldBeTrue("the work goes on with the next revision");
    }

    [Fact]
    public void A_mail_that_arrives_after_all_does_not_open_what_has_ended()
    {
        var proposal = Sent();
        proposal.Finalise(null, null, Ada);

        proposal.RecordSent(RfqNumber, Grace, byMail: true);

        proposal.Status.ShouldBe(ProposalStatus.Finalised);
    }

    // ---- the two records before it ---------------------------------------------------------------------------------------------

    [Fact]
    public void The_cost_sheet_gets_a_version_of_the_same_number_which_has_to_be_approved_again()
    {
        var sheet = Approved();
        var first = CostSheetRevision.FirstOf(sheet, "USD");
        first.Change("USD", 10, [], "For the shutdown");
        first.ChangeItemProfits([new CostItemProfit("rfq-101", 5)]);
        first.Submit(Work(), Ada);
        first.Approve(Grace);

        sheet.AddRevision("PRP-26-00001", Ada);

        (sheet.Status, sheet.LatestRevision, sheet.IsChangeable).ShouldBe((CostSheetStatus.Draft, 1, true));
        sheet.TakeRaisedActivities().Single().Description.ShouldBe("Started Revision 1 of cost sheet 'CS-26-00001' for proposal 'PRP-26-00001'");
        var next = CostSheetRevision.NextOf(sheet, first);
        (next.Number, next.Currency, next.ProfitPercent, next.Remarks, next.ItemProfits().Single()).ShouldBe((1, "USD", 10m, "For the shutdown", new CostItemProfit("rfq-101", 5)));
        (next.Total, next.SubmittedAt, next.ApprovedAt).ShouldBe((null, null, null));
        Should.Throw<DomainException>(() => sheet.AddRevision("PRP-26-00001", Ada), "it is not approved yet");

        // Taken away again, what was approved before counts, by whom it was approved then.
        sheet.RemoveLatestRevision("PRP-26-00001", first);
        (sheet.Status, sheet.LatestRevision, sheet.StatusChangedByName).ShouldBe((CostSheetStatus.Approved, 0, "Grace Hopper"));
        Should.Throw<DomainException>(() => sheet.RemoveLatestRevision("PRP-26-00001", first));
    }

    [Theory]
    [InlineData(ProposalOutcome.Finalised, "finalised")]
    [InlineData(ProposalOutcome.NotAccepted, "marked as not accepted")]
    public void What_has_ended_locks_both_until_it_is_reopened(ProposalOutcome outcome, string words)
    {
        var sheet = Approved();
        sheet.Close(outcome, "PRP-26-00001");
        sheet.Reopen(Ada).Error!.Message.ShouldBe($"Cost sheet CS-26-00001 is locked, because its proposal is {words}. Reopen the proposal first.");
        sheet.Unlock("PRP-26-00001");
        sheet.Reopen(Ada).IsSuccess.ShouldBeTrue();

        var comparison = PriceComparison.Create("PC-26-00001", Rfq.Create(RfqNumber, new RfqProfile(7), "Ada Lovelace"), Ada);
        comparison.Complete(RfqNumber, new Dictionary<string, string>(), null, null);
        comparison.Close(outcome, "PRP-26-00001");
        comparison.Reopen().Error!.Message.ShouldBe($"Price comparison PC-26-00001 is locked, because its proposal is {words}. Reopen the proposal first.");
        comparison.Unlock("PRP-26-00001");
        comparison.Reopen().IsSuccess.ShouldBeTrue();
    }

    // ---- a version -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_version_says_which_of_its_parts_changed()
    {
        var revision = Revision();
        revision.Content().Cc.ShouldBe(["office@gulf.test"]);
        revision.Change(Usual with { PaymentTerms = " 30 days net ", Cc = ["OFFICE@gulf.test", " "] }).ShouldBeEmpty("it says what is there");

        revision.Change(new ProposalContent(60, null, "50% in advance\r\n50% on delivery", null, "Ann", "ann@gulf.test", [], "Another subject", "Another message"))
            .ShouldBe(["the validity", "the VAT", "the payment terms", "the delivery terms", "the contact", "the recipients", "the message"]);
        (revision.VatPercent, revision.PaymentTerms, revision.DeliveryTerms).ShouldBe((null, "50% in advance\n50% on delivery", null));

        Should.Throw<DomainException>(() => revision.Change(Usual with { ValidityDays = 0 }));
        Should.Throw<DomainException>(() => revision.Change(Usual with { ValidityDays = ProposalRevision.MaxValidityDays + 1 }));
        Should.Throw<DomainException>(() => revision.Change(Usual with { VatPercent = -1 }));
        Should.Throw<DomainException>(() => revision.Change(Usual with { VatPercent = 100.5m }));
    }

    [Fact]
    public void The_wording_of_single_items_is_a_whole_list_and_what_changed_is_told_by_the_item()
    {
        var revision = Revision();
        ProposalItemWords make = new("rfq-101", ProposalItemField.Manufacturer, null, "Flexitallic"), days = new("rfq-102", ProposalItemField.DeliveryDays, "21", "14");

        revision.ChangeWords([days, make]).ShouldBe(["rfq-101", "rfq-102"], ignoreOrder: true);
        revision.Words().ShouldBe([make, days]);
        revision.ChangeWords([make, days]).ShouldBeEmpty();
        revision.ChangeWords([make, days with { Value = "28" }]).ShouldBe(["rfq-102"]);
        revision.ChangeWords([]).ShouldBe(["rfq-101", "rfq-102"], ignoreOrder: true);
    }

    [Fact]
    public void The_next_version_starts_as_a_copy_with_a_mail_of_its_own()
    {
        var proposal = Sent();
        var first = ProposalRevision.FirstOf(proposal, Usual, "Ada Lovelace");
        first.ChangeWords([new ProposalItemWords("rfq-101", ProposalItemField.PartNumber, null, "CGI")]);
        first.Keep(Worked());
        first.BeginSend();
        first.MarkSent(Ada);
        proposal.AddRevision();

        var next = ProposalRevision.NextOf(proposal, first, " Ten more of item 1,\r\nand 3% less ", "Revision 1 of proposal PRP-26-00001", "Dear Karim Saeed, once more", "Grace Hopper");

        (next.Number, next.ChangeNote, next.MadeByName, next.Sending, next.Attempts).ShouldBe((1, "Ten more of item 1,\nand 3% less", "Grace Hopper", ProposalSending.NotSent, 0));
        next.Content().HasSameDocument(first.Content()).ShouldBeTrue();
        (next.Subject, next.Body, next.Recipient).ShouldBe(("Revision 1 of proposal PRP-26-00001", "Dear Karim Saeed, once more", "buyer@gulf.test"));
        next.Words().ShouldBe(first.Words());
        (next.Total, next.DocumentDate, next.WasSent).ShouldBe((null, null, false), "it follows the cost sheet until it is sent");
    }

    // ---- sending ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void What_the_customer_was_sent_stays_and_the_mail_can_be_put_right_only_when_it_came_back()
    {
        var revision = Revision();
        Should.Throw<DomainException>(() => revision.Keep(Worked(approved: false)));
        revision.Keep(Worked());
        (revision.Total, revision.VatAmount, revision.TotalWithVat, revision.ItemCount, revision.OfferedCount, revision.Currency).ShouldBe((157.30m, 7.87m, 165.17m, 1, 1, "USD"));
        (revision.DocumentDate, revision.ValidUntil).ShouldBe((new DateOnly(2026, 12, 23), new DateOnly(2027, 1, 22)));

        revision.BeginSend().IsSuccess.ShouldBeTrue();
        (revision.Sending, revision.WasSent, revision.CanBeSent, revision.MailCanChange, revision.Attempts).ShouldBe((ProposalSending.Sending, true, true, false, 1), "nobody knows whether it left");
        var first = revision.RequestId;
        revision.BeginSend().IsSuccess.ShouldBeTrue();
        (revision.RequestId, revision.Attempts, revision.Resends).ShouldBe((first, 2, 0), "asked once more, it is the same mail");

        revision.MarkSent(Ada);
        (revision.Sending, revision.SentAt, revision.SentBy, revision.SentByName, revision.CanBeSent).ShouldBe((ProposalSending.Sent, Morning, 42L, "Ada Lovelace", false));
        revision.BeginSend().Error!.Code.ShouldBe("proposal.already_sent");
        Should.Throw<DomainException>(() => revision.Change(Usual with { ValidityDays = 60 }));
        Should.Throw<DomainException>(() => revision.Change(Usual with { Recipient = "ann@gulf.test" }));
        Should.Throw<DomainException>(() => revision.ChangeWords([new ProposalItemWords("rfq-101", ProposalItemField.Description, "x", "y")]));
        Should.Throw<DomainException>(revision.Drop);
        revision.Change(Usual).ShouldBeEmpty();

        // It came back: the address and the words can be put right, what it says cannot, and it goes out as another mail.
        revision.MarkUndelivered(Morning.AddMinutes(5)).ShouldBeTrue();
        revision.MarkUndelivered(Morning.AddMinutes(5)).ShouldBeFalse("the same notice says nothing new");
        (revision.Sending, revision.WasSent, revision.MailCanChange, revision.LastError).ShouldBe((ProposalSending.Undelivered, true, true, ProposalTexts.CameBack));
        revision.Change(Usual with { Recipient = "ann@gulf.test" }).ShouldBe(["the recipients"]);
        Should.Throw<DomainException>(() => revision.Change(Usual with { ValidityDays = 60, Recipient = "ann@gulf.test" }));
        revision.BeginSend().IsSuccess.ShouldBeTrue();
        (revision.Resends, revision.RequestId == first, revision.SentAt).ShouldBe((1, false, null));

        // Refused this time, it still counts as one that went to the customer before.
        revision.MarkFailed("The mail service said no.");
        (revision.Sending, revision.WasSent, revision.CanBeSent, revision.LastError).ShouldBe((ProposalSending.Failed, true, true, "The mail service said no."));
        Should.Throw<DomainException>(revision.Drop);
    }

    [Fact]
    public void An_attempt_that_failed_for_certain_leaves_a_draft()
    {
        var revision = Revision();
        revision.Keep(Worked());
        revision.BeginSend();

        revision.MarkFailed("The mail service said no.");
        revision.Drop();

        (revision.WasSent, revision.CanBeSent, revision.MailCanChange, revision.Total, revision.DocumentDate, revision.Currency).ShouldBe((false, true, true, null, null, null));
        revision.Change(Usual with { ValidityDays = 60 }).ShouldBe(["the validity"]);
    }

    [Fact]
    public void It_can_be_marked_as_sent_another_way_unless_it_is_on_its_way_or_has_gone()
    {
        var revision = Revision();
        revision.MarkSentAnotherWay("  ", Ada).Error!.Code.ShouldBe("proposal.way_required");
        revision.MarkSentAnotherWay(new string('x', ProposalRevision.MaxSentWay + 1), Ada).Error!.Code.ShouldBe("proposal.way_required");

        revision.MarkSentAnotherWay(" SAP Ariba ", Grace).IsSuccess.ShouldBeTrue();
        (revision.Sending, revision.SentWay, revision.SentAt, revision.SentByName, revision.WasSent, revision.CanBeSent).ShouldBe((ProposalSending.AnotherWay, "SAP Ariba", Grace.At, "Grace Hopper", true, false));
        revision.MarkSentAnotherWay("By hand", Ada).Error!.Code.ShouldBe("proposal.already_sent");

        var mailed = Revision();
        mailed.BeginSend();
        mailed.MarkSentAnotherWay("By hand", Ada).Error!.Code.ShouldBe("proposal.being_sent");
        mailed.MarkSent(Ada);
        mailed.MarkUndelivered(Morning.AddMinutes(1));
        mailed.MarkSentAnotherWay("By hand", Ada).IsSuccess.ShouldBeTrue("the mail came back, so somebody took it there");
    }

    [Fact]
    public void The_question_to_the_database_and_the_record_agree_on_what_has_left()
    {
        var asked = ProposalRevision.HasLeft.Compile();
        var revision = Revision();
        void Agree(bool left) => (asked(revision), revision.WasSent).ShouldBe((left, left), revision.Sending.ToString());

        Agree(false);
        revision.BeginSend();
        Agree(true);
        revision.MarkFailed("No.");
        Agree(false);
        revision.BeginSend();
        revision.MarkSent(Ada);
        Agree(true);
        revision.MarkUndelivered(Morning.AddMinutes(1));
        Agree(true);
        revision.BeginSend();
        revision.MarkFailed("No.");
        Agree(true);
        revision.MarkSentAnotherWay("By hand", Ada);
        Agree(true);
    }

    // ---- the mail's words ------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_words_of_the_mail_are_filled_in_and_never_name_the_companys_own_RFQ()
    {
        var names = new ProposalMailNames("PRP-26-00001", "6000158172", "Karim Saeed", "Stream Energy FZE");
        var nothing = new ProposalMailNames("PRP-26-00001", null, null, "Stream Energy FZE");

        ProposalTexts.Fill(ProposalTexts.DefaultSubject, names).ShouldBe("Proposal PRP-26-00001 for your RFQ 6000158172");
        ProposalTexts.Fill(ProposalTexts.DefaultSubject, nothing).ShouldBe("Proposal PRP-26-00001 for your request for quotation");
        ProposalTexts.Fill(ProposalTexts.DefaultBody, names).ShouldStartWith("Dear Karim Saeed,\n\nThank you for your RFQ 6000158172. Please find our proposal PRP-26-00001 attached");
        ProposalTexts.Fill(ProposalTexts.DefaultBody, nothing).ShouldStartWith("Dear Sir or Madam,\n\nThank you for your request for quotation.");
        ProposalTexts.RevisionSubject(2, names).ShouldBe("Revision 2 of proposal PRP-26-00001 for your RFQ 6000158172");
        ProposalTexts.RevisionBody(2, names).ShouldContain("Please find Revision 2 attached");
        foreach (var text in new[] { ProposalTexts.DefaultSubject, ProposalTexts.DefaultBody, ProposalTexts.RevisionSubject(1, names), ProposalTexts.RevisionBody(1, names) }.Select(text => ProposalTexts.Fill(text, names)))
        {
            text.ShouldNotContain("{");
            text.ShouldContain("PRP-26-00001");
        }

        ProposalTexts.SubjectHoldsTheNumber("Offer {NUMBER}").ShouldBeTrue();
        ProposalTexts.SubjectHoldsTheNumber("Our offer").ShouldBeFalse();
        ProposalTexts.SubjectHoldsTheNumber(null).ShouldBeFalse();
    }

    // ---- items, terms, mails and files -----------------------------------------------------------------------------------------

    [Fact]
    public void An_item_is_kept_as_the_customer_read_it()
    {
        var item = Worked().Items[0];
        ProposalLine.Create(Revision(), item).Proposed().ShouldBe(item);

        var quiet = item with { IsOffered = false, UnitPrice = null, Amount = null };
        ProposalLine.Create(Revision(), quiet).Proposed().ShouldBe(quiet);
        Should.Throw<DomainException>(() => ProposalLine.Create(Revision(), item with { Amount = null }));
        Should.Throw<DomainException>(() => ProposalLine.Create(Revision(), item with { IsOffered = false }));
    }

    [Fact]
    public void Terms_need_a_title_and_a_wording_and_keep_their_lines()
    {
        var term = ProposalTerm.Create(Revision(), 1, new ProposalTermText(" Warranty ", "12 months\r\nfrom delivery "));

        term.Text().ShouldBe(new ProposalTermText("Warranty", "12 months\nfrom delivery"));
        term.Change(new ProposalTermText("Warranty", "12 months\nfrom delivery")).ShouldBeFalse();
        term.Change(new ProposalTermText("Warranty", "24 months")).ShouldBeTrue();
        Should.Throw<DomainException>(() => term.Change(new ProposalTermText(" ", "24 months")));
        Should.Throw<DomainException>(() => term.Change(new ProposalTermText("Warranty", string.Empty)));
        Should.Throw<ArgumentOutOfRangeException>(() => ProposalTerm.Create(Revision(), 0, new ProposalTermText("Warranty", "24 months")));
    }

    [Fact]
    public void A_mail_is_kept_as_plain_text_and_says_when_it_was_cut()
    {
        var mail = ProposalMail.Create(
            Revision(),
            new ProposalMailContent(ProposalMailDirection.Received, "<a@b>", Morning, " Karim ", "buyer@gulf.test", null, $"Dear\r\nall\0{new string('x', ProposalMail.MaxText)}", SenderIsUnknown: true, Notes: [new ProposalNote("from_junk", "It was in the junk folder.")]));

        (mail.Direction, mail.SenderName, mail.Subject, mail.TextIsCut, mail.Text.Length, mail.SenderIsUnknown).ShouldBe((ProposalMailDirection.Received, "Karim", string.Empty, true, ProposalMail.MaxText, true));
        mail.Text.ShouldStartWith("Dear\nallx");
        mail.Notes().ShouldBe([new ProposalNote("from_junk", "It was in the junk folder.")]);

        // Cut never in the middle of a sign that takes two.
        ProposalMail.Create(Revision(), new ProposalMailContent(ProposalMailDirection.Sent, null, Morning, null, null, "x", new string('x', ProposalMail.MaxText - 1) + "😀")).Text.Length.ShouldBe(ProposalMail.MaxText - 1);
    }

    [Fact]
    public void The_customer_s_order_is_a_file_like_any_other_once_the_proposal_is_reopened()
    {
        var file = ProposalFile.Upload("order.pdf", "application/pdf", 100, new string('a', 64), new string('b', 32));
        (file.Kind, file.ProposalId, file.RevisionId).ShouldBe((ProposalFileKind.Person, null, null));

        var revision = Revision();
        file.BecomeOrderOf(revision);
        (file.Kind, file.ProposalId, file.RevisionId).ShouldBe((ProposalFileKind.Order, revision.ProposalId, revision.Id));

        file.BecomeOrdinary();
        file.Kind.ShouldBe(ProposalFileKind.Person);
    }

    // ---- the settings ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_company_starts_with_five_per_cent_and_the_words_of_the_system_and_can_choose_its_own()
    {
        var settings = RfqSettings.Create();
        (settings.ProposalVatPercent, settings.ProposalSubject, settings.ProposalBody).ShouldBe((5m, null, null));

        settings.ChooseProposalVat(null);
        settings.ChooseProposalText(" Offer {number} ", "Dear {contact},\r\nplease see attached. ");
        (settings.ProposalVatPercent, settings.ProposalSubject, settings.ProposalBody).ShouldBe((null, "Offer {number}", "Dear {contact},\nplease see attached."));

        settings.ChooseProposalText(" ", null);
        (settings.ProposalSubject, settings.ProposalBody).ShouldBe((null, null));
        Should.Throw<DomainException>(() => settings.ChooseProposalVat(-1));
        Should.Throw<DomainException>(() => settings.ChooseProposalVat(101));
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------

    private static string Said(RaisedActivity raised) => JsonSerializer.Serialize(new { raised.Description, raised.OldValues, raised.NewValues, raised.Details });

    private static CostingResult Work() => Costing.Work(
        new CostBasis(
            "PC-26-00001",
            IsCompleted: true,
            "USD",
            [new CostBasisItem("rfq-101", new QuotationLineAsked(1, 101, 201, "ITM-201", "Spiral gasket", null, null, null, 10, 7, "EA", null), ComparisonOutcome.Offered, 11, 13m, 130m)]),
        new CostTerms(10, [], new Dictionary<string, CostItemTerms>(), new Dictionary<string, decimal>()));
}
