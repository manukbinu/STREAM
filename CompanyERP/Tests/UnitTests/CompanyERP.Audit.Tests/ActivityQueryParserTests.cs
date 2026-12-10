using CompanyERP.Audit.Application.Querying;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Audit.Tests;

public sealed class ActivityQueryParserTests
{
    private static ParsedActivityQuery Parsed(ActivityQueryInput input) => ActivityQueryParser.Parse(input).Value;

    private static Error Refused(ActivityQueryInput input)
    {
        var result = ActivityQueryParser.Parse(input);
        result.IsFailure.ShouldBeTrue();
        return result.Error;
    }

    [Fact]
    public void With_nothing_asked_the_first_fifty_are_read_with_no_narrowing()
    {
        var parsed = Parsed(new ActivityQueryInput());

        parsed.Limit.ShouldBe(50);
        parsed.Before.ShouldBeNull();
        parsed.After.ShouldBeNull();

        var filter = parsed.Filter;
        filter.ActivityTypes.ShouldBeEmpty();
        new object?[] { filter.UserId, filter.CompanyId, filter.BranchId, filter.FinancialPeriodId, filter.Module, filter.Section, filter.Entity, filter.RecordId, filter.SourceService, filter.From, filter.Until, filter.SearchPattern }
            .ShouldAllBe(part => part == null);
        filter.UntilIsInclusive.ShouldBeFalse();
    }

    [Theory]
    [InlineData(null, 50)]
    [InlineData(0, 50)]
    [InlineData(-3, 50)]
    [InlineData(1, 1)]
    [InlineData(200, 200)]
    [InlineData(201, 200)]
    [InlineData(100_000, 200)]
    public void The_limit_is_brought_into_range_not_refused(int? asked, int expected)
    {
        Parsed(new ActivityQueryInput(Limit: asked)).Limit.ShouldBe(expected);
    }

    [Fact]
    public void A_cursor_this_service_gave_out_is_read_for_either_direction()
    {
        var cursor = new ActivityCursor(new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero), 1500);

        Parsed(new ActivityQueryInput(Before: cursor.Encode())).Before.ShouldBe(cursor);
        Parsed(new ActivityQueryInput(After: $"  {cursor.Encode()}  ")).After.ShouldBe(cursor);
    }

    [Theory]
    [InlineData("nonsense", null)]
    [InlineData(null, "nonsense")]
    public void A_cursor_that_is_not_one_is_a_400_with_the_stable_code_on_its_field(string? before, string? after)
    {
        var error = Refused(new ActivityQueryInput(Before: before, After: after));

        error.Type.ShouldBe(ErrorType.Validation);
        error.Code.ShouldBe("activity.bad_cursor");
        error.FieldErrors!.Keys.ShouldBe([before is null ? "after" : "before"]);
    }

    [Fact]
    public void Both_directions_at_once_is_a_bad_cursor_too()
    {
        var word = new ActivityCursor(DateTimeOffset.UnixEpoch, 1).Encode();

        var error = Refused(new ActivityQueryInput(Before: word, After: word));

        error.Code.ShouldBe("activity.bad_cursor");
        error.FieldErrors!["after"].ShouldHaveSingleItem().ShouldContain("not both");
    }

    [Fact]
    public void Ids_that_cannot_exist_narrow_nothing_and_blank_words_are_no_words()
    {
        var filter = Parsed(new ActivityQueryInput(
            UserId: 0, CompanyId: -1, BranchId: 7, FinancialPeriodId: 0, Module: "  ", Section: "", Entity: " User ", RecordId: " 12 ", SourceService: null)).Filter;

        filter.UserId.ShouldBeNull();
        filter.CompanyId.ShouldBeNull();
        filter.BranchId.ShouldBe(7);
        filter.FinancialPeriodId.ShouldBeNull();
        filter.Module.ShouldBeNull();
        filter.Section.ShouldBeNull();
        filter.Entity.ShouldBe("User");
        filter.RecordId.ShouldBe("12");
    }

    [Fact]
    public void Activity_types_may_repeat_or_be_a_list_and_each_counts_once()
    {
        var filter = Parsed(new ActivityQueryInput(ActivityType: ["Login", "Create,Update", " Login ", ",", ""])).Filter;

        filter.ActivityTypes.ShouldBe(["Login", "Create", "Update"]);
    }

    [Fact]
    public void Too_many_activity_types_is_a_validation_error_on_their_field()
    {
        var types = Enumerable.Range(0, 51).Select(number => $"Type{number}").ToArray();

        var error = Refused(new ActivityQueryInput(ActivityType: types));

        error.Code.ShouldBe("validation_failed");
        error.FieldErrors!.Keys.ShouldBe(["activityType"]);
    }

    // ---- Dates ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_date_range_is_whole_days_of_utc_and_the_last_day_counts_in_full()
    {
        var filter = Parsed(new ActivityQueryInput(From: "2026-12-01", To: "2026-12-05")).Filter;

        filter.From.ShouldBe(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        filter.Until.ShouldBe(new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero));
        filter.UntilIsInclusive.ShouldBeFalse("the end of the last day is the start of the next, which is not in it");
    }

    [Fact]
    public void A_full_iso_time_is_that_instant_inclusive_at_both_ends_and_converted_to_utc()
    {
        var filter = Parsed(new ActivityQueryInput(From: "2026-12-01T10:30:00+02:00", To: "2026-12-05T23:59:59.5Z")).Filter;

        filter.From.ShouldBe(new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero));
        filter.From!.Value.Offset.ShouldBe(TimeSpan.Zero);
        filter.Until.ShouldBe(new DateTimeOffset(2026, 12, 5, 23, 59, 59, 500, TimeSpan.Zero));
        filter.UntilIsInclusive.ShouldBeTrue();
    }

    [Fact]
    public void An_iso_time_without_an_offset_is_taken_as_utc()
    {
        Parsed(new ActivityQueryInput(From: "2026-12-01T10:30:00")).Filter.From.ShouldBe(new DateTimeOffset(2026, 12, 1, 10, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public void The_last_day_there_is_has_no_limit()
    {
        Parsed(new ActivityQueryInput(To: "9999-12-31")).Filter.Until.ShouldBeNull();
    }

    [Theory]
    [InlineData("12/01/2026")]
    [InlineData("2026-13-01")]
    [InlineData("2026-12-32")]
    [InlineData("tomorrow")]
    [InlineData("2026-12-01 10:00")]  // no T: not the format
    [InlineData("20261201")]
    public void A_date_that_is_neither_a_day_nor_an_iso_time_is_a_validation_error_on_its_field(string text)
    {
        var from = Refused(new ActivityQueryInput(From: text));
        var to = Refused(new ActivityQueryInput(To: text));

        from.Code.ShouldBe("validation_failed");
        from.FieldErrors!.Keys.ShouldBe(["from"]);
        to.FieldErrors!.Keys.ShouldBe(["to"]);
    }

    [Fact]
    public void A_range_that_ends_before_it_starts_is_refused_on_the_end()
    {
        var error = Refused(new ActivityQueryInput(From: "2026-12-05", To: "2026-12-04"));

        error.FieldErrors!.Keys.ShouldBe(["to"]);
    }

    [Fact]
    public void A_single_day_is_a_range()
    {
        var filter = Parsed(new ActivityQueryInput(From: "2026-12-05", To: "2026-12-05")).Filter;

        filter.From.ShouldBe(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero));
        filter.Until.ShouldBe(new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Two_instants_the_same_are_a_range_because_the_end_is_included()
    {
        Parsed(new ActivityQueryInput(From: "2026-12-05T10:00:00Z", To: "2026-12-05T10:00:00Z")).Filter.UntilIsInclusive.ShouldBeTrue();
    }

    // ---- Search ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_search_is_lower_cased_and_finds_the_text_anywhere()
    {
        Parsed(new ActivityQueryInput(Search: "  Linus OTHER ")).Filter.SearchPattern.ShouldBe("%linus other%");
    }

    [Fact]
    public void What_is_typed_in_a_search_is_only_ever_text()
    {
        // % and _ are LIKE's own wildcards, and the backslash is the escape: each is made an ordinary letter.
        Parsed(new ActivityQueryInput(Search: "50%_off\\")).Filter.SearchPattern.ShouldBe("%50\\%\\_off\\\\%");
    }

    [Fact]
    public void A_search_of_nothing_searches_for_nothing_and_a_very_long_one_is_cut()
    {
        Parsed(new ActivityQueryInput(Search: "   ")).Filter.SearchPattern.ShouldBeNull();
        Parsed(new ActivityQueryInput(Search: new string('a', 500))).Filter.SearchPattern.ShouldBe("%" + new string('a', 100) + "%");
    }

    [Fact]
    public void Every_problem_is_reported_together()
    {
        var error = Refused(new ActivityQueryInput(From: "x", To: "y", ActivityType: Enumerable.Range(0, 60).Select(n => $"T{n}").ToArray()));

        error.FieldErrors!.Keys.Order().ShouldBe(["activityType", "from", "to"]);
    }
}
