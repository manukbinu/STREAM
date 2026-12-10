using CompanyERP.Administration.Domain.LoginPage;

namespace CompanyERP.Administration.Tests.LoginPage;

/// <summary>What the sign-in page may say: a headline, a message and two colours, each judged as it will be stored.</summary>
public sealed class LoginPageRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Welcome back")]
    [InlineData("Ünïcödé headline — ok ✓")]
    public void A_headline_that_is_left_out_or_short_and_plain_is_fine(string? headline)
    {
        LoginPageRules.HeadlineProblem(headline).ShouldBeNull();
    }

    [Fact]
    public void A_headline_may_have_eighty_characters_and_not_eighty_one_counting_without_the_spaces_around_it()
    {
        LoginPageRules.HeadlineProblem(new string('a', 80)).ShouldBeNull();
        LoginPageRules.HeadlineProblem("  " + new string('a', 80) + "  ").ShouldBeNull();
        LoginPageRules.HeadlineProblem(new string('a', 81)).ShouldBe("The headline can have at most 80 characters.");
    }

    [Theory]
    [InlineData("two\nlines")]
    [InlineData("tab\there")]
    [InlineData("bell\a")]
    [InlineData("nul\0")]
    public void A_headline_is_one_line_of_plain_text(string headline)
    {
        LoginPageRules.HeadlineProblem(headline).ShouldBe("The headline can use letters, digits, spaces and punctuation only.");
    }

    [Fact]
    public void A_message_may_have_three_hundred_characters_and_run_over_several_lines()
    {
        LoginPageRules.MessageProblem(new string('a', 300)).ShouldBeNull();
        LoginPageRules.MessageProblem(new string('a', 301)).ShouldBe("The message can have at most 300 characters.");
        LoginPageRules.MessageProblem("Planned maintenance on Sunday.\nSorry for the trouble.").ShouldBeNull();
        LoginPageRules.MessageProblem("Windows\r\nlines").ShouldBeNull();
        LoginPageRules.MessageProblem("no\ttabs").ShouldNotBeNull();
        LoginPageRules.MessageProblem("no\0nul").ShouldNotBeNull();
    }

    [Fact]
    public void Text_is_stored_without_the_spaces_around_it_and_not_at_all_when_blank()
    {
        LoginPageRules.CleanText("  Welcome  ").ShouldBe("Welcome");
        LoginPageRules.CleanText("   ").ShouldBeNull();
        LoginPageRules.CleanText(null).ShouldBeNull();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("#1A73E8", "#1a73e8")]
    [InlineData(" #AbCdEf ", "#abcdef")]
    public void A_colour_is_stored_in_lower_case_or_not_at_all(string? given, string? stored)
    {
        LoginPageRules.ColourProblem(given).ShouldBeNull();
        LoginPageRules.CleanColour(given).ShouldBe(stored);
    }

    [Theory]
    [InlineData("#fff")]
    [InlineData("red")]
    [InlineData("rgb(1,2,3)")]
    [InlineData("#1a73e8ff")]
    [InlineData("url(javascript:alert(1))")]
    [InlineData("#12345g")]
    public void A_colour_is_hash_and_six_hexadecimal_digits_and_never_raw_css(string colour)
    {
        LoginPageRules.ColourProblem(colour).ShouldNotBeNull();
        LoginPageRules.CleanColour(colour).ShouldBeNull();
    }

    [Fact]
    public void The_page_holds_what_it_was_told_tidied_and_nothing_it_was_not()
    {
        var page = LoginPageSettings.Create();
        page.Headline.ShouldBeNull();
        page.LogoAssetId.ShouldBeNull();

        page.Say("  Welcome ", " ", "#ABCDEF", null);
        page.SetLogo(7);
        page.SetBackground(8);

        (page.Headline, page.Message, page.AccentColor, page.BackgroundColor, page.LogoAssetId, page.BackgroundAssetId).ShouldBe(("Welcome", null, "#abcdef", null, 7L, 8L));

        page.SetLogo(null);
        page.LogoAssetId.ShouldBeNull();
    }
}
