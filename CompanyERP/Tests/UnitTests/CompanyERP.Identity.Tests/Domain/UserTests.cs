using CompanyERP.Identity.Domain.Users;

namespace CompanyERP.Identity.Tests.Domain;

public sealed class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);

    private static User Ada(string? hash = "hash") => User.Create("Ada", "Ada Lovelace", "Ada@Example.com", hash);

    [Fact]
    public void Names_and_addresses_are_compared_in_one_normal_form()
    {
        var user = Ada();

        user.NormalizedUsername.ShouldBe("ADA");
        user.NormalizedEmail.ShouldBe("ADA@EXAMPLE.COM");
        User.Normalize("  ada ").ShouldBe(user.NormalizedUsername);
    }

    [Fact]
    public void An_account_may_sign_in_only_when_active_with_a_password_and_not_the_system_identity()
    {
        Ada().CanSignIn.ShouldBeTrue();
        Ada(hash: null).CanSignIn.ShouldBeFalse("no password set");
        User.CreateSystem().CanSignIn.ShouldBeFalse();

        var deactivated = Ada();
        deactivated.Deactivate().IsSuccess.ShouldBeTrue();
        deactivated.CanSignIn.ShouldBeFalse();
    }

    [Fact]
    public void The_system_identity_cannot_be_activated_or_deactivated()
    {
        var system = User.CreateSystem();

        system.Activate().IsFailure.ShouldBeTrue();
        system.Deactivate().Error.Code.ShouldBe("user.system_immutable");
    }

    [Fact]
    public void Five_wrong_passwords_lock_the_account_and_the_count_starts_again()
    {
        var user = Ada();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            user.RegisterFailedLogin(Now, 5, Lockout).ShouldBeFalse();
            user.IsLockedOut(Now).ShouldBeFalse();
        }

        user.RegisterFailedLogin(Now, 5, Lockout).ShouldBeTrue("the fifth failure locks");
        user.IsLockedOut(Now).ShouldBeTrue();
        user.FailedLoginCount.ShouldBe(0);
    }

    [Fact]
    public void A_lockout_ends_by_itself()
    {
        var user = Ada();
        for (var i = 0; i < 5; i++)
        {
            user.RegisterFailedLogin(Now, 5, Lockout);
        }

        user.IsLockedOut(Now.AddMinutes(14).AddSeconds(59)).ShouldBeTrue();
        user.IsLockedOut(Now.AddMinutes(15)).ShouldBeFalse();
    }

    [Fact]
    public void A_successful_sign_in_clears_the_count_and_notes_the_time()
    {
        var user = Ada();
        user.RegisterFailedLogin(Now, 5, Lockout);
        user.RegisterFailedLogin(Now, 5, Lockout);

        user.RegisterSuccessfulLogin(Now);

        user.FailedLoginCount.ShouldBe(0);
        user.LastLoginAt.ShouldBe(Now);
    }

    [Fact]
    public void Setting_a_password_ends_a_lockout_and_can_require_a_change()
    {
        var user = Ada();
        for (var i = 0; i < 5; i++)
        {
            user.RegisterFailedLogin(Now, 5, Lockout);
        }

        user.SetPassword("new-hash", mustChange: true);

        user.IsLockedOut(Now).ShouldBeFalse();
        user.MustChangePassword.ShouldBeTrue();
        user.PasswordHash.ShouldBe("new-hash");

        user.SetPassword("chosen-by-the-person", mustChange: false);
        user.MustChangePassword.ShouldBeFalse();
    }

    [Fact]
    public void A_blank_email_is_no_email()
    {
        User.Create("grace", "Grace", "  ", "hash").Email.ShouldBeNull();
        var user = Ada();
        user.ChangeEmail("");
        user.NormalizedEmail.ShouldBeNull();
    }
}

public sealed class SessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_session_is_active_until_revoked_or_past_its_absolute_end()
    {
        var session = UserSession.Start(1, persistent: false, "127.0.0.1", "agent", Now, TimeSpan.FromHours(24));

        session.IsActive(Now).ShouldBeTrue();
        session.IsActive(Now.AddHours(24)).ShouldBeFalse();

        session.Revoke(Now.AddHours(1), SessionRevocationReasons.Logout);
        session.IsActive(Now.AddHours(2)).ShouldBeFalse();
    }

    [Fact]
    public void Revoking_twice_keeps_the_first_reason()
    {
        var session = UserSession.Start(1, false, null, null, Now, TimeSpan.FromHours(1));

        session.Revoke(Now, SessionRevocationReasons.TokenReuse);
        session.Revoke(Now.AddMinutes(5), SessionRevocationReasons.Logout);

        session.RevokedReason.ShouldBe(SessionRevocationReasons.TokenReuse);
        session.RevokedAt.ShouldBe(Now);
    }

    [Fact]
    public void Overlong_client_details_are_cut_rather_than_rejected()
    {
        var session = UserSession.Start(1, false, new string('1', 200), new string('a', 2_000), Now, TimeSpan.FromHours(1));

        session.IpAddress!.Length.ShouldBe(64);
        session.UserAgent!.Length.ShouldBe(512);
    }
}

public sealed class RefreshTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_token_is_spent_once_and_expires()
    {
        var token = RefreshToken.Issue(1, new string('a', 64), parentId: null, Now.AddHours(8));

        token.UsedAt.ShouldBeNull();
        token.IsExpired(Now.AddHours(8).AddTicks(-1)).ShouldBeFalse();
        token.IsExpired(Now.AddHours(8)).ShouldBeTrue();

        token.MarkUsed(Now);
        token.UsedAt.ShouldBe(Now);
    }

    [Fact]
    public void Revoking_keeps_the_first_time()
    {
        var token = RefreshToken.Issue(1, new string('a', 64), null, Now.AddHours(8));

        token.Revoke(Now);
        token.Revoke(Now.AddMinutes(1));

        token.RevokedAt.ShouldBe(Now);
    }
}
