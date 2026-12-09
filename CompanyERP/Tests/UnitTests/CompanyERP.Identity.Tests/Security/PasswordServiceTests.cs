using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Infrastructure.Security;

namespace CompanyERP.Identity.Tests.Security;

public sealed class PasswordServiceTests
{
    private static PasswordService Service(int iterations = 1_000) => new(new AuthSettings { PasswordHashIterations = iterations });

    [Fact]
    public void A_hash_is_not_the_password_and_is_different_every_time()
    {
        var service = Service();

        var first = service.Hash("correct horse battery staple");
        var second = service.Hash("correct horse battery staple");

        first.ShouldNotContain("correct horse");
        first.ShouldNotBe(second, "each password gets its own random salt");
    }

    [Fact]
    public void The_right_password_verifies_and_a_wrong_one_does_not()
    {
        var service = Service();
        var hash = service.Hash("correct horse battery staple");

        service.Verify(hash, "correct horse battery staple").ShouldBe(PasswordCheck.Verified);
        service.Verify(hash, "correct horse battery stapl").ShouldBe(PasswordCheck.Failed);
        service.Verify(hash, string.Empty).ShouldBe(PasswordCheck.Failed);
    }

    [Fact]
    public void A_corrupt_hash_fails_instead_of_throwing()
    {
        Service().Verify("not a hash at all", "anything").ShouldBe(PasswordCheck.Failed);
    }

    [Fact]
    public void A_hash_made_with_fewer_iterations_is_upgraded_after_a_successful_check()
    {
        var oldHash = Service(iterations: 1_000).Hash("correct horse battery staple");
        var stronger = Service(iterations: 5_000);

        stronger.Verify(oldHash, "correct horse battery staple").ShouldBe(PasswordCheck.VerifiedRehashNeeded);
        stronger.Verify(oldHash, "wrong").ShouldBe(PasswordCheck.Failed);

        var upgraded = stronger.Hash("correct horse battery staple");
        stronger.Verify(upgraded, "correct horse battery staple").ShouldBe(PasswordCheck.Verified);
    }

    [Fact]
    public void Checking_a_name_that_does_not_exist_costs_about_as_much_as_a_real_check()
    {
        var service = Service(iterations: 20_000);
        var hash = service.Hash("secret value");
        service.SimulateVerification("warm up"); // the decoy hash is made once, on first use

        var real = Time(() => service.Verify(hash, "wrong guess"));
        var decoy = Time(() => service.SimulateVerification("wrong guess"));

        // Same work, so the same order of magnitude: the answer's speed must not tell an attacker whether a name exists.
        decoy.TotalMilliseconds.ShouldBeGreaterThan(real.TotalMilliseconds / 4);
        decoy.TotalMilliseconds.ShouldBeLessThan(real.TotalMilliseconds * 4);
    }

    private static TimeSpan Time(Action action)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 5; i++)
        {
            action();
        }

        return watch.Elapsed;
    }
}

public sealed class PasswordRulesTests
{
    private static readonly AuthSettings Settings = new();

    [Theory]
    [InlineData("a-long-enough-password")]
    [InlineData("0123456789")]
    public void An_acceptable_password_has_no_problems(string password) =>
        PasswordRules.Problems(password, "ada", Settings).ShouldBeEmpty();

    [Fact]
    public void Too_short_is_explained_with_the_limit()
    {
        PasswordRules.Problems("short", "ada", Settings).ShouldHaveSingleItem().ShouldContain("10");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_password_asks_for_one(string password)
    {
        PasswordRules.Problems(password, "ada", Settings).ShouldHaveSingleItem();
    }

    [Fact]
    public void The_username_is_not_a_password_whatever_its_case()
    {
        PasswordRules.Problems("Administrator", "administrator", Settings).ShouldContain(p => p.Contains("username", StringComparison.Ordinal));
    }

    [Fact]
    public void A_very_long_password_is_refused_so_hashing_cannot_be_used_to_burn_time()
    {
        PasswordRules.Problems(new string('x', 129), "ada", Settings).ShouldContain(p => p.Contains("128", StringComparison.Ordinal));
    }
}

public sealed class RefreshTokenSecretTests
{
    [Fact]
    public void Tokens_are_long_random_and_url_safe()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => RefreshTokenSecret.Generate()).ToList();

        tokens.Distinct().Count().ShouldBe(50);
        tokens.ShouldAllBe(token => IsUrlSafe(token));
    }

    private static bool IsUrlSafe(string token) => token.Length == 43 && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    [Fact]
    public void The_stored_value_is_a_sha256_hex_digest_that_is_not_the_token()
    {
        var token = RefreshTokenSecret.Generate();
        var hash = RefreshTokenSecret.Hash(token);

        hash.Length.ShouldBe(64);
        hash.ShouldBe(hash.ToLowerInvariant());
        hash.ShouldNotContain(token);
        RefreshTokenSecret.Hash(token).ShouldBe(hash, "hashing is deterministic, which is what makes lookup possible");
        RefreshTokenSecret.Hash(token + "x").ShouldNotBe(hash);
    }
}
