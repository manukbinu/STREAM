using System.Reflection;
using CompanyERP.Audit.Application.Querying;
using CompanyERP.Audit.Domain.Activity;

namespace CompanyERP.Audit.Tests;

/// <summary>
/// The conditions of a request, applied to a list in memory: which entries a filter lets through, and which side of a cursor each entry is on. (What cannot run in memory,
/// the case-blind search the database does with its own functions, is tested against the real database in the integration tests.)
/// </summary>
public sealed class ActivityQueriesTests
{
    private static readonly ConstructorInfo Constructor = typeof(ActivityLog).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!;

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static ActivityLog Entry(
        long id,
        DateTimeOffset? at = null,
        long? user = null,
        long? company = null,
        long? branch = null,
        long? period = null,
        string type = "Update",
        string? module = null,
        string? section = null,
        string? entity = null,
        string? record = null,
        string source = "identity")
    {
        var log = (ActivityLog)Constructor.Invoke(null);
        void Set(string name, object? value) => typeof(ActivityLog).GetProperty(name)!.SetValue(log, value);
        typeof(CompanyERP.SharedKernel.Entities.Entity).GetProperty("Id")!.SetValue(log, id);
        Set(nameof(ActivityLog.ActivityDateTime), at ?? T0);
        Set(nameof(ActivityLog.UserId), user);
        Set(nameof(ActivityLog.CompanyId), company);
        Set(nameof(ActivityLog.BranchId), branch);
        Set(nameof(ActivityLog.FinancialPeriodId), period);
        Set(nameof(ActivityLog.ActivityType), type);
        Set(nameof(ActivityLog.ModuleName), module);
        Set(nameof(ActivityLog.SectionName), section);
        Set(nameof(ActivityLog.EntityName), entity);
        Set(nameof(ActivityLog.RecordId), record);
        Set(nameof(ActivityLog.SourceService), source);
        return log;
    }

    private static ActivityFilter Filter(
        long? user = null, long? company = null, long? branch = null, long? period = null, string? module = null, string? section = null, string[]? types = null,
        string? entity = null, string? record = null, string? source = null, DateTimeOffset? from = null, DateTimeOffset? until = null, bool untilInclusive = false) =>
        new(user, company, branch, period, module, section, types ?? [], entity, record, source, from, until, untilInclusive, SearchPattern: null);

    private static readonly ActivityLog[] Log =
    [
        Entry(1, user: 10, company: 100, branch: 1000, period: 7, type: "Create", module: "Administration", section: "Basic", entity: "Company", record: "100", source: "administration"),
        Entry(2, user: 10, company: 100, branch: 1001, type: "Update", module: "Administration", section: "Basic", entity: "Branch", record: "1001", source: "administration"),
        Entry(3, user: 11, company: 200, type: "Delete", module: "Settings", section: "Appearance", entity: "UserPreference", record: "5"),
        Entry(4, user: 11, type: "Login", module: "Authentication", entity: "UserSession", record: "9"),
        Entry(5, user: 12, type: "FailedLogin", module: "Authentication", entity: "User", record: null),
    ];

    private static long[] Ids(ActivityFilter filter) => [.. Log.AsQueryable().Matching(filter).Select(entry => entry.Id).Order()];

    [Fact]
    public void An_empty_filter_lets_every_entry_through()
    {
        Ids(Filter()).ShouldBe([1, 2, 3, 4, 5]);
    }

    [Fact]
    public void Each_part_of_the_filter_narrows_the_list_by_what_it_names()
    {
        Ids(Filter(user: 10)).ShouldBe([1, 2]);
        Ids(Filter(company: 100)).ShouldBe([1, 2]);
        Ids(Filter(branch: 1001)).ShouldBe([2]);
        Ids(Filter(period: 7)).ShouldBe([1]);
        Ids(Filter(module: "Authentication")).ShouldBe([4, 5]);
        Ids(Filter(section: "Basic")).ShouldBe([1, 2]);
        Ids(Filter(types: ["Create", "Delete"])).ShouldBe([1, 3]);
        Ids(Filter(entity: "Branch")).ShouldBe([2]);
        Ids(Filter(record: "5")).ShouldBe([3]);
        Ids(Filter(source: "administration")).ShouldBe([1, 2]);
    }

    [Fact]
    public void The_parts_given_together_must_all_hold_and_what_matches_nothing_gives_nothing()
    {
        Ids(Filter(user: 10, module: "Administration", types: ["Update"])).ShouldBe([2]);
        Ids(Filter(user: 11, company: 100)).ShouldBeEmpty();
        Ids(Filter(types: ["Nonexistent"])).ShouldBeEmpty();
    }

    [Fact]
    public void The_text_of_a_name_is_compared_exactly_as_the_log_lists_it()
    {
        Ids(Filter(module: "administration")).ShouldBeEmpty("the screen offers the values the log holds, spelt as they are");
    }

    [Fact]
    public void The_start_of_a_range_is_included_and_its_end_is_excluded_for_a_day_and_included_for_an_instant()
    {
        var log = new[]
        {
            Entry(1, at: T0.AddHours(-1)),
            Entry(2, at: T0),
            Entry(3, at: T0.AddHours(1)),
            Entry(4, at: T0.AddHours(2)),
        };

        long[] Through(ActivityFilter filter) => [.. log.AsQueryable().Matching(filter).Select(entry => entry.Id).Order()];

        Through(Filter(from: T0)).ShouldBe([2, 3, 4]);
        Through(Filter(until: T0.AddHours(1), untilInclusive: false)).ShouldBe([1, 2]);
        Through(Filter(until: T0.AddHours(1), untilInclusive: true)).ShouldBe([1, 2, 3]);
        Through(Filter(from: T0, until: T0.AddHours(1), untilInclusive: true)).ShouldBe([2, 3]);
        Through(Filter(from: T0.AddHours(1), until: T0.AddHours(1), untilInclusive: true)).ShouldBe([3]);
    }

    // ---- Which side of a cursor ---------------------------------------------------------------------------------------------

    private static readonly ActivityLog[] Ties =
    [
        Entry(1, T0.AddMinutes(1)),
        Entry(2, T0.AddMinutes(2)),
        Entry(3, T0.AddMinutes(2)),
        Entry(4, T0.AddMinutes(2)),
        Entry(5, T0.AddMinutes(3)),
    ];

    private static long[] Older(ActivityCursor cursor) => [.. Ties.AsQueryable().OlderThan(cursor).NewestFirst().Select(entry => entry.Id)];

    private static long[] Newer(ActivityCursor cursor) => [.. Ties.AsQueryable().NewerThan(cursor).OldestFirst().Select(entry => entry.Id)];

    [Fact]
    public void Older_than_a_cursor_is_earlier_or_at_the_same_moment_with_a_lower_id_newest_first()
    {
        Older(new ActivityCursor(T0.AddMinutes(2), 3)).ShouldBe([2, 1]);
        Older(new ActivityCursor(T0.AddMinutes(2), 4)).ShouldBe([3, 2, 1]);
        Older(new ActivityCursor(T0.AddMinutes(2), 2)).ShouldBe([1]);
        Older(new ActivityCursor(T0.AddMinutes(3), 5)).ShouldBe([4, 3, 2, 1]);
        Older(new ActivityCursor(T0.AddMinutes(1), 1)).ShouldBeEmpty("nothing is older than the oldest");
    }

    [Fact]
    public void Newer_than_a_cursor_is_later_or_at_the_same_moment_with_a_higher_id_oldest_first()
    {
        Newer(new ActivityCursor(T0.AddMinutes(2), 3)).ShouldBe([4, 5]);
        Newer(new ActivityCursor(T0.AddMinutes(2), 2)).ShouldBe([3, 4, 5]);
        Newer(new ActivityCursor(T0.AddMinutes(1), 1)).ShouldBe([2, 3, 4, 5]);
        Newer(new ActivityCursor(T0.AddMinutes(3), 5)).ShouldBeEmpty("nothing is newer than the newest");
    }

    [Fact]
    public void Reading_on_from_every_entry_visits_each_other_entry_exactly_once_in_both_directions()
    {
        foreach (var entry in Ties)
        {
            var cursor = new ActivityCursor(entry.ActivityDateTime, entry.Id);

            Older(cursor).Concat(Newer(cursor)).Order().ShouldBe(Ties.Where(other => other.Id != entry.Id).Select(other => other.Id).Order(), $"around entry {entry.Id}");
        }
    }

    [Fact]
    public void Newest_first_is_by_time_and_then_by_id_and_oldest_first_is_its_exact_opposite()
    {
        Ties.AsQueryable().NewestFirst().Select(entry => entry.Id).ToArray().ShouldBe([5, 4, 3, 2, 1]);
        Ties.AsQueryable().OldestFirst().Select(entry => entry.Id).ToArray().ShouldBe([1, 2, 3, 4, 5]);
    }
}
