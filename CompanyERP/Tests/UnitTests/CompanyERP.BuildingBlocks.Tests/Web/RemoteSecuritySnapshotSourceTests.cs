using System.Net;
using System.Net.Http.Json;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Security;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace CompanyERP.BuildingBlocks.Tests.Web;

/// <summary>
/// How a service other than Identity decides what a user may do: the snapshot cache, the change feed that empties it and the point at which
/// it stops believing what it holds. These are the rules that make a change reach every service within seconds and make an outage refuse
/// requests instead of guessing, so each is pinned here with a clock and a gate the test controls.
/// </summary>
public sealed class RemoteSecuritySnapshotSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A stand-in for Identity: counts the questions it is asked and answers them as the test says.</summary>
    private sealed class FakeIdentity : HttpMessageHandler, IHttpClientFactory
    {
        private int _snapshotCalls;

        public FakeIdentity()
        {
            Options = new IdentityClientOptions { SnapshotTtl = TimeSpan.FromMinutes(5), FailClosedAfter = TimeSpan.FromMinutes(3) };
            Source = new RemoteSecuritySnapshotSource(this, Microsoft.Extensions.Options.Options.Create(Options), Time, NullLogger<RemoteSecuritySnapshotSource>.Instance);
        }

        public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));

        public IdentityClientOptions Options { get; }

        public RemoteSecuritySnapshotSource Source { get; }

        public int SnapshotCalls => Volatile.Read(ref _snapshotCalls);

        /// <summary>When set, a snapshot request waits here before it is answered.</summary>
        public TaskCompletionSource? Gate { get; set; }

        /// <summary>The answer to the nth snapshot request (1-based) for a user. Default: an active user whose snapshot version is n.</summary>
        public Func<int, long, HttpResponseMessage> Answer { get; set; } = (call, userId) => Ok(Snapshot(userId, version: call));

        /// <summary>The paths and queries the change feed was asked for, in order.</summary>
        public List<string> FeedRequests { get; } = [];

        public Queue<AuthzChanges> FeedAnswers { get; } = new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("http://identity.test") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;

            if (uri.AbsolutePath.StartsWith(InternalRoutes.SecurityChanges, StringComparison.Ordinal))
            {
                FeedRequests.Add(uri.PathAndQuery);
                return FeedAnswers.TryDequeue(out var changes)
                    ? JsonResponse(changes)
                    : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            var call = Interlocked.Increment(ref _snapshotCalls);
            var userId = long.Parse(uri.AbsolutePath[(uri.AbsolutePath.LastIndexOf('/') + 1)..], System.Globalization.CultureInfo.InvariantCulture);

            if (Gate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }

            return Answer(call, userId);
        }

        public static SecuritySnapshot Snapshot(long userId, long version = 1, bool active = true) =>
            new(userId, $"user{userId}", $"User {userId}", active, MustChangePassword: false, version, [], []);

        public static HttpResponseMessage Ok(SecuritySnapshot snapshot) => JsonResponse(snapshot);

        private static HttpResponseMessage JsonResponse<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

        /// <summary>The first answer of the change feed: the baseline, from which the source starts to believe what it holds.</summary>
        public void HearTheFeed(long cursor = 100, bool everyone = false, params long[] userIds) => Source.Apply(new AuthzChanges(cursor, everyone, userIds));
    }

    private static async Task<bool> UntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(10, Ct);
        }

        return condition();
    }

    // --- trust ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Nothing_is_believed_until_the_change_feed_has_been_heard_and_Identity_is_not_even_asked()
    {
        var identity = new FakeIdentity();

        identity.Source.IsTrusted.ShouldBeFalse();
        await Should.ThrowAsync<SecurityUnavailableException>(async () => await identity.Source.GetAsync(1, Ct));
        identity.SnapshotCalls.ShouldBe(0);

        identity.HearTheFeed();

        identity.Source.IsTrusted.ShouldBeTrue();
        (await identity.Source.GetAsync(1, Ct))!.UserId.ShouldBe(1);
    }

    [Fact]
    public async Task After_too_long_without_the_feed_requests_are_refused_and_everything_held_is_thrown_away()
    {
        var identity = new FakeIdentity();
        identity.HearTheFeed();
        _ = await identity.Source.GetAsync(1, Ct);
        _ = await identity.Source.GetAsync(2, Ct);
        identity.Source.CachedCount.ShouldBe(2);

        identity.Time.Advance(identity.Options.FailClosedAfter - TimeSpan.FromSeconds(1));
        identity.Source.IsTrusted.ShouldBeTrue("a silence shorter than the limit changes nothing");
        (await identity.Source.GetAsync(1, Ct)).ShouldNotBeNull();

        identity.Time.Advance(TimeSpan.FromSeconds(2));
        identity.Source.IsTrusted.ShouldBeFalse();
        await Should.ThrowAsync<SecurityUnavailableException>(async () => await identity.Source.GetAsync(1, Ct));

        // The feed returns. Changes may have been missed during the silence, so nothing held from before it can be believed.
        identity.HearTheFeed(cursor: 500);

        identity.Source.IsTrusted.ShouldBeTrue();
        identity.Source.CachedCount.ShouldBe(0);
        var callsBefore = identity.SnapshotCalls;
        _ = await identity.Source.GetAsync(1, Ct);
        identity.SnapshotCalls.ShouldBe(callsBefore + 1, "asked again, not served from before the silence");
    }

    [Fact]
    public async Task The_health_check_reports_whether_the_feed_is_being_followed()
    {
        var identity = new FakeIdentity();
        var check = new SecurityHealthCheck(identity.Source);

        (await check.CheckHealthAsync(new HealthCheckContext(), Ct)).Status.ShouldBe(HealthStatus.Unhealthy);

        identity.HearTheFeed();
        (await check.CheckHealthAsync(new HealthCheckContext(), Ct)).Status.ShouldBe(HealthStatus.Healthy);

        identity.Time.Advance(identity.Options.FailClosedAfter + TimeSpan.FromSeconds(1));
        (await check.CheckHealthAsync(new HealthCheckContext(), Ct)).Status.ShouldBe(HealthStatus.Unhealthy);
    }

    // --- the cache ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_snapshot_is_fetched_once_and_then_served_from_memory_until_its_time_runs_out()
    {
        var identity = new FakeIdentity();
        identity.HearTheFeed();

        _ = await identity.Source.GetAsync(1, Ct);
        _ = await identity.Source.GetAsync(1, Ct);
        identity.SnapshotCalls.ShouldBe(1);

        // Keep the feed alive while the snapshot ages, as a healthy service would.
        for (var minute = 0; minute < 5; minute++)
        {
            identity.Time.Advance(TimeSpan.FromMinutes(1));
            identity.HearTheFeed(cursor: 101 + minute);
        }

        var refetched = await identity.Source.GetAsync(1, Ct);

        identity.SnapshotCalls.ShouldBe(2, "the time limit is a safety net: even a user nobody reported a change for is asked about again");
        refetched!.Version.ShouldBe(2);
    }

    [Fact]
    public async Task A_change_for_some_users_drops_those_users_only()
    {
        var identity = new FakeIdentity();
        identity.HearTheFeed();
        _ = await identity.Source.GetAsync(1, Ct);
        _ = await identity.Source.GetAsync(2, Ct);
        _ = await identity.Source.GetAsync(3, Ct);

        identity.HearTheFeed(cursor: 101, everyone: false, 1, 3);

        identity.Source.CachedCount.ShouldBe(1);
        var callsBefore = identity.SnapshotCalls;
        _ = await identity.Source.GetAsync(2, Ct);
        identity.SnapshotCalls.ShouldBe(callsBefore, "user 2 did not change");
        _ = await identity.Source.GetAsync(1, Ct);
        identity.SnapshotCalls.ShouldBe(callsBefore + 1);
    }

    [Fact]
    public async Task A_change_for_everyone_drops_everything()
    {
        var identity = new FakeIdentity();
        identity.HearTheFeed();
        _ = await identity.Source.GetAsync(1, Ct);
        _ = await identity.Source.GetAsync(2, Ct);

        identity.HearTheFeed(cursor: 101, everyone: true);

        identity.Source.CachedCount.ShouldBe(0);
    }

    [Fact]
    public async Task An_unknown_user_is_an_absent_snapshot_not_an_error()
    {
        var identity = new FakeIdentity { Answer = (_, _) => new HttpResponseMessage(HttpStatusCode.NotFound) };
        identity.HearTheFeed();

        (await identity.Source.GetAsync(99, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Whatever_goes_wrong_asking_Identity_is_unavailable_never_a_guess()
    {
        var identity = new FakeIdentity { Answer = (_, _) => new HttpResponseMessage(HttpStatusCode.InternalServerError) };
        identity.HearTheFeed();
        await Should.ThrowAsync<SecurityUnavailableException>(async () => await identity.Source.GetAsync(1, Ct));

        identity.Answer = (_, _) => throw new HttpRequestException("connection refused");
        await Should.ThrowAsync<SecurityUnavailableException>(async () => await identity.Source.GetAsync(1, Ct));

        identity.Answer = (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json") };
        await Should.ThrowAsync<SecurityUnavailableException>(async () => await identity.Source.GetAsync(1, Ct));

        identity.Source.CachedCount.ShouldBe(0, "a failure is never remembered");
    }

    // --- races --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Requests_for_the_same_user_at_the_same_time_share_one_fetch()
    {
        var identity = new FakeIdentity { Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        identity.HearTheFeed();

        var first = identity.Source.GetAsync(1, Ct).AsTask();
        var second = identity.Source.GetAsync(1, Ct).AsTask();
        var third = identity.Source.GetAsync(2, Ct).AsTask();
        (await UntilAsync(() => identity.SnapshotCalls == 2)).ShouldBeTrue();

        identity.Gate.SetResult();
        await Task.WhenAll(first, second, third);

        identity.SnapshotCalls.ShouldBe(2, "one question for user 1, one for user 2");
        (await first)!.Version.ShouldBe((await second)!.Version);
    }

    [Fact]
    public async Task A_snapshot_fetched_while_a_change_was_announced_is_used_by_those_waiting_but_not_kept()
    {
        var identity = new FakeIdentity { Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        identity.HearTheFeed();

        var waiting = identity.Source.GetAsync(1, Ct).AsTask();
        (await UntilAsync(() => identity.SnapshotCalls == 1)).ShouldBeTrue();

        identity.HearTheFeed(cursor: 101, everyone: false, 1); // the change is announced while the answer is on its way
        identity.Gate.SetResult();

        (await waiting)!.UserId.ShouldBe(1);
        identity.Source.CachedCount.ShouldBe(0, "the answer may describe the state before the change, so it is not kept");
    }

    [Fact]
    public async Task A_request_that_arrives_after_a_change_does_not_join_a_fetch_that_began_before_it()
    {
        var identity = new FakeIdentity { Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        identity.HearTheFeed();

        var before = identity.Source.GetAsync(1, Ct).AsTask();
        (await UntilAsync(() => identity.SnapshotCalls == 1)).ShouldBeTrue();

        identity.HearTheFeed(cursor: 101, everyone: false, 1);

        var after = identity.Source.GetAsync(1, Ct).AsTask();
        (await UntilAsync(() => identity.SnapshotCalls == 2)).ShouldBeTrue("the later request asks Identity itself");

        identity.Gate.SetResult();
        await Task.WhenAll(before, after);

        (await before)!.Version.ShouldBe(1);
        (await after)!.Version.ShouldBe(2);

        // The older fetch finishing last must not have removed the newer one's entry or its cached answer.
        var calls = identity.SnapshotCalls;
        (await identity.Source.GetAsync(1, Ct))!.Version.ShouldBe(2);
        identity.SnapshotCalls.ShouldBe(calls, "the newer answer is the one that was kept");
    }

    [Fact]
    public async Task One_request_giving_up_does_not_cancel_the_fetch_the_others_are_waiting_for()
    {
        var identity = new FakeIdentity { Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        identity.HearTheFeed();
        using var impatient = new CancellationTokenSource();

        var gaveUp = identity.Source.GetAsync(1, impatient.Token).AsTask();
        var patient = identity.Source.GetAsync(1, Ct).AsTask();
        (await UntilAsync(() => identity.SnapshotCalls == 1)).ShouldBeTrue();

        await impatient.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(async () => await gaveUp);

        identity.Gate.SetResult();
        (await patient)!.UserId.ShouldBe(1);
        identity.SnapshotCalls.ShouldBe(1);
    }

    // --- the poller -----------------------------------------------------------------------------------------------------------------

    private static SecurityChangePoller PollerFor(FakeIdentity identity) =>
        new(identity, identity.Source, Microsoft.Extensions.Options.Options.Create(identity.Options), identity.Time, NullLogger<SecurityChangePoller>.Instance);

    [Fact]
    public async Task The_poller_starts_without_a_cursor_then_asks_from_where_it_got_to_and_applies_each_answer()
    {
        var identity = new FakeIdentity();
        var poller = PollerFor(identity);
        identity.FeedAnswers.Enqueue(new AuthzChanges(100, Everyone: false, []));
        identity.FeedAnswers.Enqueue(new AuthzChanges(150, Everyone: false, [7]));

        _ = await identity.Source.GetAsync(7, Ct).AsTask().ContinueWith(_ => 0, TaskScheduler.Default); // refused: nothing heard yet
        await poller.PollOnceAsync(Ct);
        _ = await identity.Source.GetAsync(7, Ct);
        identity.Source.CachedCount.ShouldBe(1);

        await poller.PollOnceAsync(Ct);

        identity.FeedRequests.ShouldBe([InternalRoutes.SecurityChanges, $"{InternalRoutes.SecurityChanges}?after=100"]);
        identity.Source.Cursor.ShouldBe(150);
        identity.Source.CachedCount.ShouldBe(0, "user 7 changed");
    }

    [Fact]
    public async Task A_feed_that_does_not_answer_is_an_error_so_the_silence_is_noticed()
    {
        var identity = new FakeIdentity();
        var poller = PollerFor(identity);

        await Should.ThrowAsync<HttpRequestException>(async () => await poller.PollOnceAsync(Ct));
        identity.Source.IsTrusted.ShouldBeFalse();
    }
}
