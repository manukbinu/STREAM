using System.Diagnostics;
using CompanyERP.Contracts.Mail;

namespace CompanyERP.BuildingBlocks.Tests.Contracts;

/// <summary>
/// The reference that ties a reply to what was sent (docs/adr/0066, 0071): it is written and found here alone, in mails that anybody can write, so finding it also has to be quick whatever is in them.
/// </summary>
public sealed class MailReferencesTests
{
    // ---- writing -----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void It_ends_the_subject_and_names_the_revision_when_there_is_one()
    {
        MailReferences.Append("Request for quotation RFQ-26-00012", 10482, 0).ShouldBe("Request for quotation RFQ-26-00012 [Ref 10482]");
        MailReferences.Append("Revised request", 10482, 2).ShouldBe("Revised request [Ref 10482-2]");
        MailReferences.Append("  ", 10482, 0).ShouldBe("[Ref 10482]");
        MailReferences.Write(long.MaxValue, 99).Length.ShouldBeLessThan(MailReferences.MaxLength);
    }

    [Fact]
    public void A_subject_carries_one_reference_whatever_was_in_it() =>
        MailReferences.Append("Request [Ref 1] for quotation  [ref: 2-3]", 10482, 1).ShouldBe("Request for quotation [Ref 10482-1]");

    // ---- finding -----------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("[Ref 10482]", 10482, 0)]
    [InlineData("[Ref 10482-1]", 10482, 1)]
    [InlineData("RE: Enquiry [REF 10482 - 12] now", 10482, 12)]
    [InlineData("[ Ref. : 10482 ]", 10482, 0)]
    [InlineData("[Ref:10482]", 10482, 0)]
    [InlineData("[Ref.10482]", 10482, 0)]
    [InlineData("[Ref\n10482]", 10482, 0)] // A mail program broke the line there.
    [InlineData("[Ref\u00A010482]", 10482, 0)]
    public void It_is_found_as_mail_programs_and_people_leave_it(string text, long id, int revision) =>
        MailReferences.Find(text).ShouldBe([new MailReference(id, revision)]);

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Ref 10482")]
    [InlineData("[Ref 0]")]
    [InlineData("[Ref]")]
    [InlineData("[Ref 12345678901234567890]")]
    [InlineData("[Ref 10482-123]")]
    [InlineData("[Preference 10482]")]
    [InlineData("[Ref : : 10482]")]
    public void Anything_else_is_none(string? text) => MailReferences.Find(text).ShouldBeEmpty();

    [Fact]
    public void Each_is_named_once_in_the_order_they_stand() =>
        MailReferences.Find("[Ref 7-1] [Ref 5] [Ref 7-1] [Ref 7]").ShouldBe([new MailReference(7, 1), new MailReference(5, 0), new MailReference(7, 0)]);

    [Theory]
    [InlineData("Offer for RFQ-26-00012", "RFQ-26-00012")]
    [InlineData("your rfq 26 00012, as asked", "RFQ-26-00012")]
    [InlineData("RFQ\u201326\u201300012", "RFQ-26-00012")]
    [InlineData("RFQ-26-000123", "RFQ-26-000123")]
    [InlineData("RFQ_26_00012.pdf", "RFQ-26-00012")]
    public void A_number_of_an_RFQ_is_found_whole(string text, string number) => MailReferences.FindRfqNumbers(text).ShouldBe([number]);

    [Theory]
    [InlineData("RFQ-26-12")]
    [InlineData("XRFQ-26-00012")]
    [InlineData("26-00012")]
    [InlineData("RFQ-2026-00012")]
    [InlineData("RFQ-26-0001234567")]
    public void What_is_not_one_is_not_found(string text) => MailReferences.FindRfqNumbers(text).ShouldBeEmpty();

    [Theory]
    [InlineData("Our order for PRP-26-00007", "PRP-26-00007")]
    [InlineData("your proposal prp 26 00007, as agreed", "PRP-26-00007")]
    [InlineData("PRP\u201326\u201300007", "PRP-26-00007")]
    [InlineData("PRP-26-000071", "PRP-26-000071")]
    public void So_is_the_number_of_a_proposal(string text, string number)
    {
        MailReferences.FindProposalNumbers(text).ShouldBe([number]);
        MailReferences.FindRfqNumbers(text).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("PRP-26-7")]
    [InlineData("XPRP-26-00007")]
    [InlineData("PRP-2026-00007")]
    [InlineData("RFQ-26-00007")]
    [InlineData(null)]
    public void What_is_not_the_number_of_a_proposal_is_not_found(string? text) => MailReferences.FindProposalNumbers(text).ShouldBeEmpty();

    // ---- in mails that somebody wrote to be a nuisance ---------------------------------------------------------------------------------------

    public static TheoryData<string> Nuisances => new()
    {
        "[Ref" + new string(' ', 200_000),
        "[Ref 1" + new string(' ', 200_000),
        "[" + new string(' ', 200_000) + "Ref",
        string.Concat(Enumerable.Repeat("[Ref ", 40_000)),
        string.Concat(Enumerable.Repeat("[ ", 100_000)),
        string.Concat(Enumerable.Repeat("[Ref 1 - ", 22_000)),
        string.Concat(Enumerable.Repeat("RFQ-26-", 28_000)),
        string.Concat(Enumerable.Repeat("PRP-26-", 28_000)),
        string.Concat(Enumerable.Range(1, 16_000).Select(number => $"[Ref {number}] ")),
        string.Concat(Enumerable.Range(10_000, 15_000).Select(number => $"RFQ-26-{number} ")),
        string.Concat(Enumerable.Range(10_000, 15_000).Select(number => $"PRP-26-{number} ")),
    };

    [Theory]
    [MemberData(nameof(Nuisances))]
    public void It_takes_no_longer_than_the_text_is_long(string text)
    {
        var started = Stopwatch.GetTimestamp();

        MailReferences.Find(text);
        MailReferences.FindRfqNumbers(text);
        MailReferences.FindProposalNumbers(text);

        // Each would take minutes, or run into the limit of the expression, if a part of the text were gone over again and again.
        Stopwatch.GetElapsedTime(started).ShouldBeLessThan(TimeSpan.FromMilliseconds(900));
    }
}
