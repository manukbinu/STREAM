using System.Threading.Channels;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What has the organization's mailbox read without anybody asking (docs/adr/0066): a round every two minutes for as long as the service runs, whatever becomes of one of them, and none at all where this
/// installation is not the one that reads it. What a round does is in <see cref="SupplierRepliesTests"/>.
/// </summary>
public sealed class SupplierReplyWorkerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static SupplierReplyWorker Worker(TimeProvider clock, ISupplierReplyReader? reader, SupplierReplyOptions options)
    {
        var services = new ServiceCollection();
        if (reader is not null)
        {
            services.AddSingleton(reader);
        }

        return new SupplierReplyWorker(services.BuildServiceProvider(), Options.Create(options), clock, NullLogger<SupplierReplyWorker>.Instance);
    }

    [Fact]
    public async Task A_round_is_done_every_two_minutes_and_one_that_breaks_does_not_stop_the_next()
    {
        var clock = new Clock();
        var reader = new Rounds(breaks: 1);
        using var worker = Worker(clock, reader, new SupplierReplyOptions());

        await worker.StartAsync(Ct);
        await clock.Waiting.WaitAsync(Patience, Ct);
        reader.Done.ShouldBe(0, "the services start together: the one that signs in to the mailbox may still be on its way");
        clock.Advance(TimeSpan.FromSeconds(119));
        reader.Done.ShouldBe(0);

        clock.Advance(TimeSpan.FromSeconds(1));
        (await reader.NextAsync()).ShouldBe(1, "this one breaks");
        clock.Advance(TimeSpan.FromSeconds(120));
        (await reader.NextAsync()).ShouldBe(2);
        clock.Advance(TimeSpan.FromSeconds(120));
        (await reader.NextAsync()).ShouldBe(3);

        // It ends with the service, and does nothing after that.
        await worker.StopAsync(Ct);
        worker.ExecuteTask.ShouldNotBeNull().IsCompletedSuccessfully.ShouldBeTrue();
        clock.Advance(TimeSpan.FromMinutes(10));
        reader.Done.ShouldBe(3);
    }

    [Fact]
    public async Task Where_another_installation_reads_the_mailbox_nothing_is_done_and_nothing_is_asked_for()
    {
        var clock = new Clock();
        using var worker = Worker(clock, reader: null, new SupplierReplyOptions { Enabled = false });

        await worker.StartAsync(Ct);
        await worker.ExecuteTask.ShouldNotBeNull().WaitAsync(Patience, Ct);
        clock.Waiting.IsCompleted.ShouldBeFalse("it does not even wait");
    }

    /// <summary>A clock that is moved by hand and says when somebody has begun to wait by it.</summary>
    private sealed class Clock : FakeTimeProvider
    {
        private readonly TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Waiting => waiting.Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            waiting.TrySetResult();
            return timer;
        }
    }

    /// <summary>A reader that only counts its rounds; the first few of them break.</summary>
    private sealed class Rounds(int breaks) : ISupplierReplyReader
    {
        private readonly Channel<int> rounds = Channel.CreateUnbounded<int>();
        private int done;

        public int Done => Volatile.Read(ref done);

        public Task<ReplyRound> ReadAsync(CancellationToken cancellationToken)
        {
            var number = Interlocked.Increment(ref done);
            rounds.Writer.TryWrite(number);
            return number <= breaks ? throw new InvalidOperationException("The round broke.") : Task.FromResult(ReplyRound.Read);
        }

        public Task<ReplyRound> ReadNowAsync(TimeSpan wait, CancellationToken cancellationToken) => throw new NotSupportedException();

        public async Task<int> NextAsync() => await rounds.Reader.ReadAsync(Ct).AsTask().WaitAsync(Patience, Ct);
    }
}
