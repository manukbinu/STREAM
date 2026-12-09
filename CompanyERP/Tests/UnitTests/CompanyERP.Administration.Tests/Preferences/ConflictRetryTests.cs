using CompanyERP.Administration.Application.Preferences;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Tests.Preferences;

/// <summary>A write that meets a concurrent change starts over, a bounded number of times, and only for the two kinds of collision there are.</summary>
public sealed class ConflictRetryTests
{
    private sealed class Counter
    {
        public int Attempts { get; set; }

        public int Restarts { get; set; }
    }

    private static Task RunAsync(Counter counter, Func<int, Exception?> failure) =>
        ConflictRetry.RunAsync(
            () =>
            {
                counter.Attempts++;
                return failure(counter.Attempts) is { } exception ? Task.FromException(exception) : Task.CompletedTask;
            },
            () => counter.Restarts++);

    [Fact]
    public async Task A_write_that_meets_nothing_runs_once()
    {
        var counter = new Counter();

        await RunAsync(counter, _ => null);

        counter.Attempts.ShouldBe(1);
        counter.Restarts.ShouldBe(0);
    }

    [Fact]
    public async Task A_lost_race_for_the_same_row_starts_over_from_what_is_there()
    {
        var counter = new Counter();

        await RunAsync(counter, attempt => attempt < 3 ? new ConcurrencyConflictException("someone else changed it") : null);

        counter.Attempts.ShouldBe(3);
        counter.Restarts.ShouldBe(2, "what the failed attempt had tracked is thrown away before each new one");
    }

    [Fact]
    public async Task A_refused_insert_of_the_same_row_starts_over_too()
    {
        var counter = new Counter();

        await RunAsync(counter, attempt => attempt == 1 ? new DbUpdateException("the row exists now") : null);

        counter.Attempts.ShouldBe(2);
        counter.Restarts.ShouldBe(1);
    }

    [Fact]
    public async Task A_conflict_that_never_ends_is_given_up_on_after_the_limit_and_comes_out_as_the_conflict_it_is()
    {
        var counter = new Counter();

        await Should.ThrowAsync<ConcurrencyConflictException>(() => RunAsync(counter, _ => new ConcurrencyConflictException("again")));

        counter.Attempts.ShouldBe(ConflictRetry.Attempts);
        counter.Restarts.ShouldBe(ConflictRetry.Attempts - 1, "no starting over after the last attempt: there is nothing left to try");
    }

    [Fact]
    public async Task A_fault_that_does_not_end_comes_out_as_it_is_after_the_limit()
    {
        var counter = new Counter();

        await Should.ThrowAsync<DbUpdateException>(() => RunAsync(counter, _ => new DbUpdateException("the database is unhappy")));

        counter.Attempts.ShouldBe(ConflictRetry.Attempts);
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(TimeoutException))]
    public async Task Anything_else_is_not_a_collision_and_is_not_tried_again(Type type)
    {
        var counter = new Counter();

        await Should.ThrowAsync(() => RunAsync(counter, _ => (Exception)Activator.CreateInstance(type)!), type);

        counter.Attempts.ShouldBe(1);
        counter.Restarts.ShouldBe(0);
    }

    [Fact]
    public void There_are_more_attempts_than_windows_a_person_is_likely_to_have_open()
    {
        ConflictRetry.Attempts.ShouldBeGreaterThanOrEqualTo(4);
    }
}
