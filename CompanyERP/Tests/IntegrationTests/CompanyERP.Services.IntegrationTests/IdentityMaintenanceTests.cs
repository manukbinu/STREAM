using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The housekeeping that deletes old sessions, spent refresh tokens and change-feed entries, run against the real database as Identity's own
/// least-privilege role, with a clock that has been moved a month ahead. It deletes whatever is older than its limits wherever it is, so these
/// tests run one at a time with the other platform tests.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class IdentityMaintenanceTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new(TimeProvider.System.GetUtcNow());
    private readonly ServiceFactory<IdentityApi> _identity;

    public IdentityMaintenanceTests() => _identity = new ServiceFactory<IdentityApi> { Time = _clock };

    public void Dispose()
    {
        _identity.Dispose();

        // Events stamped by a clock a month ahead would wait in the shared outbox for a day that does not come.
        OutboxResidue.ClearFutureDatedAsync().GetAwaiter().GetResult();
    }

    private AuthClient NewClient() => new(_identity.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false }));

    private IdentityMaintenanceService Maintenance() =>
        new(_identity.Services.GetRequiredService<IServiceScopeFactory>(), _clock, Microsoft.Extensions.Options.Options.Create(new MaintenanceOptions()), NullLogger<IdentityMaintenanceService>.Instance);

    [Fact]
    public async Task Old_sessions_spent_tokens_and_feed_entries_go_and_recent_ones_stay()
    {
        var user = await TestAccounts.CreateUserAsync(_identity.Services);

        // Day 0: a session that signed out, one that was simply abandoned, and a remembered one that is renewed over the weeks.
        var signedOut = NewClient();
        await signedOut.SignInAsync(user);
        (await signedOut.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
        var signedOutId = TokenForge.SessionIdOf(signedOut.AccessToken!);
        (await signedOut.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var abandoned = NewClient();
        await abandoned.SignInAsync(user);
        var abandonedId = TokenForge.SessionIdOf(abandoned.AccessToken!);

        var remembered = NewClient();
        await remembered.SignInAsync(user, rememberMe: true);
        var rememberedId = TokenForge.SessionIdOf(remembered.AccessToken!);
        (await remembered.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK); // token 1 spent on day 0

        _clock.Advance(TimeSpan.FromDays(3));
        (await remembered.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK); // token 2 spent on day 3

        _clock.Advance(TimeSpan.FromDays(29)); // day 32
        (await remembered.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK); // token 3 spent on day 32; token 4 is the live one

        // A change made today, which must outlive the housekeeping.
        var role = await TestAccounts.CreateRoleAsync(_identity.Services);
        await TestAccounts.SetRoleActiveAsync(_identity.Services, role, active: false);

        var now = _clock.GetUtcNow();
        var before = await ReadAsync(rememberedId, now);
        before.RememberedTokens.Count.ShouldBe(4);
        before.OldFeedEntries.ShouldBeGreaterThan(0);
        before.RecentFeedEntries.ShouldBeGreaterThan(0);

        await Maintenance().RunOnceAsync(Ct);

        var after = await ReadAsync(rememberedId, now);
        after.OldFeedEntries.ShouldBe(0, "a service is never away for a day, so older entries are of no use");
        after.RecentFeedEntries.ShouldBe(before.RecentFeedEntries, "today's changes are untouched");

        (await SessionCountAsync(signedOutId)).ShouldBe(0, "ended thirty-two days ago");
        (await SessionCountAsync(abandonedId)).ShouldBe(0, "expired thirty-one days ago, a day after it was made");
        (await SessionCountAsync(rememberedId)).ShouldBe(1, "still in use");

        after.RememberedTokens.Count.ShouldBe(2, "tokens spent on day 0 and day 3 are gone; the one spent just now and the live one remain");
        after.RememberedTokens.Count(token => token.UsedAt is null).ShouldBe(1);
        (await TokensOfAsync(signedOutId)).ShouldBe(0, "a session's tokens go with it");
        (await TokensOfAsync(abandonedId)).ShouldBe(0);

        // Nothing but the old rows was touched, and a second run finds nothing more to do.
        (await TestAccounts.ReadAsync(_identity.Services, db => db.Users.CountAsync(candidate => candidate.Id == user.Id, Ct))).ShouldBe(1);
        await Maintenance().RunOnceAsync(Ct);
        (await ReadAsync(rememberedId, now)).RememberedTokens.Count.ShouldBe(2);

        // And the person with the remembered session can still use it.
        (await remembered.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private sealed record Observed(
        List<(DateTimeOffset? UsedAt, long? ParentId)> RememberedTokens,
        int OldFeedEntries,
        int RecentFeedEntries);

    private Task<Observed> ReadAsync(long sessionId, DateTimeOffset now) => TestAccounts.ReadAsync(_identity.Services, async db =>
    {
        var tokens = await db.RefreshTokens.AsNoTracking().Where(token => token.SessionId == sessionId).Select(token => new { token.UsedAt, token.ParentId }).ToListAsync(Ct);
        var cutoff = now - TimeSpan.FromDays(1);

        return new Observed(
            [.. tokens.Select(token => (token.UsedAt, token.ParentId))],
            await db.AuthzChanges.AsNoTracking().CountAsync(change => change.CreatedAt < cutoff, Ct),
            await db.AuthzChanges.AsNoTracking().CountAsync(change => change.CreatedAt >= cutoff, Ct));
    });

    private Task<int> SessionCountAsync(long sessionId) =>
        TestAccounts.ReadAsync(_identity.Services, db => db.UserSessions.AsNoTracking().CountAsync(session => session.Id == sessionId, Ct));

    private Task<int> TokensOfAsync(long sessionId) =>
        TestAccounts.ReadAsync(_identity.Services, db => db.RefreshTokens.AsNoTracking().CountAsync(token => token.SessionId == sessionId, Ct));
}
