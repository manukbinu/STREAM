using CompanyERP.Audit.Application.Querying;

namespace CompanyERP.Audit.Tests;

public sealed class ActivityCursorTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 10, 8, 30, 15, TimeSpan.Zero);

    [Fact]
    public void A_cursor_survives_a_round_trip_to_the_tick()
    {
        var time = At.AddTicks(1234560); // microsecond precision, as the database keeps it
        var cursor = new ActivityCursor(time, 98_765);

        ActivityCursor.TryParse(cursor.Encode(), out var read).ShouldBeTrue();

        read.Time.ShouldBe(time);
        read.Time.Offset.ShouldBe(TimeSpan.Zero);
        read.Id.ShouldBe(98_765);
    }

    [Fact]
    public void The_word_is_opaque_and_safe_in_an_address()
    {
        var word = new ActivityCursor(At, 1001).Encode();

        word.ShouldNotContain(".");
        word.ShouldNotContain("=");
        word.ShouldNotContain("+");
        word.ShouldNotContain("/");
        word.ShouldNotContain("1001", Case.Sensitive, "the id is not readable in it");
        word.Length.ShouldBeLessThanOrEqualTo(64);
    }

    [Fact]
    public void Two_entries_at_the_same_time_have_different_cursors_and_the_same_time()
    {
        var first = new ActivityCursor(At, 1001);
        var second = new ActivityCursor(At, 1002);

        first.Encode().ShouldNotBe(second.Encode());
        ActivityCursor.TryParse(first.Encode(), out var a).ShouldBeTrue();
        ActivityCursor.TryParse(second.Encode(), out var b).ShouldBeTrue();
        a.Time.ShouldBe(b.Time);
        (a.Id < b.Id).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a cursor")]
    [InlineData("!!!!")]
    [InlineData("a=b")]
    public void Words_that_are_not_even_base_64_are_not_cursors(string? text)
    {
        ActivityCursor.TryParse(text, out var cursor).ShouldBeFalse();

        cursor.ShouldBe(default);
    }

    [Theory]
    [InlineData("1234")]                        // one number
    [InlineData("1.2.3")]                       // three numbers
    [InlineData("-5.1001")]                     // a negative time
    [InlineData("639000000000000000.0")]        // an id of zero
    [InlineData("639000000000000000.-5")]       // a negative id
    [InlineData("99999999999999999999.1001")]   // a time beyond the end of the calendar
    [InlineData("3155378976000000000.1001")]    // one tick past the end of the calendar
    [InlineData("abc.1001")]                    // letters where the time should be
    [InlineData("639000000000000000.12x")]      // letters where the id should be
    [InlineData("639000000000000000. 12")]      // a space
    [InlineData("+639000000000000000.12")]      // a sign
    [InlineData("")]
    public void A_word_that_is_base_64_but_does_not_say_a_time_and_an_id_is_not_a_cursor(string payload)
    {
        var word = System.Buffers.Text.Base64Url.EncodeToString(System.Text.Encoding.ASCII.GetBytes(payload));

        ActivityCursor.TryParse(word, out _).ShouldBeFalse(payload);
    }

    [Fact]
    public void A_very_long_word_is_refused_before_it_is_looked_at()
    {
        ActivityCursor.TryParse(new string('A', 10_000), out _).ShouldBeFalse();
    }

    [Fact]
    public void A_cursor_of_the_edges_of_the_calendar_works()
    {
        var latest = new ActivityCursor(DateTimeOffset.MaxValue.ToUniversalTime(), long.MaxValue);
        var earliest = new ActivityCursor(new DateTimeOffset(DateTime.MinValue, TimeSpan.Zero), 1);

        ActivityCursor.TryParse(latest.Encode(), out var read).ShouldBeTrue();
        read.Id.ShouldBe(long.MaxValue);
        ActivityCursor.TryParse(earliest.Encode(), out var first).ShouldBeTrue();
        first.Time.UtcTicks.ShouldBe(0);
    }
}
