using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts.Mail;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>Where a mail of the organization's mailbox belongs (docs/adr/0066, 0071): exactly one supplier's version, the customer's proposal, a person's to choose, or nowhere. Never a guess.</summary>
public sealed class ReplyMatcherTests
{
    private const string Mailbox = "buying@company.test";

    // Company 1: RFQ 12 was asked of A and B, RFQ 15 of A only. Company 2 has an RFQ of its own with the number of RFQ 12, asked of C.
    private static readonly ReplySupplier A = new(1, "SUP-A", ["sales@a.test", "ann@a.test"], []);
    private static readonly ReplySupplier B = new(2, "SUP-B", ["info@b.test"], ["agent@elsewhere.test"]);
    private static readonly ReplySupplier C = new(3, "SUP-C", ["info@c.test"], []);
    private static readonly ReplyRfq Twelve = new(12, "RFQ-26-00012", 1, 10, [A, B]);
    private static readonly ReplyRfq Fifteen = new(15, "RFQ-26-00015", 1, 10, [A]);
    private static readonly ReplyRfq OtherTwelve = new(99, "RFQ-26-00012", 2, 20, [C]);

    // The enquiries of RFQ 12 to A (501) and B (502) and of RFQ 15 to A (503); a quotation of A for RFQ 12 that was made without an enquiry is 601.
    private static readonly ReplyTarget[] Targets = [new(501, 12, 1), new(502, 12, 2), new(503, 15, 1), new(601, 12, 1)];
    private static readonly ReplyFacts One = new([Twelve, Fifteen], Targets);
    private static readonly ReplyFacts Two = new([Twelve, Fifteen, OtherTwelve], [.. Targets, new(701, 99, 3)]);

    // The same two RFQs once the customer is offered something for them: proposal 801 for RFQ 12 has been sent, and 802 for RFQ 15 is still being prepared.
    private static readonly ReplyCustomer Gulf = new(["buyer@gulf.test", "office@gulf.test"], ["agent@broker.test"]);
    private static readonly ReplyRfq Offered = Twelve with { Customer = Gulf, Proposal = new(801, "PRP-26-00007", WasSent: true) };
    private static readonly ReplyRfq Preparing = Fifteen with { Customer = Gulf, Proposal = new(802, "PRP-26-00008", WasSent: false) };
    private static readonly ReplyFacts Proposed = new([Offered, Preparing], [.. Targets, new(801, 12, null), new(802, 15, null)]);

    private static MailboxMessage Mail(
        string subject,
        string text = "",
        string? from = "somebody@unknown.test",
        MailboxAttachment[]? files = null,
        string[]? to = null,
        bool own = false,
        bool automatic = false,
        bool failure = false,
        bool doubtful = false) =>
        new("id", "<id@test>", own, new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), "Somebody", own ? Mailbox : from, to ?? [Mailbox], subject, text, false, files ?? [], automatic, failure, doubtful, false);

    private static MailboxAttachment File(string name, string? type = "application/pdf", string kind = MailboxAttachmentKinds.File) => new("a", name, type, 100, false, kind);

    private static AnsweredSheet Sheet(string rfq, string? supplier, int revision = 0, bool priced = true) =>
        new(rfq, supplier, revision, [new AnsweredRow(12, 1, "ITM-1", null, priced ? new SourceCell("5", 5) : SourceCell.Empty, SourceCell.Empty, SourceCell.Empty, SourceCell.Empty, SourceCell.Empty, SourceCell.Empty, SourceCell.Empty)]);

    private static ReplyMatch Match(MailboxMessage mail, ReplyFacts? facts = null, params AnsweredSheet[] sheets) => ReplyMatcher.Match(ReplyClues.Of(mail, Mailbox, sheets), facts ?? One);

    private static void ShouldBe(ReplyMatch match, ReplyRfq rfq, ReplySupplier? supplier, int? version)
    {
        match.Place.ShouldBe(ReplyPlace.Quotation);
        (match.Rfq, match.Supplier, match.Version).ShouldBe((rfq, supplier, version));
    }

    private static void ShouldBeProposal(ReplyMatch match, ReplyRfq rfq, int? version)
    {
        match.Place.ShouldBe(ReplyPlace.Proposal);
        (match.Rfq, match.Supplier, match.Version).ShouldBe((rfq, null, version));
    }

    private static void ShouldBeUnclear(ReplyMatch match, params ReplyRfq[] between)
    {
        match.Place.ShouldBe(ReplyPlace.Unclear);
        match.Between.ShouldBe(between);
    }

    // --- the reference ---

    [Fact]
    public void A_reference_names_the_supplier_and_the_version_whatever_address_it_comes_from()
    {
        ShouldBe(Match(Mail("RE: Request for quotation RFQ-26-00012 [Ref 501]")), Twelve, A, 0);
        ShouldBe(Match(Mail("RE: Request for quotation RFQ-26-00012 [Ref 501-2]")), Twelve, A, 2);
        ShouldBe(Match(Mail("RE: something else entirely [Ref 502-1]", from: "sales@a.test")), Twelve, B, 1);
        ShouldBe(Match(Mail("RE: a quotation without an enquiry [Ref 601-3]")), Twelve, A, 3);
    }

    [Fact]
    public void A_reference_in_the_quoted_text_does_when_the_subject_was_written_anew()
    {
        var text = "Please find our offer.\n\nSubject: Revised request RFQ-26-00012 [Ref 501-2]\n...\nSubject: Request for quotation RFQ-26-00012 [Ref 501]";

        ShouldBe(Match(Mail("Our offer 4711", text)), Twelve, A, 2);
    }

    [Fact]
    public void Of_several_versions_in_the_subject_the_last_asked_counts() =>
        ShouldBe(Match(Mail("RE: [Ref 501] RFQ-26-00012 [Ref 501-1]")), Twelve, A, 1);

    [Fact]
    public void References_to_more_than_one_quotation_name_none()
    {
        ShouldBe(Match(Mail("RE: RFQ-26-00012 [Ref 501] [Ref 502]")), Twelve, null, null);
        ShouldBe(Match(Mail("Offers", "[Ref 501] and [Ref 503]", from: "sales@a.test", files: [File("RFQ-26-00015 offer.pdf")])), Fifteen, A, null);
    }

    [Fact]
    public void A_number_typed_into_the_subject_is_stronger_than_a_reference_left_over_from_another_RFQ()
    {
        ShouldBe(Match(Mail("RFQ-26-00015, our offer", "Subject: RFQ-26-00012 [Ref 501]", from: "sales@a.test")), Fifteen, A, null);
        ShouldBe(Match(Mail("RFQ-26-00015, our offer [Ref 501]", from: "sales@a.test")), Fifteen, A, null);

        // Our number in the subject that is nobody's RFQ says nothing.
        ShouldBe(Match(Mail("RFQ-26-99999, our offer [Ref 501]")), Twelve, A, 0);
    }

    [Fact]
    public void A_reference_nobody_knows_is_passed_over()
    {
        ShouldBe(Match(Mail("RE: RFQ-26-00012 [Ref 9999]", from: "ann@a.test")), Twelve, A, null);
        Match(Mail("RE: your order [Ref 9999]")).ShouldBe(ReplyMatch.Nowhere);
    }

    [Fact]
    public void An_answer_to_another_installation_that_reads_the_same_mailbox_is_left_to_it()
    {
        Match(Mail("RE: Request for quotation RFQ-26-00012 [Ref 9999]", from: "new@nobody.test")).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("RE: Request for quotation RFQ-26-00012 [Ref 9999]", from: "new@nobody.test"), Two).ShouldBe(ReplyMatch.Nowhere);
    }

    // --- our own sheet ---

    [Fact]
    public void Our_own_sheet_says_whose_it_is_and_which_version_it_answers()
    {
        ShouldBe(Match(Mail("Offer", files: [File("offer.xlsx")]), sheets: Sheet("RFQ-26-00012", "sup-b", 1)), Twelve, B, 1);
        ShouldBe(Match(Mail("Offer"), Two, Sheet("RFQ-26-00012", "SUP-C")), OtherTwelve, C, 0);
    }

    [Theory]
    [InlineData("[Ref 501]", 2, 2)] // The latest sheet was answered in an older mail.
    [InlineData("[Ref 501-2]", 0, 2)] // The mail about revision 2 was answered with the first sheet.
    [InlineData("[Ref 501-1]", 1, 1)]
    public void The_version_is_the_later_of_what_the_mail_and_its_sheet_name(string reference, int sheet, int version) =>
        ShouldBe(Match(Mail($"RE: RFQ-26-00012 {reference}"), sheets: Sheet("RFQ-26-00012", "SUP-A", sheet)), Twelve, A, version);

    [Fact]
    public void A_sheet_of_another_quotation_says_nothing_about_the_version()
    {
        ShouldBe(Match(Mail("RE: RFQ-26-00012 [Ref 501]"), sheets: [Sheet("RFQ-26-00015", "SUP-A", 4), Sheet("RFQ-26-00012", "SUP-B", 3)]), Twelve, A, 0);
        ShouldBe(Match(Mail("RE: RFQ-26-00012 [Ref 501]"), sheets: Sheet("RFQ-26-00012", null, 1)), Twelve, A, 1);
    }

    [Fact]
    public void Of_two_sheets_the_one_with_prices_says_which_version_is_answered() =>
        ShouldBe(Match(Mail("Offer"), sheets: [Sheet("RFQ-26-00012", "SUP-A", 1), Sheet("RFQ-26-00012", "SUP-A", 2, priced: false)]), Twelve, A, 1);

    [Fact]
    public void Sheets_of_two_quotations_in_one_mail_say_neither()
    {
        AnsweredSheet[] both = [Sheet("RFQ-26-00012", "SUP-A"), Sheet("RFQ-26-00015", "SUP-A")];

        ShouldBe(Match(Mail("Our offer for RFQ-26-00015", from: "sales@a.test"), sheets: both), Fifteen, A, 0);
        ShouldBeUnclear(Match(Mail("Our offers", from: "sales@a.test"), sheets: both), Twelve, Fifteen);
    }

    [Fact]
    public void A_sheet_without_its_supplier_or_with_one_that_was_not_asked_still_says_which_RFQ()
    {
        ShouldBe(Match(Mail("Offer"), sheets: Sheet("RFQ-26-00015", null)), Fifteen, null, null);
        ShouldBe(Match(Mail("Offer"), sheets: Sheet("RFQ-26-00015", "SUP-B")), Fifteen, null, null);
    }

    // --- the RFQ number and the address ---

    [Theory]
    [InlineData("Offer for RFQ-26-00012", "", "SALES@A.test")]
    [InlineData("Offer for rfq 26 00012", "", " ann@a.test ")]
    [InlineData("Our offer 4711", "with reference to your RFQ-26-00012", "sales@a.test")]
    public void A_number_and_the_address_of_one_supplier_that_was_asked_name_the_latest_version(string subject, string text, string from) =>
        ShouldBe(Match(Mail(subject, text, from)), Twelve, A, null);

    [Fact]
    public void The_name_of_a_file_does_when_neither_subject_nor_text_say_it() =>
        ShouldBe(Match(Mail("Offer", from: "info@b.test", files: [File("RFQ-26-00012 SUP-B.pdf")])), Twelve, B, null);

    [Fact]
    public void The_number_in_the_subject_goes_before_the_ones_in_the_text() =>
        ShouldBe(Match(Mail("Offer for RFQ-26-00015", "Our last mail was about RFQ-26-00012", "sales@a.test")), Fifteen, A, null);

    [Fact]
    public void An_address_that_wrote_for_a_supplier_before_is_known() =>
        ShouldBe(Match(Mail("Offer for RFQ-26-00012", from: "agent@elsewhere.test")), Twelve, B, null);

    [Fact]
    public void Without_exactly_one_supplier_a_person_chooses()
    {
        ShouldBe(Match(Mail("Offer for RFQ-26-00012", from: "new@nobody.test")), Twelve, null, null);
        ShouldBe(Match(Mail("Offer for RFQ-26-00015", from: "info@b.test")), Fifteen, null, null);

        var shared = Twelve with { Suppliers = [A, B with { Addresses = ["sales@a.test"] }] };
        ShouldBe(Match(Mail("Offer for RFQ-26-00012", from: "sales@a.test"), One with { Rfqs = [shared] }), shared, null, null);
    }

    [Fact]
    public void The_same_number_in_two_companies_is_told_apart_by_the_address_and_otherwise_counted()
    {
        ShouldBe(Match(Mail("Offer for RFQ-26-00012", from: "info@c.test"), Two), OtherTwelve, C, null);
        ShouldBe(Match(Mail("Offer for RFQ-26-00012", from: "sales@a.test"), Two), Twelve, A, null);
        ShouldBeUnclear(Match(Mail("Offer for RFQ-26-00012", from: "new@nobody.test"), Two), Twelve, OtherTwelve);
    }

    [Fact]
    public void Two_RFQs_of_one_supplier_in_one_mail_are_counted_and_not_guessed() =>
        ShouldBeUnclear(Match(Mail("Offers for RFQ-26-00012 and RFQ-26-00015", from: "sales@a.test")), Twelve, Fifteen);

    [Fact]
    public void A_longer_number_is_another_RFQ_and_other_mail_is_no_business_of_ours()
    {
        Match(Mail("Offer for RFQ-26-000123", from: "sales@a.test")).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("Reset your password", "Follow this link")).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("Price list", from: "sales@a.test", files: [File("prices.xlsx")])).ShouldBe(ReplyMatch.Nowhere);
    }

    // --- colleagues, and mail that nobody wrote ---

    [Fact]
    public void A_colleague_is_not_a_supplier_nobody_knows()
    {
        Match(Mail("Question about RFQ-26-00012", from: "someone@company.test")).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("Question about RFQ-26-00012", from: "someone@COMPANY.test"), Two).ShouldBe(ReplyMatch.Nowhere);

        // What was forwarded to the mailbox with its reference, or with the sheet, is the supplier's answer all the same.
        var handedIn = Match(Mail("FW: RFQ-26-00012 [Ref 502]", from: "someone@company.test", to: ["Buying@company.test"]));
        ShouldBe(handedIn, Twelve, B, 0);
        handedIn.IsOurs.ShouldBeFalse();
        ShouldBe(Match(Mail("FW: offer", from: "someone@company.test"), sheets: Sheet("RFQ-26-00012", "SUP-B")), Twelve, B, 0);
    }

    [Fact]
    public void A_colleague_who_writes_to_the_supplier_writes_for_us()
    {
        foreach (var subject in new[] { "RE: RFQ-26-00012 [Ref 501-1]", "RFQ-26-00012: a reminder" })
        {
            // With a copy to the mailbox, or a blind one, which does not show.
            foreach (var to in new[] { new[] { "sales@a.test", Mailbox }, ["ann@a.test"] })
            {
                var match = Match(Mail(subject, from: "someone@company.test", to: to, files: [File("Drawing.pdf")]));

                (match.Place, match.Rfq, match.Supplier).ShouldBe((ReplyPlace.Quotation, Twelve, A));
                (match.IsOurs, match.WentToThem).ShouldBe((true, true));
            }
        }

        // Even when our own filled sheet hangs on it: what the supplier answered is not answered again.
        Match(Mail("RE: RFQ-26-00012 [Ref 501]", from: "someone@company.test", to: ["sales@a.test", Mailbox]), sheets: Sheet("RFQ-26-00012", "SUP-A")).IsOurs.ShouldBeTrue();
    }

    [Fact]
    public void What_a_colleague_writes_to_others_about_it_is_theirs()
    {
        Match(Mail("FW: RFQ-26-00012 [Ref 501]", "What do you think?", "someone@company.test", [File("offer.pdf")], ["boss@company.test", Mailbox])).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("FW: offer", from: "someone@company.test", to: ["boss@company.test"]), sheets: Sheet("RFQ-26-00012", "SUP-B")).ShouldBe(ReplyMatch.Nowhere);

        // To the customer, say: neither the supplier's answer nor something it was sent.
        Match(Mail("RFQ-26-00012 [Ref 501]", from: "someone@company.test", to: ["buyer@customer.test", Mailbox])).ShouldBe(ReplyMatch.Nowhere);
    }

    [Fact]
    public void An_address_on_record_for_a_supplier_is_that_supplier_s_whatever_its_domain()
    {
        var sister = B with { Addresses = ["trading@company.test"] };
        var asked = Twelve with { Suppliers = [A, sister] };
        var facts = One with { Rfqs = [asked, Fifteen] };

        ShouldBe(Match(Mail("Offer for RFQ-26-00012", from: "Trading@Company.test"), facts), asked, sister, null);
        var answer = Match(Mail("RE: RFQ-26-00012 [Ref 502]", from: "trading@company.test"), facts);
        ShouldBe(answer, asked, sister, 0);
        answer.IsOurs.ShouldBeFalse();
    }

    [Fact]
    public void Whoever_only_says_to_be_a_colleague_is_taken_for_nobody_in_particular()
    {
        var match = Match(Mail("RE: RFQ-26-00012 [Ref 501]", from: "boss@company.test", to: ["sales@a.test", Mailbox], doubtful: true));

        ShouldBe(match, Twelve, A, 0);
        match.IsOurs.ShouldBeFalse();
    }

    [Fact]
    public void An_out_of_office_reply_says_nothing_and_a_quotation_a_system_sends_does()
    {
        var subject = "Automatic reply: RFQ-26-00012 [Ref 501]";
        Match(Mail(subject, automatic: true)).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail(subject, automatic: true, files: [File("logo.png", "image/png"), File("a mail", null, MailboxAttachmentKinds.Mail)])).ShouldBe(ReplyMatch.Nowhere);

        ShouldBe(Match(Mail("Quotation for RFQ-26-00012 [Ref 501]", automatic: true, files: [File("Quotation 4711.pdf")])), Twelve, A, 0);
        ShouldBe(Match(Mail("Quotation for RFQ-26-00012 [Ref 501]", automatic: true, files: [File("Quotation 4711", "application/pdf; name=x")])), Twelve, A, 0);
    }

    [Theory]
    [InlineData("Ann Sales.vcf", "text/vcard")]
    [InlineData("smime.p7s", "application/pkcs7-signature")]
    [InlineData("invite.ics", "text/calendar")]
    [InlineData("winmail.dat", "application/ms-tnef")]
    [InlineData("disclaimer.txt", "text/plain")]
    public void What_mail_programs_hang_on_by_themselves_makes_no_quotation_of_an_automatic_reply(string name, string type) =>
        Match(Mail("Automatic reply: RFQ-26-00012 [Ref 501]", automatic: true, files: [File(name, type)])).ShouldBe(ReplyMatch.Nowhere);

    // --- a mail that came back ---

    [Fact]
    public void A_mail_that_could_not_be_delivered_is_known_by_its_reference_alone()
    {
        ShouldBe(Match(Mail("Undeliverable: RFQ-26-00012 [Ref 502-1]", from: "postmaster@b.test", failure: true)), Twelve, B, 1);
        ShouldBe(Match(Mail("Undelivered Mail Returned to Sender", from: null, failure: true, files: [File("Request RFQ-26-00012 [Ref 502]", null, MailboxAttachmentKinds.Mail)])), Twelve, B, 0);
        ShouldBe(Match(Mail("Undelivered Mail Returned to Sender", "Subject: Revised [Ref 501-2]\nSubject: [Ref 501]", failure: true)), Twelve, A, 2);

        Match(Mail("Undeliverable: about RFQ-26-00012", from: "postmaster@b.test", failure: true)).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("Undeliverable: Reset your password", failure: true)).ShouldBe(ReplyMatch.Nowhere);
    }

    [Theory]
    [InlineData("Your message to sales@a.test couldn't be delivered.", false)]
    [InlineData("Your message to ANN@A.test, buyer@customer.test couldn't be delivered.", false)]
    [InlineData("Delivery to j.smith@a.test failed: the mail was passed on to a mailbox that is full.", false)] // The supplier's own people.
    [InlineData("The message could not be delivered.\nMessage-ID: <AB1PR01MB12@AB1PR01MB12.eurprd01.prod.outlook.com>\nFrom: buying@company.test\nReporting: postmaster@mail.test", false)] // It names nobody.
    [InlineData("Your message to buyer@customer.test couldn't be delivered.", true)]
    [InlineData("Your message to <someone.else@elsewhere.test> couldn't be delivered.\nSender: buying@company.test", true)]
    public void A_notice_that_names_others_only_is_about_a_mail_that_was_forwarded_to_them(string text, bool aboutAnother)
    {
        var match = Match(Mail("Undeliverable: FW: RFQ-26-00012 [Ref 501]", text, "postmaster@mail.test", failure: true));

        ShouldBe(match, Twelve, A, 0);
        match.IsAboutAnother.ShouldBe(aboutAnother);
    }

    // --- what was written from the mailbox itself ---

    [Fact]
    public void A_mail_written_by_hand_belongs_to_the_supplier_it_went_to()
    {
        var byReference = Match(Mail("RE: RFQ-26-00012 [Ref 501-1]", own: true, to: ["ann@a.test", "someone@company.test"]));
        ShouldBe(byReference, Twelve, A, 1);
        byReference.WentToThem.ShouldBeTrue();

        var byNumber = Match(Mail("RFQ-26-00012: please quote again", own: true, to: ["agent@elsewhere.test"]));
        ShouldBe(byNumber, Twelve, B, null);
        byNumber.WentToThem.ShouldBeTrue();
    }

    [Fact]
    public void What_colleagues_write_to_each_other_about_it_is_theirs()
    {
        Match(Mail("FW: RFQ-26-00012 [Ref 501]", own: true, to: ["someone@company.test"])).WentToThem.ShouldBeFalse();
        Match(Mail("RFQ-26-00012: what do you think?", own: true, to: ["someone@company.test"])).ShouldBe(ReplyMatch.Nowhere);
    }

    [Fact]
    public void One_mail_by_hand_to_two_suppliers_is_put_with_neither() =>
        Match(Mail("RFQ-26-00012: please quote again", own: true, to: ["sales@a.test", "info@b.test"])).ShouldBe(ReplyMatch.Nowhere);

    [Fact]
    public void A_mail_of_our_own_is_never_a_person_s_to_choose()
    {
        Match(Mail("RFQ-26-00012: please quote", own: true, to: ["new@nobody.test"])).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("RFQ-26-00012: please quote", own: true, to: ["new@nobody.test"]), Two).ShouldBe(ReplyMatch.Nowhere);
    }

    // --- the customer, and its proposal ---

    [Fact]
    public void A_reference_names_the_proposal_and_the_version_whatever_address_it_comes_from()
    {
        ShouldBeProposal(Match(Mail("RE: Proposal PRP-26-00007 for your RFQ 6000158172 [Ref 801]"), Proposed), Offered, 0);
        ShouldBeProposal(Match(Mail("RE: Revision 1 of proposal PRP-26-00007 [Ref 801-1]", from: "buyer@gulf.test"), Proposed), Offered, 1);
        ShouldBeProposal(Match(Mail("RE: something else [Ref 801-1]"), Proposed), Offered, 1);
        ShouldBeProposal(Match(Mail("Our order", "Subject: Revision 2 of proposal PRP-26-00007 [Ref 801-2]\n...\nSubject: Proposal PRP-26-00007 [Ref 801]"), Proposed), Offered, 2);
    }

    [Fact]
    public void A_reference_counts_only_with_the_proposal_number_it_went_out_with()
    {
        // Two installations read the same mailbox, and both have given somebody the reference 801.
        Match(Mail("RE: Proposal PRP-26-00099 [Ref 801]"), Proposed).ShouldBe(ReplyMatch.Nowhere);

        // A number in the subject that was typed anew says more than the reference of an older mail.
        ShouldBeUnclear(Match(Mail("PRP-26-00008 [Ref 801]", from: "buyer@gulf.test"), Proposed), Preparing);
        ShouldBeProposal(Match(Mail("Proposal PRP-26-00007 [Ref 501]", from: "buyer@gulf.test"), Proposed), Offered, null);
        ShouldBe(Match(Mail("Our offer RFQ-26-00015 [Ref 801]", from: "sales@a.test"), Proposed), Preparing, A, null);
    }

    [Fact]
    public void What_was_never_sent_cannot_be_answered()
    {
        Match(Mail("RE: [Ref 802]"), Proposed).ShouldBe(ReplyMatch.Nowhere);
        ShouldBeUnclear(Match(Mail("RE: PRP-26-00008 [Ref 802]", from: "buyer@gulf.test"), Proposed), Preparing);
        ShouldBeUnclear(Match(Mail("About PRP-26-00008", from: "new@nobody.test"), Proposed), Preparing);
    }

    [Theory]
    [InlineData("Your proposal PRP-26-00007", "", "buyer@gulf.test")]
    [InlineData("Our order 4500012345", "for your offer prp 26 00007", "OFFICE@gulf.test")]
    [InlineData("Our order 4500012345", "for your offer PRP-26-00007", "agent@broker.test")] // It has written about this proposal before.
    [InlineData("RFQ-26-00012", "Somebody told us your own number.", "buyer@gulf.test")]
    public void The_customer_is_known_by_its_address_with_the_number_of_the_proposal_or_of_the_RFQ(string subject, string text, string from) =>
        ShouldBeProposal(Match(Mail(subject, text, from), Proposed), Offered, null);

    [Fact]
    public void The_name_of_a_file_does_for_a_proposal_too() =>
        ShouldBeProposal(Match(Mail("Signed", from: "buyer@gulf.test", files: [File("PRP-26-00007 signed.pdf")]), Proposed), Offered, null);

    [Fact]
    public void What_the_customer_writes_is_never_a_quotation_of_a_supplier_nobody_knows()
    {
        // Nothing has been sent to the customer yet: somebody has to look, and nothing is filed.
        ShouldBeUnclear(Match(Mail("Question about RFQ-26-00015", from: "buyer@gulf.test"), Proposed), Preparing);
        ShouldBeUnclear(Match(Mail("Question about RFQ-26-00012", from: "buyer@gulf.test"), One with { Rfqs = [Twelve with { Customer = Gulf }] }), Twelve with { Customer = Gulf });

        // Of two RFQs of that customer, it cannot be said which.
        ShouldBeUnclear(Match(Mail("Question about RFQ-26-00012 and RFQ-26-00015", from: "buyer@gulf.test"), Proposed), Offered, Preparing);
    }

    [Fact]
    public void A_supplier_s_mail_for_the_same_RFQ_is_a_quotation_as_before()
    {
        ShouldBe(Match(Mail("RE: Request for quotation RFQ-26-00012 [Ref 501-1]"), Proposed), Offered, A, 1);
        ShouldBe(Match(Mail("Offer for RFQ-26-00012", from: "info@b.test"), Proposed), Offered, B, null);
        ShouldBe(Match(Mail("Offer"), Proposed, Sheet("RFQ-26-00012", "SUP-B", 1)), Offered, B, 1);

        // The number of the RFQ was told to suppliers only, so whoever names it is one: a person chooses which.
        ShouldBe(Match(Mail("Offer for RFQ-26-00012", from: "new@nobody.test"), Proposed), Offered, null, null);
    }

    [Fact]
    public void The_number_of_a_proposal_was_told_to_its_customer_only()
    {
        ShouldBeProposal(Match(Mail("Your proposal PRP-26-00007", from: "new@nobody.test"), Proposed), Offered, null);

        // Whoever names both numbers has them from the company itself, and may be either.
        ShouldBeUnclear(Match(Mail("PRP-26-00007 for RFQ-26-00012", from: "new@nobody.test"), Proposed), Offered);

        // The numbers of this installation do not name what another one sent.
        Match(Mail("Your proposal PRP-26-00007 [Ref 9999]", from: "new@nobody.test"), Proposed).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("Your proposal PRP-26-00099", from: "buyer@gulf.test"), Proposed).ShouldBe(ReplyMatch.Nowhere);
    }

    [Fact]
    public void An_address_that_a_supplier_and_the_customer_are_both_known_by_says_nothing()
    {
        var shared = Offered with { Suppliers = [A with { Addresses = ["sales@a.test", "buyer@gulf.test"] }, B] };
        var facts = Proposed with { Rfqs = [shared, Preparing] };

        ShouldBeUnclear(Match(Mail("RFQ-26-00012", from: "buyer@gulf.test"), facts), shared);

        // The reference does.
        ShouldBe(Match(Mail("RFQ-26-00012 [Ref 501]", from: "buyer@gulf.test"), facts), shared, facts.Rfqs[0].Suppliers[0], 0);
        ShouldBeProposal(Match(Mail("PRP-26-00007 [Ref 801]", from: "buyer@gulf.test"), facts), shared, 0);
    }

    [Fact]
    public void References_to_a_quotation_and_to_a_proposal_in_one_mail_name_neither()
    {
        Match(Mail("[Ref 501] [Ref 801]"), Proposed).ShouldBe(ReplyMatch.Nowhere);
        ShouldBeProposal(Match(Mail("Question", "PRP-26-00007 [Ref 801] and [Ref 501]", "buyer@gulf.test"), Proposed), Offered, null);
    }

    [Fact]
    public void A_colleague_writes_to_the_customer_for_us_and_hands_in_what_they_were_answered()
    {
        var ours = Match(Mail("RE: Proposal PRP-26-00007 [Ref 801]", from: "someone@company.test", to: ["buyer@gulf.test", Mailbox]), Proposed);
        ShouldBeProposal(ours, Offered, 0);
        (ours.IsOurs, ours.WentToThem).ShouldBe((true, true));

        var reminder = Match(Mail("PRP-26-00007: a reminder", from: "someone@company.test", to: ["office@gulf.test"]), Proposed);
        ShouldBeProposal(reminder, Offered, null);
        reminder.IsOurs.ShouldBeTrue();

        var handedIn = Match(Mail("FW: Proposal PRP-26-00007 [Ref 801-1]", from: "someone@company.test"), Proposed);
        ShouldBeProposal(handedIn, Offered, 1);
        handedIn.IsOurs.ShouldBeFalse();

        // What colleagues say to each other about it is theirs, and a number alone does not hand anything in.
        Match(Mail("FW: Proposal PRP-26-00007 [Ref 801]", from: "someone@company.test", to: ["boss@company.test", Mailbox]), Proposed).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("Question about PRP-26-00007", from: "someone@company.test"), Proposed).ShouldBe(ReplyMatch.Nowhere);
    }

    [Fact]
    public void What_was_written_to_the_customer_from_the_mailbox_belongs_to_the_proposal_once_it_was_sent()
    {
        var copy = Match(Mail("Proposal PRP-26-00007 [Ref 801-1]", own: true, to: ["buyer@gulf.test"]), Proposed);
        ShouldBeProposal(copy, Offered, 1);
        (copy.IsOurs, copy.WentToThem).ShouldBe((true, true));

        ShouldBeProposal(Match(Mail("PRP-26-00007: have you decided?", own: true, to: ["agent@broker.test"]), Proposed), Offered, null);
        Match(Mail("RFQ-26-00015: a question", own: true, to: ["buyer@gulf.test"]), Proposed).ShouldBe(ReplyMatch.Nowhere);
        Match(Mail("PRP-26-00007: what do you think?", own: true, to: ["someone@company.test"]), Proposed).ShouldBe(ReplyMatch.Nowhere);

        // One mail by hand to the customer and to a supplier is put with neither.
        Match(Mail("RFQ-26-00012", own: true, to: ["buyer@gulf.test", "sales@a.test"]), Proposed).ShouldBe(ReplyMatch.Nowhere);
    }

    [Fact]
    public void An_out_of_office_reply_of_the_customer_says_nothing_and_an_order_its_system_sends_does()
    {
        Match(Mail("Automatic reply: PRP-26-00007 [Ref 801]", automatic: true, from: "buyer@gulf.test"), Proposed).ShouldBe(ReplyMatch.Nowhere);
        ShouldBeProposal(Match(Mail("Purchase order for PRP-26-00007 [Ref 801]", automatic: true, files: [File("4500012345.pdf")]), Proposed), Offered, 0);
    }

    [Theory]
    [InlineData("Your message to buyer@gulf.test couldn't be delivered.", false)]
    [InlineData("Your message to k.saeed@gulf.test couldn't be delivered.", false)] // The customer's own people.
    [InlineData("The message could not be delivered.", false)]
    [InlineData("Your message to boss@elsewhere.test couldn't be delivered.", true)]
    public void A_proposal_that_came_back_is_known_by_its_reference(string text, bool aboutAnother)
    {
        var match = Match(Mail("Undeliverable: Proposal PRP-26-00007 [Ref 801-1]", text, "postmaster@mail.test", failure: true), Proposed);

        ShouldBeProposal(match, Offered, 1);
        match.IsAboutAnother.ShouldBe(aboutAnother);

        Match(Mail("Undeliverable: Proposal PRP-26-00007", text, "postmaster@mail.test", failure: true), Proposed).ShouldBe(ReplyMatch.Nowhere);
    }

    // --- what is looked up ---

    [Fact]
    public void Everything_a_mail_names_is_looked_up_once()
    {
        var clues = ReplyClues.Of(
            Mail("RFQ-26-00012 [Ref 501]", "RFQ-26-00015 [Ref 501] [Ref 503-1], PRP-26-00007 and prp-26-00008", files: [File("RFQ-26-00012 [Ref 502].pdf"), File("PRP-26-00007.pdf")]),
            Mailbox,
            [Sheet("rfq-26-00016 ", "SUP-A")]);

        clues.References().ShouldBe([501, 502, 503]);
        clues.Numbers().ShouldBe(["RFQ-26-00012", "RFQ-26-00016", "RFQ-26-00015"]);
        clues.Proposals().ShouldBe(["PRP-26-00007", "PRP-26-00008"]);
    }
}
