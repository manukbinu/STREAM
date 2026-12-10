using CompanyERP.Audit.Application.Querying;
using Microsoft.Extensions.Time.Testing;

namespace CompanyERP.Audit.Tests;

public sealed class ActivityMetaCacheTests
{
    private static ActivityMeta Meta(string module) => new(["Login"], [module], [], [], ["identity"]);

    [Fact]
    public async Task What_was_loaded_is_kept_for_a_minute_and_then_loaded_again()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
        using var cache = new ActivityMetaCache(clock);
        var loads = 0;
        Task<ActivityMeta> Load(CancellationToken _) => Task.FromResult(Meta($"load {++loads}"));

        (await cache.GetAsync(Load, TestContext.Current.CancellationToken)).Modules.ShouldBe(["load 1"]);

        clock.Advance(TimeSpan.FromSeconds(59));
        (await cache.GetAsync(Load, TestContext.Current.CancellationToken)).Modules.ShouldBe(["load 1"]);
        loads.ShouldBe(1);

        clock.Advance(TimeSpan.FromSeconds(1));
        (await cache.GetAsync(Load, TestContext.Current.CancellationToken)).Modules.ShouldBe(["load 2"]);
        loads.ShouldBe(2);
    }

    [Fact]
    public async Task Many_people_asking_at_once_cause_one_load()
    {
        using var cache = new ActivityMetaCache(new FakeTimeProvider());
        var loads = 0;
        var release = new TaskCompletionSource();

        async Task<ActivityMeta> Slow(CancellationToken _)
        {
            Interlocked.Increment(ref loads);
            await release.Task;
            return Meta("slow");
        }

        var asking = Enumerable.Range(0, 20).Select(_ => cache.GetAsync(Slow, TestContext.Current.CancellationToken)).ToArray();
        release.SetResult();
        var answers = await Task.WhenAll(asking);

        loads.ShouldBe(1);
        answers.ShouldAllBe(answer => answer.Modules.SequenceEqual(new[] { "slow" }));
    }

    [Fact]
    public async Task A_load_that_fails_is_not_remembered()
    {
        using var cache = new ActivityMetaCache(new FakeTimeProvider());
        var attempts = 0;

        Task<ActivityMeta> Flaky(CancellationToken _) =>
            ++attempts == 1 ? throw new InvalidOperationException("the database was away") : Task.FromResult(Meta("ok"));

        await Should.ThrowAsync<InvalidOperationException>(() => cache.GetAsync(Flaky, TestContext.Current.CancellationToken));
        (await cache.GetAsync(Flaky, TestContext.Current.CancellationToken)).Modules.ShouldBe(["ok"]);
    }
}
