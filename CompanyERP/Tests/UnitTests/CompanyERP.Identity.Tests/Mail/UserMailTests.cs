using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Application.Mail;
using CompanyERP.Identity.Domain.Mail;

namespace CompanyERP.Identity.Tests.Mail;

/// <summary>A person's own mail (docs/adr/0048): the proof of the address, the memory that keeps a send from happening twice, and what is said when a mail server refuses.</summary>
public sealed class UserMailTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static UserMailAccount Account(string address = "sales@company.example") =>
        UserMailAccount.Create(7, new UserMailSettings(address, "Sales", Username: null, ProtectedPassword: null));

    private static string Hash(UserMailAccount account, string code) => RefreshTokenSecret.Hash(UserMailAccount.CodeBinding(account.UserId, account.Address, code));

    [Fact]
    public void A_new_account_is_not_proved_and_has_no_code()
    {
        var account = Account();

        account.IsConfirmed.ShouldBeFalse();
        account.CodeHash.ShouldBeNull();
        account.MayAskForCode(Now).ShouldBeTrue();
    }

    [Fact]
    public void The_right_code_proves_the_address_once_and_is_then_used_up()
    {
        var account = Account();
        account.IssueCode(Hash(account, "123456"), Now);

        account.CheckCode(Hash(account, "123456"), Now.AddMinutes(1)).ShouldBe(MailCodeCheck.Confirmed);

        account.IsConfirmed.ShouldBeTrue();
        account.ConfirmedAt.ShouldBe(Now.AddMinutes(1));
        account.CodeHash.ShouldBeNull();
        account.CheckCode(Hash(account, "123456"), Now.AddMinutes(2)).ShouldBe(MailCodeCheck.NoCode);
    }

    [Fact]
    public void A_code_runs_out_after_fifteen_minutes()
    {
        var account = Account();
        account.IssueCode(Hash(account, "123456"), Now);

        account.CheckCode(Hash(account, "123456"), Now + UserMailAccount.CodeLifetime).ShouldBe(MailCodeCheck.Expired);

        account.IsConfirmed.ShouldBeFalse();
        account.CodeHash.ShouldBeNull("an expired code is gone, so it cannot be tried again");
    }

    [Fact]
    public void A_code_works_up_to_the_last_minute()
    {
        var account = Account();
        account.IssueCode(Hash(account, "123456"), Now);

        account.CheckCode(Hash(account, "123456"), Now + UserMailAccount.CodeLifetime - TimeSpan.FromSeconds(1)).ShouldBe(MailCodeCheck.Confirmed);
    }

    [Fact]
    public void Five_wrong_tries_use_the_code_up_even_if_the_next_one_is_right()
    {
        var account = Account();
        account.IssueCode(Hash(account, "123456"), Now);

        for (var attempt = 1; attempt < UserMailAccount.MaxCodeAttempts; attempt++)
        {
            account.CheckCode(Hash(account, "000000"), Now).ShouldBe(MailCodeCheck.Wrong);
        }

        account.CheckCode(Hash(account, "000000"), Now).ShouldBe(MailCodeCheck.TooManyAttempts);
        account.CheckCode(Hash(account, "123456"), Now).ShouldBe(MailCodeCheck.NoCode);
        account.IsConfirmed.ShouldBeFalse();
    }

    [Fact]
    public void A_new_code_replaces_the_one_before_it_and_starts_the_count_again()
    {
        var account = Account();
        account.IssueCode(Hash(account, "111111"), Now);
        account.CheckCode(Hash(account, "000000"), Now).ShouldBe(MailCodeCheck.Wrong);

        account.IssueCode(Hash(account, "222222"), Now.AddMinutes(2));

        account.CodeAttempts.ShouldBe(0);
        account.CheckCode(Hash(account, "111111"), Now.AddMinutes(3)).ShouldBe(MailCodeCheck.Wrong, "the old code is no longer the code");
        account.CheckCode(Hash(account, "222222"), Now.AddMinutes(3)).ShouldBe(MailCodeCheck.Confirmed);
    }

    [Fact]
    public void A_code_cannot_be_asked_for_twice_within_a_minute()
    {
        var account = Account();
        account.IssueCode(Hash(account, "123456"), Now);

        account.MayAskForCode(Now.AddSeconds(59)).ShouldBeFalse();
        account.MayAskForCode(Now.AddSeconds(60)).ShouldBeTrue();
    }

    [Fact]
    public void A_different_address_is_not_the_one_that_was_proved_and_takes_the_waiting_code_with_it()
    {
        var account = Account();
        account.IssueCode(Hash(account, "123456"), Now);
        account.CheckCode(Hash(account, "123456"), Now).ShouldBe(MailCodeCheck.Confirmed);
        account.IssueCode(Hash(account, "654321"), Now.AddMinutes(5));

        account.Apply(new UserMailSettings("other@company.example", "Sales", null, null));

        account.IsConfirmed.ShouldBeFalse();
        account.CodeHash.ShouldBeNull();
    }

    [Fact]
    public void The_same_address_in_other_letters_is_still_the_same_address()
    {
        var account = Account("Sales@Company.Example");
        account.IssueCode(Hash(account, "123456"), Now);
        account.CheckCode(Hash(account, "123456"), Now).ShouldBe(MailCodeCheck.Confirmed);

        account.Apply(new UserMailSettings("sales@company.example", "A new name", null, null));

        account.IsConfirmed.ShouldBeTrue("only a different address ends the proof");
    }

    [Fact]
    public void A_code_is_tied_to_the_person_and_to_the_address_it_was_sent_to()
    {
        UserMailAccount.CodeBinding(7, "a@x.example", "123456").ShouldNotBe(UserMailAccount.CodeBinding(8, "a@x.example", "123456"));
        UserMailAccount.CodeBinding(7, "a@x.example", "123456").ShouldNotBe(UserMailAccount.CodeBinding(7, "b@x.example", "123456"));
        UserMailAccount.CodeBinding(7, "A@X.example", "123456").ShouldBe(UserMailAccount.CodeBinding(7, "a@x.example", "123456"), "the case of an address makes no difference");
    }

    [Fact]
    public void A_send_that_is_on_its_way_is_not_started_again_until_it_must_have_been_lost()
    {
        var dispatch = MailDispatch.Start(7, "enquiry-1", Now);

        dispatch.IsInProgress(Now.AddMinutes(1)).ShouldBeTrue();
        dispatch.IsInProgress(Now + MailDispatch.StaleAfter).ShouldBeTrue();
        dispatch.IsInProgress(Now + MailDispatch.StaleAfter + TimeSpan.FromSeconds(1)).ShouldBeFalse("it has been on its way too long: the server that was sending it is gone");
    }

    [Fact]
    public void A_send_that_was_accepted_stays_accepted_and_one_that_failed_may_be_tried_again()
    {
        var accepted = MailDispatch.Start(7, "enquiry-1", Now);
        accepted.MarkSent(Now.AddSeconds(2));
        accepted.IsSent.ShouldBeTrue();
        accepted.IsInProgress(Now.AddSeconds(3)).ShouldBeFalse();

        var failed = MailDispatch.Start(7, "enquiry-2", Now);
        failed.MarkFailed("550 user unknown", Now.AddSeconds(2));
        failed.IsSent.ShouldBeFalse();
        failed.IsInProgress(Now.AddSeconds(3)).ShouldBeFalse();
        failed.Restart(Now.AddMinutes(1));
        failed.Attempts.ShouldBe(2);
        failed.Status.ShouldBe(MailDispatchStatuses.Sending);
        failed.FailureReason.ShouldBeNull();
    }

    [Fact]
    public void The_reason_a_send_failed_is_kept_short()
    {
        var failed = MailDispatch.Start(7, "enquiry-1", Now);

        failed.MarkFailed(new string('x', 1_000), Now);

        failed.FailureReason!.Length.ShouldBe(MailDispatch.MaxReason);
    }

    [Theory]
    [InlineData("550 5.1.1 <buyer@supplier.example> user unknown", "550 5.1.1 (address) user unknown")]
    [InlineData("Mailbox buyer@supplier.example and cc@other.example refused", "Mailbox (address) and (address) refused")]
    [InlineData("The mail service did not answer in time.", "The mail service did not answer in time.")]
    public void The_words_of_a_mail_server_are_shown_without_any_address(string said, string shown)
    {
        MailText.WithoutAddresses(said).ShouldBe(shown);
    }
}
