using System.Globalization;
using System.Text;
using CompanyERP.Administration.Domain.Operations.Reading;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>
/// What a number format of Excel shows beside the number: the currency in <c>[$€-2] #,##0.00</c> and in <c>"AED" 0.00</c>, the percent sign in <c>0.00%</c>. A format says how a number is shown and nothing
/// else, so what a supplier typed as "€12.50" is known from 12.5 only by it.
/// </summary>
internal static class NumberFormatSign
{
    // No format a person makes is longer, and what a file says about itself is not believed.
    private const int MaxLength = 255;

    /// <summary>The number as it comes, which can have words beside it like any other: <c>General "USD"</c>.</summary>
    private const string General = "General";

    /// <returns>The sign or the words; <see cref="SourceCell.Percent"/> for a percentage; null when the number stands alone.</returns>
    public static string? Of(string? format)
    {
        if (string.IsNullOrEmpty(format) || format.Length > MaxLength)
        {
            return null;
        }

        var words = new StringBuilder();
        for (var at = 0; at < format.Length; at++)
        {
            var sign = format[at];
            switch (sign)
            {
                // Up to here it is about numbers above zero; what follows is about those below it, about zero, and about text.
                case ';':
                    return Tidy(words);
                case '%':
                    return SourceCell.Percent;
                case '"':
                    var end = format.IndexOf('"', at + 1);
                    end = end < 0 ? format.Length : end;
                    words.Append(format, at + 1, end - at - 1);
                    at = end;
                    break;
                case '\\':
                    at++;
                    if (at < format.Length)
                    {
                        words.Append(format[at]);
                    }

                    break;
                case '_' or '*':
                    // The width of the next sign as a space, or that sign over and over: neither is something to read.
                    at++;
                    break;
                case '[':
                    var close = format.IndexOf(']', at);
                    close = close < 0 ? format.Length : close;
                    if (at + 1 < close && format[at + 1] == '$')
                    {
                        // A currency and, after a hyphen, the language it is written in: [$€-2], [$AED], or [$-409] for a language alone.
                        var named = format[(at + 2)..close];
                        var hyphen = named.LastIndexOf('-');
                        words.Append(hyphen < 0 ? named : named[..hyphen]);
                    }

                    at = close;
                    break;
                case 'E' or 'e' when at + 1 < format.Length && format[at + 1] is '+' or '-':
                    at++;
                    break;
                case 'G' or 'g' when string.Compare(format, at, General, 0, General.Length, StringComparison.OrdinalIgnoreCase) == 0:
                    at += General.Length - 1;
                    break;
                default:
                    if (char.IsLetter(sign) || CharUnicodeInfo.GetUnicodeCategory(sign) == UnicodeCategory.CurrencySymbol)
                    {
                        words.Append(sign);
                    }

                    break;
            }
        }

        return Tidy(words);
    }

    /// <summary>The words without spaces around them, and nothing when there is no letter and no currency among them: a bracket or a dash is part of how a number is written.</summary>
    private static string? Tidy(StringBuilder words)
    {
        var text = string.Join(' ', words.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Any(sign => char.IsLetter(sign) || CharUnicodeInfo.GetUnicodeCategory(sign) == UnicodeCategory.CurrencySymbol) ? text : null;
    }
}
