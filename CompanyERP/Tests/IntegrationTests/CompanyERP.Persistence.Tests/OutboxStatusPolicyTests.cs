using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Contracts.Activity;

namespace CompanyERP.Persistence.Tests;

/// <summary>When a service tells the Audit service how its outbox stands: pure rules, so no clock and no database are needed.</summary>
public sealed class OutboxStatusPolicyTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    private static OutboxStatusSample Sample(int pending = 0, int parked = 0, long oldest = 0) => new(pending, parked, oldest);

    [Fact]
    public void The_first_report_is_always_due()
    {
        OutboxStatusPolicy.IsDue(sinceLastAttempt: null, Interval, previous: null, Sample()).ShouldBeTrue();
        OutboxStatusPolicy.IsDue(sinceLastAttempt: TimeSpan.FromSeconds(1), Interval, previous: null, Sample()).ShouldBeTrue("nothing was ever said, so there is nothing to compare with");
    }

    [Theory]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(31, true)]
    [InlineData(3600, true)]
    public void With_nothing_changed_a_report_is_due_when_the_interval_is_over(int secondsSinceLast, bool due)
    {
        OutboxStatusPolicy.IsDue(TimeSpan.FromSeconds(secondsSinceLast), Interval, Sample(), Sample()).ShouldBe(due);
        OutboxStatusPolicy.IsDue(TimeSpan.FromSeconds(secondsSinceLast), Interval, Sample(3, 0, 4), Sample(3, 0, 9)).ShouldBe(due, "a backlog that is only a little older is not news");
    }

    [Fact]
    public void A_change_that_matters_is_reported_early_but_never_more_often_than_every_two_seconds()
    {
        var before = Sample();
        var after = Sample(parked: 1);

        OutboxStatusPolicy.IsDue(TimeSpan.FromSeconds(1.9), Interval, before, after).ShouldBeFalse("a flood of changes is one report");
        OutboxStatusPolicy.IsDue(TimeSpan.FromSeconds(2), Interval, before, after).ShouldBeTrue();
        OutboxStatusPolicy.IsDue(TimeSpan.FromSeconds(10), Interval, before, after).ShouldBeTrue();
    }

    [Fact]
    public void Something_parked_or_put_back_is_a_material_change_whatever_else_is_the_same()
    {
        OutboxStatusPolicy.IsMaterial(Sample(parked: 0), Sample(parked: 1)).ShouldBeTrue();
        OutboxStatusPolicy.IsMaterial(Sample(parked: 3), Sample(parked: 0)).ShouldBeTrue("they were put back in the queue");
        OutboxStatusPolicy.IsMaterial(Sample(parked: 3), Sample(parked: 4)).ShouldBeTrue();
        OutboxStatusPolicy.IsMaterial(Sample(parked: 3), Sample(parked: 3)).ShouldBeFalse();
    }

    [Fact]
    public void A_backlog_that_appears_or_goes_away_is_a_material_change()
    {
        OutboxStatusPolicy.IsMaterial(Sample(pending: 0), Sample(pending: 1)).ShouldBeTrue();
        OutboxStatusPolicy.IsMaterial(Sample(pending: 4, oldest: 3), Sample(pending: 0)).ShouldBeTrue("it drained");
    }

    [Fact]
    public void The_oldest_event_crossing_the_age_of_being_behind_is_a_material_change_in_either_direction()
    {
        var limit = SourceStatusRules.BehindOldestPendingSeconds;

        OutboxStatusPolicy.IsMaterial(Sample(5, 0, limit), Sample(5, 0, limit + 1)).ShouldBeTrue("it just became late");
        OutboxStatusPolicy.IsMaterial(Sample(5, 0, limit + 400), Sample(5, 0, 12)).ShouldBeTrue("it is no longer late");
        OutboxStatusPolicy.IsMaterial(Sample(5, 0, limit + 10), Sample(5, 0, limit + 400)).ShouldBeFalse("late and later is no news");
        OutboxStatusPolicy.IsMaterial(Sample(5, 0, 10), Sample(5, 0, 200)).ShouldBeFalse("older, but not yet late");
    }

    [Theory]
    [InlineData(10, 20, true)]     // doubled, and by ten
    [InlineData(100, 400, true)]
    [InlineData(400, 100, true)]   // quartered
    [InlineData(20, 10, true)]     // halved, and by ten
    [InlineData(10, 19, false)]    // not doubled
    [InlineData(2, 5, false)]      // more than doubled, but by less than ten: a trickle
    [InlineData(1000, 1100, false)]
    [InlineData(5, 5, false)]
    public void A_backlog_that_doubles_or_halves_is_material_but_a_trickle_is_not(int before, int after, bool material)
    {
        OutboxStatusPolicy.IsMaterial(Sample(before, 0, 5), Sample(after, 0, 5)).ShouldBe(material);
    }

    [Fact]
    public void The_policy_does_not_overflow_with_a_very_large_backlog()
    {
        OutboxStatusPolicy.IsMaterial(Sample(int.MaxValue - 1), Sample(int.MaxValue)).ShouldBeFalse();
        OutboxStatusPolicy.IsMaterial(Sample(1_500_000_000), Sample(int.MaxValue)).ShouldBeFalse();
    }
}
