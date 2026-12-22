using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>What one supplier quotes for one RFQ, version by version (docs/adr/0067): what the entities themselves decide, before any request is made.</summary>
public sealed class SupplierQuotationTests
{
    private const long Supplier = 3;
    private const string Code = "SED-S003";
    private const string RfqNumber = "RFQ-26-00012";

    private static readonly DateTimeOffset Morning = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);
    private static readonly StatusChange Ada = new(Morning, 42, "Ada Lovelace");

    private static readonly QuotationAsked Asked = new(" Request for quotation RFQ-26-00012 ", "Please quote.\r\nThank you. ", new DateOnly(2027, 1, 12), "usd", " FCA ");

    private static Rfq NewRfq() =>
        Rfq.Create(RfqNumber, new RfqProfile(7, null, new DateOnly(2026, 11, 27), "Pumps", null, null, "USD", null, null, null, null), "Ada Lovelace");

    private static SupplierQuotation ByMail(long? supplier = Supplier) => SupplierQuotation.ByMail("SQ-26-00001", NewRfq(), supplier);

    private static SupplierQuotationRevision Original(SupplierQuotation? quotation = null) => SupplierQuotationRevision.FirstOf(quotation ?? ByMail(), Asked, null);

    private static SupplierQuotationRevision Revision(bool toBeSent = true, int number = 1) => SupplierQuotationRevision.NextOf(ByMail(), number, Asked, "Ada Lovelace", toBeSent);

    private static SupplierQuotationLine Line(decimal quantity = 10) =>
        SupplierQuotationLine.Create(Original(), new QuotationLineAsked(1, 5, 9, "ITM-009", " Pump ", null, null, null, quantity, 7, "EA", null));

    // ---- how one begins --------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(2026, 1, "SQ-26-00001")]
    [InlineData(2027, 123456, "SQ-27-123456")]
    public void Its_number_is_the_companys_own(int year, int number, string expected) => DocumentNumbers.SupplierQuotation(year, number).ShouldBe(expected);

    [Fact]
    public void One_that_a_person_puts_in_is_new_and_has_come_in_now()
    {
        var quotation = SupplierQuotation.ByPerson("SQ-26-00001", NewRfq(), Supplier, Ada);

        (quotation.Status, quotation.Source, quotation.CreatedByName, quotation.ReceivedAt).ShouldBe((SupplierQuotationStatus.New, SupplierQuotationSource.Person, "Ada Lovelace", Morning));
        quotation.LatestRevision.ShouldBe(SupplierQuotationRevision.Original);
    }

    [Fact]
    public void One_that_is_made_only_to_ask_again_waits_for_the_supplier_and_nothing_has_come_in()
    {
        var quotation = SupplierQuotation.ToAskAgain("SQ-26-00001", NewRfq(), Supplier, Ada);

        (quotation.Status, quotation.ReceivedAt).ShouldBe((SupplierQuotationStatus.RevisionAsked, null));
    }

    [Fact]
    public void One_from_a_mail_whose_supplier_cannot_be_told_waits_for_a_person_whatever_comes_after()
    {
        var quotation = ByMail(null);
        quotation.Status.ShouldBe(SupplierQuotationStatus.SupplierToChoose);

        quotation.RecordReply(Morning, null, RfqNumber, SupplierQuotationRevision.Original, pricesRead: false);
        quotation.Status.ShouldBe(SupplierQuotationStatus.SupplierToChoose);
        quotation.Check(Ada, latestIsAnswered: true).Error!.Code.ShouldBe("supplier_quotation.supplier_not_chosen");
        quotation.AddRevision(1, Code, []).Error!.Code.ShouldBe("supplier_quotation.supplier_not_chosen");

        quotation.ChooseSupplier(Supplier, Code).IsSuccess.ShouldBeTrue();
        (quotation.SupplierId, quotation.Status).ShouldBe((Supplier, SupplierQuotationStatus.New));
        quotation.ChooseSupplier(4, "SED-S004").Error!.Code.ShouldBe("supplier_quotation.supplier_already_chosen");
        quotation.SupplierId.ShouldBe(Supplier);
    }

    // ---- where it stands -------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_reply_makes_it_new_again_and_an_older_one_does_not_turn_the_day_back()
    {
        var quotation = ByMail();
        quotation.RecordReply(Morning, Code, RfqNumber, SupplierQuotationRevision.Original, pricesRead: true);
        quotation.Check(Ada, latestIsAnswered: true).IsSuccess.ShouldBeTrue();
        (quotation.Status, quotation.CheckedByName, quotation.CheckedAt).ShouldBe((SupplierQuotationStatus.Checked, "Ada Lovelace", Morning));

        quotation.RecordReply(Morning.AddHours(-3), Code, RfqNumber, SupplierQuotationRevision.Original, pricesRead: false);
        (quotation.Status, quotation.ReceivedAt).ShouldBe((SupplierQuotationStatus.New, Morning));
    }

    [Fact]
    public void What_is_not_new_is_not_checked_a_second_time()
    {
        var quotation = ByMail();
        quotation.Check(Ada, latestIsAnswered: true);
        quotation.TakeRaisedActivities().Count.ShouldBe(1);

        quotation.Check(new StatusChange(Morning.AddDays(1), 43, "Grace Hopper"), latestIsAnswered: true).IsSuccess.ShouldBeTrue();

        quotation.CheckedByName.ShouldBe("Ada Lovelace");
        quotation.TakeRaisedActivities().ShouldBeEmpty();
    }

    [Fact]
    public void Revisions_are_numbered_one_after_another_and_each_waits_for_its_answer()
    {
        var quotation = ByMail();

        quotation.AddRevision(1, Code, ["Item 1: Quantity was 10"]).IsSuccess.ShouldBeTrue();
        (quotation.LatestRevision, quotation.Status).ShouldBe((1, SupplierQuotationStatus.RevisionAsked));
        quotation.AddRevision(2, Code, []).IsSuccess.ShouldBeTrue();
        quotation.LatestRevision.ShouldBe(2);

        Should.Throw<DomainException>(() => quotation.AddRevision(2, Code, []));
        Should.Throw<DomainException>(() => quotation.AddRevision(4, Code, []));
    }

    [Fact]
    public void A_late_reply_that_was_looked_at_leaves_it_waiting_for_the_answer_to_the_revision()
    {
        var quotation = ByMail();
        quotation.AddRevision(1, Code, []);
        quotation.RecordReply(Morning, Code, RfqNumber, SupplierQuotationRevision.Original, pricesRead: false);
        quotation.Status.ShouldBe(SupplierQuotationStatus.New);

        quotation.Check(Ada, latestIsAnswered: false);

        quotation.Status.ShouldBe(SupplierQuotationStatus.RevisionAsked);
    }

    [Fact]
    public void Answers_a_person_puts_in_make_it_new_only_when_they_are_the_ones_waited_for()
    {
        var quotation = ByMail();
        quotation.AddRevision(1, Code, []);

        quotation.RecordAnswers("Changed", null, null, answersTheLatest: false, Morning);
        (quotation.Status, quotation.ReceivedAt).ShouldBe((SupplierQuotationStatus.RevisionAsked, null));

        quotation.RecordAnswers("Changed", null, null, answersTheLatest: true, Morning);
        (quotation.Status, quotation.ReceivedAt).ShouldBe((SupplierQuotationStatus.New, Morning));
    }

    [Fact]
    public void Only_the_latest_revision_is_taken_away_and_it_is_what_it_was_before()
    {
        // Looked at, then asked again: with the revision gone it has been looked at.
        var looked = ByMail();
        looked.RecordReply(Morning, Code, RfqNumber, SupplierQuotationRevision.Original, pricesRead: true);
        looked.Check(new StatusChange(Morning.AddHours(1), 42, "Ada Lovelace"), latestIsAnswered: true);
        looked.AddRevision(1, Code, []);
        looked.RemoveLatestRevision(1, previousIsAnswered: true).IsSuccess.ShouldBeTrue();
        (looked.LatestRevision, looked.Status).ShouldBe((0, SupplierQuotationStatus.Checked));

        // Never looked at: it is new again.
        var unread = ByMail();
        unread.RecordReply(Morning, Code, RfqNumber, SupplierQuotationRevision.Original, pricesRead: true);
        unread.AddRevision(1, Code, []);
        unread.RemoveLatestRevision(1, previousIsAnswered: true);
        unread.Status.ShouldBe(SupplierQuotationStatus.New);

        // The one before is a revision nobody has answered: it goes on waiting for that.
        var waiting = SupplierQuotation.ToAskAgain("SQ-26-00002", NewRfq(), Supplier, Ada);
        waiting.AddRevision(1, Code, []);
        waiting.AddRevision(2, Code, []);
        waiting.RemoveLatestRevision(1, previousIsAnswered: false).Error!.Code.ShouldBe("supplier_quotation.revision_stays");
        waiting.RemoveLatestRevision(2, previousIsAnswered: false).IsSuccess.ShouldBeTrue();
        (waiting.LatestRevision, waiting.Status).ShouldBe((1, SupplierQuotationStatus.RevisionAsked));
    }

    [Fact]
    public void The_original_is_never_taken_away() =>
        ByMail().RemoveLatestRevision(SupplierQuotationRevision.Original, previousIsAnswered: false).Error!.Code.ShouldBe("supplier_quotation.revision_stays");

    [Fact]
    public void The_log_names_the_supplier_by_its_ID_and_says_which_version()
    {
        var quotation = ByMail();
        quotation.RecordReply(Morning, Code, RfqNumber, 1, pricesRead: true);
        quotation.RecordRevisionSent(2, Code, RfqNumber);

        var raised = quotation.TakeRaisedActivities();

        raised.Select(entry => entry.Description).ShouldBe(
        [
            "Received a reply of supplier 'SED-S003' to RFQ 'RFQ-26-00012' (Revision 1): supplier quotation 'SQ-26-00001'",
            "Sent Revision 2 of RFQ 'RFQ-26-00012' to supplier 'SED-S003' (supplier quotation 'SQ-26-00001')",
        ]);
    }

    // ---- a version: what was asked ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_version_keeps_what_was_asked_tidied()
    {
        var revision = Revision();

        revision.Asked().ShouldBe(new QuotationAsked("Request for quotation RFQ-26-00012", "Please quote.\nThank you.", new DateOnly(2027, 1, 12), "USD", "FCA"));
        (revision.Number, revision.MadeByName).ShouldBe((1, "Ada Lovelace"));
        Should.Throw<ArgumentOutOfRangeException>(() => Revision(number: 0));
    }

    [Fact]
    public void What_was_asked_becomes_known_once_and_never_changes_after_that()
    {
        var unknown = SupplierQuotationRevision.FirstOf(ByMail(null), new QuotationAsked(null, null, null, null, null), null);

        unknown.BecomeKnown(Asked);

        unknown.Subject.ShouldBe("Request for quotation RFQ-26-00012");
        Should.Throw<DomainException>(() => unknown.BecomeKnown(Asked with { Subject = "Another" }));
        Should.Throw<DomainException>(() => Revision().BecomeKnown(Asked));
    }

    // ---- a version: its sending ------------------------------------------------------------------------------------------------

    [Fact]
    public void A_revision_is_sent_once_and_one_that_failed_is_tried_again_under_the_same_id()
    {
        var revision = Revision();
        (revision.Sending, revision.CanBeSent, revision.WasSent).ShouldBe((SupplierQuotationSending.NotSent, true, false));
        var id = revision.RequestId;

        revision.BeginSend().IsSuccess.ShouldBeTrue();
        revision.MarkFailed("  The mail service could not be reached.  ");
        (revision.Sending, revision.LastError, revision.Attempts, revision.CanBeSent, revision.WasSent).ShouldBe((SupplierQuotationSending.Failed, "The mail service could not be reached.", 1, true, false));

        revision.BeginSend().IsSuccess.ShouldBeTrue();
        revision.MarkSent(Ada);
        (revision.Sending, revision.SentByName, revision.LastError, revision.Attempts, revision.RequestId).ShouldBe((SupplierQuotationSending.Sent, "Ada Lovelace", null, 2, id));
        revision.BeginSend().Error!.Message.ShouldBe("Revision 1 has already been sent.");
        revision.WasSent.ShouldBeTrue();
    }

    [Fact]
    public void One_that_came_back_is_sent_again_as_another_mail_and_the_old_notice_says_nothing_new()
    {
        var revision = Revision();
        revision.BeginSend();
        revision.MarkSent(Ada);
        var id = revision.RequestId;

        revision.MarkUndelivered(Morning.AddMinutes(5)).ShouldBeTrue();
        (revision.Sending, revision.CanBeSent, revision.LastError).ShouldBe((SupplierQuotationSending.Undelivered, true, EnquiryTexts.CameBack));
        revision.MarkUndelivered(Morning.AddMinutes(6)).ShouldBeFalse();

        revision.BeginSend();
        revision.MarkSent(Ada);
        revision.RequestId.ShouldNotBe(id);
        // The same notices are read again, as each reading starts a little before the last one ended.
        revision.MarkUndelivered(Morning.AddMinutes(5)).ShouldBeFalse();
        revision.MarkUndelivered(Morning.AddMinutes(6)).ShouldBeFalse();
        (revision.Sending, revision.LastError).ShouldBe((SupplierQuotationSending.Sent, null));
        revision.MarkUndelivered(Morning.AddMinutes(20)).ShouldBeTrue();
    }

    /// <summary>Whether a mail of it ever left decides what a supplier can know of, and whether the next one can be made.</summary>
    [Fact]
    public void A_revision_waits_until_a_mail_of_it_has_left_and_never_again()
    {
        var revision = Revision();
        revision.IsWaiting.ShouldBeTrue();
        revision.BeginSend();
        revision.IsWaiting.ShouldBeFalse("it is on its way");
        revision.MarkFailed("Refused.");
        revision.IsWaiting.ShouldBeTrue("nothing of it has left");

        revision.BeginSend();
        revision.MarkSent(Ada);
        revision.IsWaiting.ShouldBeFalse();
        revision.MarkUndelivered(Morning.AddMinutes(5));
        revision.IsWaiting.ShouldBeFalse();

        // Sent again, and refused: the first mail had gone all the same, and may have reached another of the supplier's addresses.
        revision.BeginSend();
        revision.MarkFailed("Refused.");
        (revision.Sending, revision.WasSent, revision.IsWaiting, revision.CanBeSent).ShouldBe((SupplierQuotationSending.Failed, true, false, true));

        Revision(toBeSent: false).IsWaiting.ShouldBeFalse();
        Original().IsWaiting.ShouldBeFalse();
    }

    [Fact]
    public void One_that_was_only_recorded_is_never_sent()
    {
        var recorded = Revision(toBeSent: false);

        (recorded.Sending, recorded.CanBeSent).ShouldBe((SupplierQuotationSending.Recorded, false));
        recorded.BeginSend().Error!.Message.ShouldBe("Revision 1 was only recorded, so it is not sent.");
        Original().BeginSend().Error!.Message.ShouldBe("Original was only recorded, so it is not sent.");
    }

    // ---- a version: its answers ------------------------------------------------------------------------------------------------

    [Fact]
    public void Who_answered_and_when_are_of_the_last_change_and_the_file_the_prices_are_from_stays()
    {
        var version = Original();

        version.AnswerFromSheet(12, [new QuotationNote("currency_assumed", "Item 1: no currency was given.")], Morning, byName: null);
        (version.PricesFileId, version.AnsweredAt, version.AnsweredByName).ShouldBe((12L, Morning, null));
        version.Notes().ShouldHaveSingleItem().Message.ShouldBe("Item 1: no currency was given.");

        version.Answer(new QuotationReply(" Q-77 ", new DateOnly(2027, 1, 31), "  "), Morning.AddHours(2), "Ada Lovelace");
        (version.PricesFileId, version.AnsweredAt, version.AnsweredByName).ShouldBe((12L, Morning.AddHours(2), "Ada Lovelace"));
        (version.SupplierReference, version.Remarks).ShouldBe(("Q-77", null));
    }

    [Fact]
    public void An_item_keeps_the_answer_as_the_supplier_says_it()
    {
        var line = Line();

        line.Answer(new QuotationLineAnswer(2.5m, "eur", 30, " Italy ", null, "  ", " Ex stock\r\nPacked ")).ShouldBeTrue();
        line.Answered().ShouldBe(new QuotationLineAnswer(2.5m, "EUR", 30, "Italy", null, null, "Ex stock\nPacked"));
        line.Description.ShouldBe("Pump");

        // The same answer, typed a little differently, changes nothing.
        line.Answer(new QuotationLineAnswer(2.50m, "EUR", 30, "Italy", null, null, "Ex stock\nPacked")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(-0.01, null)]
    [InlineData(null, -1)]
    [InlineData(null, 3651)]
    public void An_answer_that_cannot_be_is_refused(double? price, int? days) =>
        Should.Throw<DomainException>(() => Line().Answer(new QuotationLineAnswer(price is null ? null : (decimal)price, "USD", days)));

    [Fact]
    public void An_item_is_asked_for_in_a_quantity() => Should.Throw<DomainException>(() => Line(0));

    [Fact]
    public void A_currency_alone_is_no_answer_and_a_price_of_nothing_is_one()
    {
        new QuotationLineAnswer(Currency: "USD").SaysSomething.ShouldBeFalse();
        new QuotationLineAnswer(UnitPrice: 0).SaysSomething.ShouldBeTrue();
        new QuotationLineAnswer(Remarks: "Not offered").SaysSomething.ShouldBeTrue();
    }

    [Theory]
    [InlineData("usd", "USD", true)]
    [InlineData(" Aed ", "AED", true)]
    [InlineData("XYZ", "XYZ", false)]
    [InlineData("Dhs.", null, false)]
    [InlineData("", null, false)]
    public void A_currency_is_three_letters_and_a_known_one_is_one_there_is(string typed, string? kept, bool known)
    {
        Currencies.Clean(typed).ShouldBe(kept);
        Currencies.IsKnown(typed).ShouldBe(known);
    }
}
