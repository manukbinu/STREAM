using CompanyERP.Contracts.Activity;

namespace CompanyERP.Audit.Tests;

public sealed class SourceStatusRulesTests
{
    private static readonly TimeSpan Recent = TimeSpan.FromSeconds(20);

    [Fact]
    public void A_source_that_reports_regularly_with_nothing_wrong_is_not_behind()
    {
        SourceStatusRules.IsBehind(parked: 0, oldestPendingSeconds: 0, hasEvents: true, silentFor: Recent).ShouldBeFalse();
        SourceStatusRules.IsBehind(parked: 0, oldestPendingSeconds: 12, hasEvents: true, silentFor: Recent).ShouldBeFalse("a few seconds of backlog is a working queue");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(250)]
    public void A_parked_event_means_behind_however_little_else_there_is(int parked)
    {
        SourceStatusRules.IsBehind(parked, 0, hasEvents: true, Recent).ShouldBeTrue();
        SourceStatusRules.IsBehind(parked, 0, hasEvents: false, silentFor: null).ShouldBeTrue();
    }

    [Theory]
    [InlineData(299, false)]
    [InlineData(300, false)]
    [InlineData(301, true)]
    [InlineData(3_600, true)]
    public void An_event_that_has_waited_more_than_five_minutes_means_behind(long oldestSeconds, bool behind)
    {
        SourceStatusRules.IsBehind(0, oldestSeconds, hasEvents: true, Recent).ShouldBe(behind);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(180, false)]
    [InlineData(181, true)]
    [InlineData(7_200, true)]
    public void A_source_with_events_in_the_log_that_goes_quiet_for_more_than_three_minutes_is_behind(int silentSeconds, bool behind)
    {
        SourceStatusRules.IsBehind(0, 0, hasEvents: true, TimeSpan.FromSeconds(silentSeconds)).ShouldBe(behind);
    }

    [Fact]
    public void Silence_is_only_held_against_a_source_that_has_events_and_has_reported_before()
    {
        SourceStatusRules.IsBehind(0, 0, hasEvents: false, TimeSpan.FromHours(5)).ShouldBeFalse("a source that never produced anything is not late");
        SourceStatusRules.IsBehind(0, 0, hasEvents: true, silentFor: null).ShouldBeFalse("a source that never reported has nothing to be late against");
    }

    [Fact]
    public void The_limits_are_the_ones_the_plan_states()
    {
        SourceStatusRules.BehindOldestPendingSeconds.ShouldBe(300);
        SourceStatusRules.SilenceLimit.ShouldBe(TimeSpan.FromMinutes(3));
        SourceStatusRules.ReportInterval.ShouldBe(TimeSpan.FromSeconds(30));
    }
}
