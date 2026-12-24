using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Mail;

namespace CompanyERP.Identity.Tests.Mail;

/// <summary>What of the organization's mailbox is handed on, and what kind of mail it is said to be (docs/adr/0066). Everything else in the mailbox stays between it and the people who use it.</summary>
public sealed class MailboxJudgeTests
{
    private const string Mailbox = "office@company.example";
    private const string Supplier = "sales@supplier.example";

    private static readonly DateTimeOffset At = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
    private static readonly MailHeader Travelled = new("Received", "from mail.supplier.example");

    private static MailboxItem Mail(
        string subject = "RE: Enquiry [Ref 10482]",
        string text = "Please find our offer.",
        string? from = Supplier,
        bool isSent = false,
        bool isJunk = false,
        MailHeader[]? headers = null,
        params MailboxItemAttachment[] files) =>
        new(new MailboxEntry("id", "<id@mail.example>", At, isSent, isJunk), "Sales", from, [Mailbox], subject, text, false, headers ?? [Travelled], files);

    private static MailboxItemAttachment File(string name, string? type = null, bool isInline = false, string kind = MailboxAttachmentKinds.File) => new("f", name, type, 100, isInline, kind);

    private static MailboxMessage? Judge(MailboxItem mail) => MailboxJudge.Judge(mail, Mailbox);

    private static MailboxMessage Handed(MailboxItem mail) => Judge(mail).ShouldNotBeNull();

    // --- what is handed on ---

    [Theory]
    [InlineData("RE: Enquiry [Ref 10482]", "Hello")]
    [InlineData("AW: Anfrage [ref 10482-2]", "Hello")]
    [InlineData("Our quotation", "Your subject was: Enquiry [Ref 10482]")]
    [InlineData("Offer for RFQ-26-00012", "Hello")]
    [InlineData("Our quotation", "for your rfq 26-00012, as asked")]
    [InlineData("RE: Proposal PRP-26-00007 for your RFQ 6000158172", "Hello")]
    [InlineData("Our order 4500012345", "for your proposal prp 26 00007")]
    public void A_mail_that_names_a_reference_an_RFQ_or_a_proposal_is_handed_on(string subject, string text) => Handed(Mail(subject, text)).Subject.ShouldBe(subject);

    [Theory]
    [InlineData("Lunch on Friday?", "See you there")]
    [InlineData("Reset your password", "Open this link")]
    [InlineData("Invoice 26-00012", "Please pay")]
    [InlineData("RFQ-26-12", "Not a number the company writes")]
    [InlineData("Your RFQ 6000158172", "The customer's own number is nothing the company gave")]
    [InlineData("Proposal 26-00007", "Marriage")]
    public void Any_other_mail_stays_where_it_is(string subject, string text) => Judge(Mail(subject, text)).ShouldBeNull();

    [Fact]
    public void The_name_of_a_file_can_name_the_RFQ()
    {
        Judge(Mail("Offer", "See attached", files: File("Offer RFQ-26-00012.pdf"))).ShouldNotBeNull();
        Judge(Mail("Order", "See attached", files: File("PRP-26-00007 signed.pdf"))).ShouldNotBeNull();
        Judge(Mail("Offer", "See attached", files: File("Offer.pdf"))).ShouldBeNull();
    }

    [Theory]
    [InlineData("anything.xlsx", null, false)]
    [InlineData("ANYTHING.XLS", null, false)]
    [InlineData("no name", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", false)]
    [InlineData("marked as in the text.xlsx", null, true)]
    public void An_Excel_file_may_be_our_own_sheet_so_its_mail_is_handed_on(string name, string? type, bool isInline) =>
        Judge(Mail("Offer", "See attached", files: File(name, type, isInline))).ShouldNotBeNull();

    [Fact]
    public void An_Excel_file_that_is_only_a_link_or_another_mail_or_that_the_mailbox_sent_itself_says_nothing()
    {
        Judge(Mail("Offer", "x", files: File("prices.xlsx", kind: MailboxAttachmentKinds.Link))).ShouldBeNull();
        Judge(Mail("Offer", "x", files: File("prices.xlsx", kind: MailboxAttachmentKinds.Mail))).ShouldBeNull();
        Judge(Mail("Price list", "x", from: Mailbox, isSent: true, files: File("prices.xlsx"))).ShouldBeNull();
    }

    // --- whose mail it is ---

    [Fact]
    public void What_was_sent_from_the_mailbox_is_its_own_also_when_it_was_moved_or_went_out_under_another_of_its_names()
    {
        Handed(Mail(from: Mailbox, isSent: true, headers: [])).IsOwn.ShouldBeTrue();
        Handed(Mail(from: "OFFICE@Company.example", headers: [])).IsOwn.ShouldBeTrue("somebody moved it out of the folder of what was sent");
        Handed(Mail(from: "info@company.example", isSent: true, headers: [])).IsOwn.ShouldBeTrue("the mailbox has several addresses");
        Handed(Mail()).IsOwn.ShouldBeFalse();
    }

    [Fact]
    public void A_mail_that_came_from_outside_under_the_mailboxs_own_name_is_never_handed_on() =>
        Judge(Mail(from: Mailbox, headers: [Travelled])).ShouldBeNull();

    [Fact]
    public void Everything_the_mail_says_goes_with_it()
    {
        var mail = Handed(Mail(isJunk: true, files: [File("a.pdf", "application/pdf"), File("logo.png", "image/png", isInline: true)]));

        (mail.Id, mail.MessageId, mail.At, mail.FromName, mail.FromAddress, mail.IsJunk).ShouldBe(("id", "<id@mail.example>", At, "Sales", Supplier, true));
        mail.Recipients.ShouldBe([Mailbox]);
        mail.Text.ShouldBe("Please find our offer.");
        mail.Attachments.Select(file => (file.Name, file.ContentType, file.IsInline)).ShouldBe([("a.pdf", "application/pdf", false), ("logo.png", "image/png", true)]);
        mail.ToString().ShouldNotContain("supplier", Case.Insensitive, "what a mail says never reaches a log");
    }

    // --- mail nobody wrote ---

    [Theory]
    [InlineData("Auto-Submitted", "auto-replied")]
    [InlineData("auto-submitted", "auto-generated")]
    [InlineData("X-Autoreply", "yes")]
    [InlineData("Precedence", "auto_reply")]
    [InlineData("Content-Type", "multipart/report; report-type=disposition-notification; boundary=x")]
    public void The_head_of_a_mail_says_that_nobody_wrote_it(string name, string value) => Handed(Mail(headers: [Travelled, new MailHeader(name, value)])).IsAutomatic.ShouldBeTrue();

    [Theory]
    [InlineData("Automatic reply: Enquiry [Ref 10482]")]
    [InlineData("Out of Office: Enquiry [Ref 10482]")]
    [InlineData("Automatische Antwort: Enquiry [Ref 10482]")]
    [InlineData("Read: Enquiry [Ref 10482]")]
    [InlineData("Delivery delayed: Enquiry [Ref 10482]")]
    public void Its_subject_can_say_so_too(string subject)
    {
        var mail = Handed(Mail(subject));
        mail.IsAutomatic.ShouldBeTrue();
        mail.IsDeliveryFailure.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Auto-Submitted", "no")]
    [InlineData("X-Auto-Response-Suppress", "All")]
    [InlineData("Precedence", "bulk")]
    [InlineData("Content-Type", "multipart/mixed; boundary=x")]
    public void What_people_write_is_not_taken_for_automatic(string name, string value) => Handed(Mail(headers: [Travelled, new MailHeader(name, value)])).IsAutomatic.ShouldBeFalse();

    [Fact]
    public void Writing_about_being_out_of_the_office_is_not_an_automatic_reply() => Handed(Mail("RE: [Ref 10482] I was out of office yesterday")).IsAutomatic.ShouldBeFalse();

    // --- mail that did not arrive ---

    [Theory]
    [InlineData("X-MS-Exchange-Message-Is-Ndr", "", Supplier)]
    [InlineData("X-Failed-Recipients", "nobody@supplier.example", Supplier)]
    [InlineData("Content-Type", "multipart/report; report-type=delivery-status; boundary=x", Supplier)]
    public void The_head_of_a_notice_says_that_a_mail_did_not_arrive(string name, string value, string from)
    {
        var mail = Handed(Mail("Undeliverable: Enquiry [Ref 10482]", from: from, headers: [Travelled, new MailHeader(name, value)]));
        mail.IsDeliveryFailure.ShouldBeTrue();
        mail.IsAutomatic.ShouldBeFalse("it is one or the other");
    }

    [Theory]
    [InlineData("Undeliverable: Enquiry [Ref 10482]", "postmaster@company.example")]
    [InlineData("Undelivered Mail Returned to Sender [Ref 10482]", "MAILER-DAEMON@mx.supplier.example")]
    [InlineData("Mail delivery failed: returning message to sender [Ref 10482]", "Mailer-Daemon@supplier.example")]
    [InlineData("Undeliverable: Enquiry [Ref 10482]", "MicrosoftExchange329e71ec88ae4615bbc36ab6ce41109e@company.example")]
    [InlineData("Delivery Status Notification (Failure) [Ref 10482]", null)]
    public void So_does_its_subject_when_it_comes_from_a_mail_system(string subject, string? from) => Handed(Mail(subject, from: from)).IsDeliveryFailure.ShouldBeTrue();

    [Fact]
    public void A_person_who_writes_that_something_was_not_delivered_reports_no_failure_of_a_mail()
    {
        var mail = Handed(Mail("The goods were not delivered [Ref 10482]"));
        mail.IsDeliveryFailure.ShouldBeFalse();
        mail.IsAutomatic.ShouldBeFalse();
    }

    [Fact]
    public void A_mail_server_that_is_still_trying_reports_no_failure_yet()
    {
        var mail = Handed(Mail("Delivery Status Notification (Delay) [Ref 10482]", from: "postmaster@company.example", headers: [new MailHeader("Content-Type", "multipart/report; report-type=delivery-status")]));
        mail.IsDeliveryFailure.ShouldBeFalse();
        mail.IsAutomatic.ShouldBeTrue();
    }

    [Fact]
    public void The_notice_about_a_mail_that_has_nothing_to_do_with_an_RFQ_leaves_no_trace() =>
        Judge(Mail("Undeliverable: Reset your password", "Your message to somebody@company.example couldn't be delivered.", from: "postmaster@company.example")).ShouldBeNull();

    [Fact]
    public void What_the_mailbox_sent_itself_is_neither_automatic_nor_a_failure()
    {
        var mail = Handed(Mail("Automatic reply: [Ref 10482]", from: Mailbox, isSent: true, headers: []));
        (mail.IsAutomatic, mail.IsDeliveryFailure, mail.SenderCheckFailed).ShouldBe((false, false, false));
    }

    // --- whether it is from whom it says ---

    [Theory]
    [InlineData("spf=fail; dkim=none; dmarc=fail action=none header.from=supplier.example;compauth=fail reason=001", true)]
    [InlineData("spf=pass; dkim=pass; dmarc=pass action=none; compauth=pass reason=100", false)]
    [InlineData("spf=none; dkim=none; dmarc=none; compauth=softpass reason=201", false)]
    [InlineData("spf=softfail; dkim=fail; dmarc=bestguesspass; compauth=pass", false)]
    public void The_mail_services_own_check_of_the_sender_is_handed_on(string result, bool failed) =>
        Handed(Mail(headers: [Travelled, new MailHeader("Authentication-Results", result)])).SenderCheckFailed.ShouldBe(failed);
}
