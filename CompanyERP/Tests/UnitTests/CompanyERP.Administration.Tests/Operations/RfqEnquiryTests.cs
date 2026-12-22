using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>What one supplier is asked for an RFQ, and what becomes of the mail (docs/adr/0049, 0066): what was sent stays what it was, whatever happens to it afterwards.</summary>
public sealed class RfqEnquiryTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);
    private static readonly StatusChange Ada = new(Morning, 42, "Ada Lovelace");
    private static readonly Func<RfqEnquiry, bool> HasLeft = RfqEnquiry.HasLeft.Compile();

    private static RfqEnquiry NewOne() =>
        RfqEnquiry.Create(Rfq.Create("RFQ-26-00012", new RfqProfile(7, null, new DateOnly(2026, 11, 27), "Pumps", null, null, "USD", null, null, null, null), "Ada Lovelace"), 3);

    private static RfqEnquiry Sent()
    {
        var enquiry = NewOne();
        enquiry.BeginSend().IsSuccess.ShouldBeTrue();
        enquiry.MarkSent(Ada, "Request for quotation RFQ-26-00012", "Please quote.");
        return enquiry;
    }

    private static RfqEnquiry Returned()
    {
        var enquiry = Sent();
        enquiry.MarkUndelivered(Morning.AddMinutes(5)).ShouldBeTrue();
        return enquiry;
    }

    [Fact]
    public void What_was_not_sent_can_be_changed_and_what_was_refused_too()
    {
        var enquiry = NewOne();
        enquiry.SetText("Another subject", "Another message").IsSuccess.ShouldBeTrue();
        enquiry.BeginSend();
        enquiry.SetText("Too late", null).Error!.Code.ShouldBe("rfq_enquiry.locked");

        enquiry.MarkFailed("Refused.");

        (enquiry.IsLocked, enquiry.LastError, enquiry.Attempts).ShouldBe((false, "Refused.", 1));
        enquiry.SetText("A better subject", null).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void One_that_came_back_is_sent_again_as_another_mail_with_the_same_words()
    {
        var enquiry = Returned();
        var id = enquiry.RequestId;
        (enquiry.IsDone, enquiry.IsLocked, enquiry.LastError).ShouldBe((false, true, EnquiryTexts.CameBack));

        enquiry.BeginSend().IsSuccess.ShouldBeTrue();
        enquiry.RequestId.ShouldNotBe(id);
        enquiry.MarkSent(Ada, enquiry.Subject!, enquiry.Body!);
        enquiry.IsDone.ShouldBeTrue();
        enquiry.BeginSend().Error!.Code.ShouldBe("rfq_enquiry.already_sent");

        // The notice about the first is read again, and says nothing about the second.
        enquiry.MarkUndelivered(Morning.AddMinutes(5)).ShouldBeFalse();
        enquiry.IsDone.ShouldBeTrue();
    }

    [Fact]
    public void When_sending_again_fails_it_stays_what_the_supplier_was_asked()
    {
        var enquiry = Returned();
        enquiry.BeginSend();
        var id = enquiry.RequestId;
        enquiry.MarkFailed("Refused.");

        (enquiry.Status, enquiry.IsLocked, enquiry.IsDone).ShouldBe((RfqEnquiryStatus.Failed, true, false));
        enquiry.SetText("Other words", "Other words").Error!.Code.ShouldBe("rfq_enquiry.locked");
        enquiry.BeginSend().IsSuccess.ShouldBeTrue();
        enquiry.RequestId.ShouldBe(id, "it is the same second mail that is tried again");
    }

    /// <summary>One is asked of an enquiry in hand, the other of the database: they must say the same whatever has happened.</summary>
    [Fact]
    public void Whether_it_has_left_is_the_same_question_in_the_database()
    {
        var onItsWay = NewOne();
        onItsWay.BeginSend();
        var refused = NewOne();
        refused.BeginSend();
        refused.MarkFailed("Refused.");
        var again = Returned();
        again.BeginSend();
        var refusedAgain = Returned();
        refusedAgain.BeginSend();
        refusedAgain.MarkFailed("Refused.");

        foreach (var (enquiry, left) in new[] { (NewOne(), false), (onItsWay, true), (refused, false), (Sent(), true), (Returned(), true), (again, true), (refusedAgain, true) })
        {
            (enquiry.IsLocked, HasLeft(enquiry)).ShouldBe((left, left));
        }
    }
}
