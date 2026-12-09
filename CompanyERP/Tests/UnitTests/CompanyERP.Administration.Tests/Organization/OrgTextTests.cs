using CompanyERP.Administration.Domain.Organization;

namespace CompanyERP.Administration.Tests.Organization;

public sealed class OrgTextTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("\t\n", null)]
    [InlineData("  Dubai ", "Dubai")]
    [InlineData("Abu Dhabi", "Abu Dhabi")]
    public void A_blank_value_is_no_value_and_anything_else_loses_the_spaces_around_it(string? typed, string? kept)
    {
        OrgText.Clean(typed).ShouldBe(kept);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  ABC ", "ABC")]
    public void A_required_value_is_never_null_so_it_can_be_judged(string? typed, string kept)
    {
        OrgText.CleanRequired(typed).ShouldBe(kept);
    }

    [Theory]
    [InlineData("ae", "AE")]
    [InlineData(" gb ", "GB")]
    [InlineData("Us", "US")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_country_code_is_kept_in_capitals(string? typed, string? kept)
    {
        OrgText.CleanCountryCode(typed).ShouldBe(kept);
    }

    [Fact]
    public void Codes_that_differ_only_in_case_or_in_the_spaces_around_them_have_one_normalized_form()
    {
        OrgText.NormalizeCode("abc-1").ShouldBe("ABC-1");
        OrgText.NormalizeCode(" Abc-1 ").ShouldBe("ABC-1");
        OrgText.NormalizeCode("ABC-1").ShouldBe(OrgText.NormalizeCode("abc-1"));
    }

    [Fact]
    public void The_normalized_form_does_not_depend_on_the_culture_of_the_machine()
    {
        // Turkish lower-case i is the classic trap: "title".ToUpper() is "TİTLE" there.
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            OrgText.NormalizeCode("title-i").ShouldBe("TITLE-I");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("A", true)]
    [InlineData("abc-DEF_123", true)]
    [InlineData("  ABC ", true)]
    [InlineData("0", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    [InlineData("has space", false)]
    [InlineData("dot.name", false)]
    [InlineData("slash/name", false)]
    [InlineData("accenté", false)]
    [InlineData("emoji\U0001F600", false)]
    [InlineData("a;drop", false)]
    public void A_code_is_letters_digits_hyphens_and_underscores(string? value, bool valid)
    {
        OrgText.IsCode(value).ShouldBe(valid);
    }

    [Fact]
    public void A_code_is_at_most_thirty_characters()
    {
        OrgText.IsCode(new string('A', OrgText.MaxCode)).ShouldBeTrue();
        OrgText.IsCode(new string('A', OrgText.MaxCode + 1)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("ada@example.com", true)]
    [InlineData("a.b+c@sub.example.co.uk", true)]
    [InlineData("  ada@example.com ", true)]
    [InlineData("ada@localhost", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("ada", false)]
    [InlineData("ada@", false)]
    [InlineData("@example.com", false)]
    [InlineData("Ada Lovelace <ada@example.com>", false)]
    [InlineData("ada lovelace@example.com", false)]
    [InlineData("ada@example.com, bob@example.com", false)]
    public void An_email_is_one_plain_address(string? value, bool valid)
    {
        OrgText.IsEmail(value).ShouldBe(valid);
    }

    [Fact]
    public void An_email_is_at_most_254_characters()
    {
        var local = new string('a', 64);
        var longest = $"{local}@{new string('b', 63)}.{new string('c', 63)}.{new string('d', 50)}.com";
        longest.Length.ShouldBeLessThanOrEqualTo(OrgText.MaxEmail);
        OrgText.IsEmail(longest).ShouldBeTrue();

        OrgText.IsEmail($"{local}@{new string('b', 63)}.{new string('c', 63)}.{new string('d', 63)}.{new string('e', 63)}.com").ShouldBeFalse();
    }

    [Theory]
    [InlineData("AE", true)]
    [InlineData("gb", true)]
    [InlineData(" us ", true)]
    [InlineData("A", false)]
    [InlineData("ARE", false)]
    [InlineData("A1", false)]
    [InlineData("éé", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_country_code_is_two_letters(string? value, bool valid)
    {
        OrgText.IsCountryCode(value).ShouldBe(valid);
    }

    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("http://example.com/path?x=1", true)]
    [InlineData("HTTPS://EXAMPLE.COM", true)]
    [InlineData("  https://example.com ", true)]
    [InlineData("example.com", false)]
    [InlineData("www.example.com", false)]
    [InlineData("ftp://example.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("mailto:ada@example.com", false)]
    [InlineData("//example.com", false)]
    [InlineData("https://", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_website_is_an_absolute_http_or_https_address(string? value, bool valid)
    {
        OrgText.IsWebsite(value).ShouldBe(valid);
    }

    [Theory]
    [InlineData("UTC", true)]
    [InlineData("Asia/Dubai", true)]
    [InlineData("Europe/London", true)]
    [InlineData("America/Argentina/Buenos_Aires", true)]
    [InlineData("Etc/GMT+5", true)]
    [InlineData("  Asia/Dubai ", true)]
    [InlineData("Mars/Olympus_Mons", false)]
    [InlineData("Not A Zone", false)]
    [InlineData("../../etc/passwd", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("Asia//Dubai", false)]
    [InlineData("Asia/Dubai/", false)]
    [InlineData("Asia\\Dubai", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_time_zone_is_an_IANA_identifier_the_host_knows_and_never_a_path(string? value, bool valid)
    {
        OrgText.IsTimeZone(value).ShouldBe(valid);
    }

    [Fact]
    public void A_time_zone_identifier_is_at_most_sixty_four_characters()
    {
        OrgText.IsTimeZone(new string('A', OrgText.MaxTimeZone + 1)).ShouldBeFalse();
    }
}
