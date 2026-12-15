using System.Text;

namespace CompanyERP.Administration.Domain.Countries;

/// <summary>A country of the company's list as the matching needs it: its ISO 3166-1 alpha-2 code and the name the list gives it.</summary>
public readonly record struct CountryName(string Code, string Name);

/// <summary>
/// Finds the country a customer's sheet means by the name it writes. The name is looked for among the names of the company's own list first (whatever its case, punctuation, spacing and
/// diacritics, with "&amp;" and "and" the same word and "St" and "Saint" the same word), and then in a short table of other names that sheets and the old lists use for countries ("United States
/// of America", "Swaziland", "Christmas Islnd"). A name that is neither is no country, and so is one that two countries answer to: it is never guessed.
/// </summary>
public static class CountryNames
{
    /// <summary>
    /// The other names. A name is used only for a country the list it is looked up in has, so a list that does not have the country (a customer that has removed it) never gets it back.
    /// Names that are only a different way of writing a name of the list are not here: the matching already ignores case, punctuation, spacing, diacritics and "&amp;".
    /// </summary>
    public static IReadOnlyList<CountryName> OtherNames { get; } =
    [
        new("US", "United States of America"),
        new("US", "USA"),
        new("US", "US"),
        new("UM", "United States Minor Outlying Islands"),
        new("VI", "United States Virgin Islands"),
        new("VI", "Virgin Islands, U.S."),
        new("VG", "Virgin Islands, British"),
        new("GB", "UK"),
        new("GB", "Great Britain"),
        new("GB", "United Kingdom of Great Britain and Northern Ireland"),
        new("KR", "Korea, Republic of"),
        new("KR", "Republic of Korea"),
        new("KR", "Korea, South"),
        new("KP", "Korea, Democratic People's Republic of"),
        new("KP", "Democratic People's Republic of Korea"),
        new("KP", "Korea, North"),
        new("RU", "Russian Federation"),
        new("CZ", "Czech Republic"),
        new("TR", "Turkey"),
        new("TR", "Republic of Turkiye"),
        new("TR", "Republic of Turkey"),
        new("HK", "Hong Kong"),
        new("HK", "Hong Kong SAR"),
        new("HK", "China, Hong Kong"),
        new("HK", "China, Hong Kong SAR"),
        new("MO", "Macao"),
        new("MO", "Macau"),
        new("MO", "Macau SAR China"),
        new("MO", "Macao SAR"),
        new("MO", "Macau SAR"),
        new("SZ", "Swaziland"),
        new("SZ", "Kingdom of Eswatini"),
        new("BN", "Brunei Darussalam"),
        new("CX", "Christmas Islnd"),
        new("VN", "Viet Nam"),
        new("LA", "Lao People's Democratic Republic"),
        new("LA", "Lao PDR"),
        new("SY", "Syrian Arab Republic"),
        new("IR", "Iran, Islamic Republic of"),
        new("IR", "Islamic Republic of Iran"),
        new("MD", "Republic of Moldova"),
        new("MD", "Moldova, Republic of"),
        new("TZ", "United Republic of Tanzania"),
        new("TZ", "Tanzania, United Republic of"),
        new("BO", "Plurinational State of Bolivia"),
        new("BO", "Bolivia, Plurinational State of"),
        new("VE", "Bolivarian Republic of Venezuela"),
        new("VE", "Venezuela, Bolivarian Republic of"),
        new("FM", "Federated States of Micronesia"),
        new("FM", "Micronesia, Federated States of"),
        new("CV", "Cabo Verde"),
        new("CI", "Ivory Coast"),
        new("MM", "Myanmar"),
        new("MM", "Burma"),
        new("CD", "Democratic Republic of the Congo"),
        new("CD", "Democratic Republic of Congo"),
        new("CD", "Congo, Democratic Republic of the"),
        new("CD", "DR Congo"),
        new("CD", "Congo (DRC)"),
        new("CG", "Republic of the Congo"),
        new("CG", "Republic of Congo"),
        new("CG", "Congo, Republic of the"),
        new("PS", "Palestine"),
        new("PS", "State of Palestine"),
        new("PS", "Palestine, State of"),
        new("PS", "Palestinian Territory"),
        new("PS", "Palestinian Territory, Occupied"),
        new("PS", "Occupied Palestinian Territory"),
        new("VA", "Vatican"),
        new("VA", "Holy See"),
        new("VA", "Vatican City State"),
        new("VA", "Holy See (Vatican City State)"),
        new("TL", "East Timor"),
        new("MK", "Macedonia"),
        new("MK", "Republic of North Macedonia"),
        new("MK", "Macedonia, The Former Yugoslav Republic of"),
        new("FK", "Falkland Islands (Malvinas)"),
        new("NL", "The Netherlands"),
        new("NL", "Netherlands, The"),
        new("GM", "The Gambia"),
        new("GM", "Gambia, The"),
        new("BS", "The Bahamas"),
        new("BS", "Bahamas, The"),
        new("IE", "Republic of Ireland"),
        new("CN", "People's Republic of China"),
        new("CN", "PR China"),
        new("CN", "PRC"),
        new("AE", "UAE"),
        new("SA", "Kingdom of Saudi Arabia"),
        new("SA", "KSA"),
        new("ZA", "Republic of South Africa"),
        new("SK", "Slovak Republic"),
        new("KG", "Kyrgyz Republic"),
        new("LY", "Libyan Arab Jamahiriya"),
        new("BQ", "Bonaire, Sint Eustatius and Saba"),
        new("PN", "Pitcairn"),
        new("TF", "French Southern Territories"),
        new("FO", "Faeroe Islands"),
        new("CC", "Cocos Islands"),
        new("GS", "South Georgia and the South Sandwich Islands"),
        new("SH", "Saint Helena"),
        new("VC", "Saint Vincent and the Grenadines"),
        new("BA", "Bosnia Herzegovina"),
        new("TC", "Turks and Caicos"),
        new("TW", "Taiwan, Province of China"),
        new("SX", "Sint Maarten (Dutch part)"),
    ];

    /// <summary>
    /// The ISO code of the country the text names, or null when it names none that the list has (or when it could mean more than one). A text that is blank names none.
    /// </summary>
    public static string? Find(string? text, IReadOnlyList<CountryName> countries)
    {
        ArgumentNullException.ThrowIfNull(countries);
        return NameIndex.Of(countries).Find(text);
    }

    /// <summary>The names of one list worked out once, for a reader that looks up thousands of texts against the same list.</summary>
    internal sealed class NameIndex
    {
        // The folded name of each country (and of each other name whose country the list has) and its code; null where two countries have the same name.
        private readonly Dictionary<string, string?> _codes = new(StringComparer.Ordinal);

        private NameIndex()
        {
        }

        public static NameIndex Of(IReadOnlyList<CountryName> countries)
        {
            var index = new NameIndex();
            var held = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var country in countries)
            {
                var code = country.Code?.Trim();
                var key = Fold(country.Name);
                if (string.IsNullOrEmpty(code) || key.Length == 0)
                {
                    continue;
                }

                held.TryAdd(code, code);
                if (!index._codes.TryAdd(key, code) && !string.Equals(index._codes[key], code, StringComparison.OrdinalIgnoreCase))
                {
                    index._codes[key] = null;
                }
            }

            foreach (var other in OtherNames)
            {
                if (held.TryGetValue(other.Code, out var code))
                {
                    index._codes.TryAdd(Fold(other.Name), code);
                }
            }

            return index;
        }

        public string? Find(string? text)
        {
            var key = Fold(text);
            return key.Length > 0 && _codes.TryGetValue(key, out var code) ? code : null;
        }
    }

    /// <summary>
    /// A name in the one form names are compared in: lower case, no diacritics, no punctuation and no spaces, "&amp;" written "and" and the word "St" written "Saint" (so "St. Lucia" and "Saint
    /// Lucia" are the same).
    /// </summary>
    private static string Fold(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var folded = new StringBuilder(name.Length);
        var word = new StringBuilder();

        foreach (var character in name)
        {
            if (char.IsLetterOrDigit(character))
            {
                AppendLetter(word, character);
                continue;
            }

            EndWord(word, folded);
            if (character == '&')
            {
                folded.Append("and");
            }
        }

        EndWord(word, folded);
        return folded.ToString();
    }

    private static void EndWord(StringBuilder word, StringBuilder folded)
    {
        if (word.Length == 0)
        {
            return;
        }

        if (word is ['s', 't'])
        {
            folded.Append("saint");
        }
        else
        {
            folded.Append(word);
        }

        word.Clear();
    }

    private static void AppendLetter(StringBuilder word, char character)
    {
        var lower = char.ToLowerInvariant(character);
        switch (lower)
        {
            case 'ß':
                word.Append("ss");
                break;
            case 'æ':
                word.Append("ae");
                break;
            case 'œ':
                word.Append("oe");
                break;
            case 'þ':
                word.Append("th");
                break;
            default:
                word.Append(WithoutDiacritic(lower));
                break;
        }
    }

    /// <summary>The plain letter under a Latin letter with a mark (Latin-1 and Latin Extended-A, which is every letter a country's name uses); any other character as it is.</summary>
    private static char WithoutDiacritic(char letter) => letter switch
    {
        'à' or 'á' or 'â' or 'ã' or 'ä' or 'å' or 'ā' or 'ă' or 'ą' => 'a',
        'ç' or 'ć' or 'ĉ' or 'ċ' or 'č' => 'c',
        'ď' or 'đ' or 'ð' => 'd',
        'è' or 'é' or 'ê' or 'ë' or 'ē' or 'ĕ' or 'ė' or 'ę' or 'ě' => 'e',
        'ĝ' or 'ğ' or 'ġ' or 'ģ' => 'g',
        'ĥ' or 'ħ' => 'h',
        'ì' or 'í' or 'î' or 'ï' or 'ĩ' or 'ī' or 'ĭ' or 'į' or 'ı' => 'i',
        'ĵ' => 'j',
        'ķ' => 'k',
        'ĺ' or 'ļ' or 'ľ' or 'ŀ' or 'ł' => 'l',
        'ñ' or 'ń' or 'ņ' or 'ň' => 'n',
        'ò' or 'ó' or 'ô' or 'õ' or 'ö' or 'ø' or 'ō' or 'ŏ' or 'ő' => 'o',
        'ŕ' or 'ŗ' or 'ř' => 'r',
        'ś' or 'ŝ' or 'ş' or 'š' => 's',
        'ţ' or 'ť' or 'ŧ' => 't',
        'ù' or 'ú' or 'û' or 'ü' or 'ũ' or 'ū' or 'ŭ' or 'ů' or 'ű' or 'ų' => 'u',
        'ŵ' => 'w',
        'ý' or 'ÿ' or 'ŷ' => 'y',
        'ź' or 'ż' or 'ž' => 'z',
        _ => letter,
    };
}
