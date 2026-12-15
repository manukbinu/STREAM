using CompanyERP.Administration.Domain.Countries;

namespace CompanyERP.Administration.Tests.Procurement;

/// <summary>
/// Finding the country a customer's sheet means by the name it writes: by the names of the company's own list (whatever the case, the punctuation, the diacritics and the spacing), then by a
/// short table of other names, and never by a guess. The list here is written the way the company's own list writes its countries.
/// </summary>
public sealed class CountryNamesTests
{
    private static readonly CountryName[] Company =
    [
        new("US", "United States"),
        new("TR", "Türkiye"),
        new("RU", "Russia"),
        new("CZ", "Czechia"),
        new("HK", "Hong Kong SAR China"),
        new("SZ", "Eswatini"),
        new("BN", "Brunei"),
        new("CX", "Christmas Island"),
        new("RS", "Serbia"),
        new("ME", "Montenegro"),
        new("GB", "United Kingdom"),
        new("KR", "South Korea"),
        new("KP", "North Korea"),
        new("AE", "United Arab Emirates"),
        new("DE", "Germany"),
        new("CI", "Côte d’Ivoire"),
        new("ST", "São Tomé & Príncipe"),
        new("KN", "St. Kitts & Nevis"),
        new("LC", "St. Lucia"),
        new("BA", "Bosnia & Herzegovina"),
        new("AX", "Åland Islands"),
        new("CW", "Curaçao"),
        new("RE", "Réunion"),
        new("MM", "Myanmar (Burma)"),
        new("CD", "Congo - Kinshasa"),
        new("CG", "Congo - Brazzaville"),
        new("GW", "Guinea-Bissau"),
        new("TL", "Timor-Leste"),
        new("IN", "India"),
    ];

    [Theory]
    [InlineData("Germany", "DE")]
    [InlineData("GERMANY", "DE")]
    [InlineData("germany", "DE")]
    [InlineData("  Germany ", "DE")]
    [InlineData("Ger many", "DE")]
    [InlineData("Germany.", "DE")]
    [InlineData("United Kingdom", "GB")]
    [InlineData("United   Kingdom", "GB")]
    [InlineData("united-kingdom", "GB")]
    [InlineData("India", "IN")]
    public void A_country_is_found_by_its_name_in_the_companys_list_whatever_its_case_punctuation_and_spacing(string text, string code)
    {
        CountryNames.Find(text, Company).ShouldBe(code);
    }

    [Theory]
    [InlineData("Turkiye", "TR")]
    [InlineData("TURKIYE", "TR")]
    [InlineData("Türkiye", "TR")]
    [InlineData("Cote d'Ivoire", "CI")]
    [InlineData("Côte d’Ivoire", "CI")]
    [InlineData("Cote dIvoire", "CI")]
    [InlineData("Aland Islands", "AX")]
    [InlineData("Curacao", "CW")]
    [InlineData("Reunion", "RE")]
    [InlineData("Sao Tome and Principe", "ST")]
    [InlineData("Guinea Bissau", "GW")]
    [InlineData("Timor Leste", "TL")]
    public void Diacritics_and_punctuation_make_no_difference(string text, string code)
    {
        CountryNames.Find(text, Company).ShouldBe(code);
    }

    [Theory]
    [InlineData("Bosnia and Herzegovina", "BA")]
    [InlineData("Bosnia & Herzegovina", "BA")]
    [InlineData("BOSNIA AND HERZEGOVINA", "BA")]
    [InlineData("Sao Tome & Principe", "ST")]
    public void An_ampersand_and_the_word_and_are_the_same(string text, string code)
    {
        CountryNames.Find(text, Company).ShouldBe(code);
    }

    [Theory]
    [InlineData("Saint Kitts and Nevis", "KN")]
    [InlineData("St Kitts & Nevis", "KN")]
    [InlineData("St. Kitts and Nevis", "KN")]
    [InlineData("Saint Lucia", "LC")]
    [InlineData("St Lucia", "LC")]
    public void St_and_Saint_are_the_same_word(string text, string code)
    {
        CountryNames.Find(text, Company).ShouldBe(code);
    }

    [Theory]
    [InlineData("Myanmar (Burma)", "MM")]
    [InlineData("Myanmar", "MM")]
    [InlineData("Burma", "MM")]
    [InlineData("Congo (Kinshasa)", "CD")]
    [InlineData("Congo, Democratic Republic of the", "CD")]
    [InlineData("Congo (Brazzaville)", "CG")]
    [InlineData("Republic of the Congo", "CG")]
    public void The_other_names_of_a_country_the_list_calls_by_a_longer_or_shorter_name_are_found(string text, string code)
    {
        CountryNames.Find(text, Company).ShouldBe(code);
    }

    [Theory]
    [InlineData("United States of America", "US")]
    [InlineData("Republic of Turkiye", "TR")]
    [InlineData("Russian Federation", "RU")]
    [InlineData("Czech Republic", "CZ")]
    [InlineData("Hong Kong", "HK")]
    [InlineData("Swaziland", "SZ")]
    [InlineData("Brunei Darussalam", "BN")]
    [InlineData("Christmas Islnd", "CX")]
    public void The_names_a_customers_sheet_uses_that_the_companys_list_does_not_are_found_in_the_table(string text, string code)
    {
        CountryNames.Find(text, Company).ShouldBe(code);
    }

    [Theory]
    [InlineData("UK", "GB")]
    [InlineData("U.K.", "GB")]
    [InlineData("Great Britain", "GB")]
    [InlineData("USA", "US")]
    [InlineData("U.S.A.", "US")]
    [InlineData("United States of America", "US")]
    [InlineData("Korea, Republic of", "KR")]
    [InlineData("Republic of Korea", "KR")]
    [InlineData("Korea (South)", "KR")]
    [InlineData("Korea, Democratic People's Republic of", "KP")]
    [InlineData("UAE", "AE")]
    [InlineData("U.A.E.", "AE")]
    [InlineData("Turkey", "TR")]
    [InlineData("Republic of Türkiye", "TR")]
    public void Other_common_ways_to_write_a_country_are_found(string text, string code)
    {
        CountryNames.Find(text, Company).ShouldBe(code);
    }

    [Fact]
    public void Serbia_and_Montenegro_is_no_country_today_and_is_not_guessed()
    {
        // Both of its parts are in the list, and that is exactly why it must not be taken for either.
        CountryNames.Find("Serbia and Montenegro", Company).ShouldBeNull();
        CountryNames.Find("Serbia & Montenegro", Company).ShouldBeNull();
        CountryNames.Find("Serbia", Company).ShouldBe("RS");
        CountryNames.Find("Montenegro", Company).ShouldBe("ME");
    }

    [Theory]
    [InlineData("Atlantis")]
    [InlineData("Mars")]
    [InlineData("Korea")]
    [InlineData("Congo")]
    [InlineData("Guinea")]
    [InlineData("Germany and France")]
    [InlineData("Ger")]
    [InlineData("N/A")]
    [InlineData("0")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("?")]
    public void A_text_that_is_not_the_name_of_a_country_is_none(string text)
    {
        CountryNames.Find(text, Company).ShouldBeNull();
    }

    [Fact]
    public void Nothing_is_no_country()
    {
        CountryNames.Find(null, Company).ShouldBeNull();
    }

    [Fact]
    public void A_name_of_the_table_is_used_only_for_a_country_the_list_has()
    {
        var small = new[] { new CountryName("US", "United States"), new CountryName("DE", "Germany") };

        CountryNames.Find("USA", small).ShouldBe("US");
        CountryNames.Find("Swaziland", small).ShouldBeNull();
        CountryNames.Find("Czech Republic", small).ShouldBeNull();
        CountryNames.Find("Hong Kong", small).ShouldBeNull();
        CountryNames.Find("United Kingdom", small).ShouldBeNull();
    }

    [Fact]
    public void An_empty_list_has_no_countries()
    {
        CountryNames.Find("Germany", []).ShouldBeNull();
        CountryNames.Find("USA", []).ShouldBeNull();
    }

    [Fact]
    public void The_name_in_the_list_comes_before_the_table()
    {
        // A list that calls another country "UK" is the list's to say.
        var odd = new[] { new CountryName("ZZ", "UK"), new CountryName("GB", "United Kingdom") };

        CountryNames.Find("UK", odd).ShouldBe("ZZ");
        CountryNames.Find("United Kingdom", odd).ShouldBe("GB");
    }

    [Fact]
    public void A_name_that_two_countries_of_the_list_go_by_finds_neither()
    {
        var twins = new[] { new CountryName("AA", "Dup land"), new CountryName("BB", "Dup-land"), new CountryName("CC", "Single") };

        CountryNames.Find("Dup land", twins).ShouldBeNull();
        CountryNames.Find("Single", twins).ShouldBe("CC");
    }

    [Fact]
    public void A_country_the_list_gives_twice_under_one_code_is_found()
    {
        var twice = new[] { new CountryName("AA", "Dup land"), new CountryName("AA", "Dup-land") };

        CountryNames.Find("DUP LAND", twice).ShouldBe("AA");
    }

    [Fact]
    public void The_code_is_the_one_the_list_gives()
    {
        var lower = new[] { new CountryName(" tr ", "Türkiye") };

        CountryNames.Find("Turkey", lower).ShouldBe("tr");
        CountryNames.Find("Turkiye", lower).ShouldBe("tr");
    }

    [Fact]
    public void Every_name_of_the_table_finds_its_own_country_when_the_list_has_every_country()
    {
        var everyCountry = CountryNames.OtherNames
            .Select(other => other.Code)
            .Distinct()
            .Select(code => new CountryName(code, "Country number " + code))
            .ToList();

        var misplaced = CountryNames.OtherNames
            .Where(other => CountryNames.Find(other.Name, everyCountry) != other.Code)
            .Select(other => other.Name)
            .ToList();

        misplaced.ShouldBeEmpty("no name of the table is another name of the table, or of a country of the list, for another country");
    }

    [Fact]
    public void The_table_names_only_countries_by_two_letter_codes_and_has_no_name_twice()
    {
        CountryNames.OtherNames.ShouldAllBe(other => other.Code.Length == 2 && other.Code.All(char.IsAsciiLetterUpper));
        CountryNames.OtherNames.Select(other => other.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count().ShouldBe(CountryNames.OtherNames.Count);
        CountryNames.OtherNames.Count.ShouldBeGreaterThan(40);
    }

    [Fact]
    public void A_list_of_the_whole_world_is_looked_up_fast()
    {
        var world = Enumerable.Range(0, 250).Select(number => new CountryName($"{(char)('A' + (number / 26))}{(char)('A' + (number % 26))}", $"Country {number}")).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        for (var round = 0; round < 200; round++)
        {
            CountryNames.Find("Country 42", world).ShouldBe("BQ");
        }

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
    }
}
