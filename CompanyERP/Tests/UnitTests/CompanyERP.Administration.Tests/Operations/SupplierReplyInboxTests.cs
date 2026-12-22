using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>Where the reading of the suppliers' mailbox stands (docs/adr/0066): from when it reads, who reads, what is wrong and when people are told of it.</summary>
public sealed class SupplierReplyInboxTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void It_starts_from_now_and_starts_afresh_when_the_organization_changes_its_mailbox()
    {
        var inbox = SupplierReplyInbox.Create();

        inbox.StartReading("buying@company.test", Now).ShouldBe(Now);
        inbox.Advance(Now.AddHours(1), Now.AddHours(2));
        inbox.StartReading("Buying@Company.test", Now.AddHours(2)).ShouldBe(Now.AddHours(1));

        inbox.StartReading("sales@company.test", Now.AddHours(3)).ShouldBe(Now.AddHours(3));
        inbox.Address.ShouldBe("sales@company.test");
    }

    [Fact]
    public void What_has_been_read_is_never_turned_back()
    {
        var inbox = SupplierReplyInbox.Create();
        inbox.StartReading("buying@company.test", Now);

        inbox.Advance(Now.AddMinutes(-10), Now.AddMinutes(1));

        inbox.ReadUpTo.ShouldBe(Now);
    }

    [Fact]
    public void A_mail_that_carries_a_time_to_come_does_not_make_the_reading_pass_over_what_comes_until_then()
    {
        var inbox = SupplierReplyInbox.Create();
        inbox.StartReading("buying@company.test", Now);

        inbox.Advance(Now.AddYears(5), Now.AddMinutes(2));

        inbox.ReadUpTo.ShouldBe(Now.AddMinutes(2));
        inbox.StartReading("buying@company.test", Now.AddMinutes(4)).ShouldBe(Now.AddMinutes(2));

        // Nor does a clock that was ahead once and has been put right.
        inbox.StartReading("buying@company.test", Now.AddHours(-1)).ShouldBe(Now.AddHours(-1));
        inbox.ReadUpTo.ShouldBe(Now.AddHours(-1));
    }

    [Fact]
    public void One_reads_at_a_time_and_a_reading_that_was_cut_off_lets_go_by_itself()
    {
        var inbox = SupplierReplyInbox.Create();
        inbox.CanBeClaimed(Now).ShouldBeTrue();

        inbox.Claim(Now.AddMinutes(5));
        inbox.CanBeClaimed(Now.AddMinutes(4)).ShouldBeFalse();
        inbox.CanBeClaimed(Now.AddMinutes(5)).ShouldBeTrue();

        inbox.Release();
        inbox.CanBeClaimed(Now).ShouldBeTrue();
    }

    [Fact]
    public void People_are_told_of_a_problem_once_when_it_has_lasted_and_again_only_of_a_new_one()
    {
        var hour = TimeSpan.FromHours(1);
        var inbox = SupplierReplyInbox.Create();

        inbox.Fail("mail_inbox.refused", "The mail service refused.", Now);
        inbox.ShouldTell(Now.AddMinutes(59), hour).ShouldBeFalse();
        // Another reason meanwhile: the mailbox has still not been read since the first.
        inbox.Fail("mail_inbox.unreachable", "It could not be reached.", Now.AddMinutes(30));
        (inbox.ProblemSince, inbox.ProblemCode).ShouldBe((Now, "mail_inbox.unreachable"));
        inbox.ShouldTell(Now.AddMinutes(60), hour).ShouldBeTrue();

        inbox.Told(Now.AddMinutes(60));
        inbox.ShouldTell(Now.AddHours(9), hour).ShouldBeFalse();

        inbox.Succeed(Now.AddHours(10));
        (inbox.ProblemCode, inbox.ProblemMessage, inbox.ProblemSince, inbox.LastReadAt).ShouldBe((null, null, null, Now.AddHours(10)));
        inbox.Fail("mail_inbox.refused", "The mail service refused.", Now.AddHours(11));
        inbox.ShouldTell(Now.AddHours(12), hour).ShouldBeTrue();
    }

    [Fact]
    public void A_mail_nobody_could_file_is_counted_once_though_it_is_read_again_and_counting_starts_afresh_when_somebody_has_looked()
    {
        var inbox = SupplierReplyInbox.Create();

        inbox.CountUnfiled("<one@mail>", Now).ShouldBeTrue();
        inbox.CountUnfiled("<one@mail>", Now).ShouldBeFalse();
        inbox.CountUnfiled("<two@mail>", Now.AddMinutes(1)).ShouldBeTrue();
        (inbox.UnfiledCount, inbox.LastUnfiledAt).ShouldBe((2, Now.AddMinutes(1)));

        inbox.ForgetUnfiled();
        inbox.CountUnfiled("<two@mail>", Now.AddMinutes(1)).ShouldBeFalse();
        inbox.UnfiledCount.ShouldBe(0);
    }

    [Fact]
    public void Two_mails_of_the_same_moment_and_one_that_is_older_than_the_last_all_count()
    {
        var inbox = SupplierReplyInbox.Create();

        inbox.CountUnfiled("<one@mail>", Now).ShouldBeTrue();
        inbox.CountUnfiled("<two@mail>", Now).ShouldBeTrue();
        // This one was tried for an hour before it was given up.
        inbox.CountUnfiled("<three@mail>", Now.AddMinutes(-65)).ShouldBeTrue();

        (inbox.UnfiledCount, inbox.LastUnfiledAt).ShouldBe((3, Now));
    }

    [Fact]
    public void What_was_counted_is_remembered_by_a_mark_that_says_nothing_and_only_the_last_of_it()
    {
        var inbox = SupplierReplyInbox.Create();

        for (var at = 0; at < SupplierReplyInbox.MaxCounted + 5; at++)
        {
            inbox.CountUnfiled($"<{at}@supplier.test>", Now.AddMinutes(at)).ShouldBeTrue();
        }

        inbox.CountedMails.Length.ShouldBe(SupplierReplyInbox.MaxCounted);
        inbox.CountedMails.ShouldBeUnique();
        inbox.CountedMails.ShouldAllBe(mark => mark.Length == 32 && mark.All(char.IsAsciiHexDigitLower));
        inbox.CountUnfiled($"<{SupplierReplyInbox.MaxCounted + 4}@supplier.test>", Now).ShouldBeFalse();
    }
}
