using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>
/// Turns what the AI reader answered into a reading, and does not trust it. The answer is data (JSON of a fixed shape), never instructions; every value that is an identifier a person will rely
/// on (the RFQ number, a material number, a part number, an e-mail address, a quantity) is looked for in the text the server itself took out of the file, and one that is not there is left out
/// and said, because a machine that has not seen a number may still write one. Whatever is read this way is marked to be checked, always.
/// </summary>
public static partial class AiAnswerReader
{
    public const string ReaderName = "AI reader";
    public const int MostLines = 500;

    public static class Codes
    {
        public const string Reader = "ai_read.reader";
        public const string NotInFile = "ai_read.not_in_file";
        public const string Wording = "ai_read.wording";
        public const string Note = "ai_read.note";
        public const string TooManyLines = "ai_read.too_many_lines";
        public const string Unusable = "ai_read.unusable";
    }

    /// <summary>The answer as a reading. A failure is an answer that is not JSON of the expected shape, or that holds no line.</summary>
    public static Result<RfqReading> Read(string answer, IReadOnlyList<SourceDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);

        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(answer);
        }
        catch (JsonException)
        {
            return Error.BusinessRule(Codes.Unusable, "The AI reader's answer could not be understood. Enter the RFQ by hand.");
        }

        using (parsed)
        {
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("lines", out var linesElement) || linesElement.ValueKind != JsonValueKind.Array)
            {
                return Error.BusinessRule(Codes.Unusable, "The AI reader's answer could not be understood. Enter the RFQ by hand.");
            }

            var corpus = new Corpus(documents);
            var warnings = new List<ReadWarning>
            {
                new(Codes.Reader, "The layout of these files is not one the system knows, so they were read by an AI reader. Check every line against the customer's file before you rely on it.", Severity: ReadSeverity.Check),
            };

            var header = new ReadHeader(
                CustomerRfqNumber: Identifier(root, "customerRfqNumber", "the customer's RFQ number", corpus, warnings, line: null),
                RfqDate: Date(Text(root, "rfqDate")),
                Title: Text(root, "title"),
                BuyerName: Text(root, "buyerName"),
                BuyerEmail: Identifier(root, "buyerEmail", "the buyer's e-mail address", corpus, warnings, line: null),
                Currency: Currency(Text(root, "currency")),
                Incoterm: Text(root, "incoterm"),
                IncotermPlace: Text(root, "incotermPlace"),
                ShipTo: Text(root, "shipTo"));

            var lines = new List<ReadLine>();
            var position = 0;
            foreach (var item in linesElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                position++;
                if (lines.Count >= MostLines)
                {
                    continue;
                }

                var description = Text(item, "description");
                if (description is null)
                {
                    warnings.Add(new ReadWarning(Codes.Wording, $"Line {position}: the AI reader gave a line with no description, so it was left out.", position, ReadSeverity.Warning));
                    continue;
                }

                if (!corpus.HasMostWordsOf(description))
                {
                    warnings.Add(new ReadWarning(Codes.Wording, $"Line {position}: the description is not worded like anything in the file. Check it against the customer's file.", position, ReadSeverity.Check));
                }

                var quantity = Quantity(item, "quantity");
                if (quantity is null || !corpus.HasNumber(quantity.Value))
                {
                    warnings.Add(new ReadWarning(Codes.NotInFile, $"Line {position}: the quantity {(quantity is null ? "was not given" : quantity.Value.ToString("0.###", CultureInfo.InvariantCulture))} is not in the file as a number. Check it.", position, ReadSeverity.Check));
                }

                lines.Add(new ReadLine(
                    description,
                    quantity ?? 0,
                    LineReference: Text(item, "lineReference"),
                    MaterialNumber: Identifier(item, "materialNumber", "the material number", corpus, warnings, position),
                    UnitText: Text(item, "unit"),
                    RequiredDate: Date(Text(item, "requiredDate")),
                    Specification: Text(item, "specification"),
                    ManufacturerName: Text(item, "manufacturer"),
                    PartNumber: Identifier(item, "partNumber", "the part number", corpus, warnings, position),
                    Extras: Details(item)));
            }

            if (position > MostLines)
            {
                warnings.Add(new ReadWarning(Codes.TooManyLines, $"The AI reader found {position} lines; the first {MostLines} were kept. Enter the rest by hand.", Severity: ReadSeverity.Warning));
            }

            if (lines.Count == 0)
            {
                return Error.BusinessRule(Codes.Unusable, "The AI reader found no lines in these files. Enter the RFQ by hand.");
            }

            if (root.TryGetProperty("notes", out var notes) && notes.ValueKind == JsonValueKind.Array)
            {
                foreach (var note in notes.EnumerateArray().Where(note => note.ValueKind == JsonValueKind.String).Take(10))
                {
                    var words = Clean(note.GetString());
                    if (words is not null)
                    {
                        warnings.Add(new ReadWarning(Codes.Note, $"The AI reader was unsure: {(words.Length > 300 ? words[..300] : words)}", Severity: ReadSeverity.Check));
                    }
                }
            }

            return new RfqReading(ReaderName, header, lines, warnings, ExpectedLines: null);
        }
    }

    // ---- values -----------------------------------------------------------------------------------------------------------------

    private static string? Clean(string? text)
    {
        var tidy = text is null ? null : WhiteSpace().Replace(text, " ").Trim();
        return string.IsNullOrEmpty(tidy) ? null : tidy;
    }

    private static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? Clean(value.GetString()) : null;

    /// <summary>An identifier: kept only if the file says it, as written (spaces aside). One that is not there is left out and said.</summary>
    private static string? Identifier(JsonElement parent, string name, string what, Corpus corpus, List<ReadWarning> warnings, int? line)
    {
        var text = Text(parent, name);
        if (text is null || corpus.HasIdentifier(text))
        {
            return text;
        }

        warnings.Add(new ReadWarning(
            Codes.NotInFile,
            $"{(line is null ? string.Empty : $"Line {line}: ")}{(line is null ? char.ToUpperInvariant(what[0]) + what[1..] : what)} '{text}' is not in the file as written, so it was left out. Enter it if it is there.",
            line,
            ReadSeverity.Check));
        return null;
    }

    private static decimal? Quantity(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value))
        {
            return null;
        }

        var number = value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDecimal(out var parsed) => parsed,
            JsonValueKind.String when decimal.TryParse(value.GetString()?.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => (decimal?)null,
        };
        return number is > 0 and <= 999_999_999 ? decimal.Round(number.Value, 3) : null;
    }

    private static DateOnly? Date(string? text)
    {
        if (text is null)
        {
            return null;
        }

        string[] formats = ["yyyy-MM-dd", "dd.MM.yyyy", "dd/MM/yyyy", "d MMM yyyy", "d MMMM yyyy"];
        return DateOnly.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    private static string? Currency(string? text)
    {
        var code = text?.Trim().ToUpperInvariant();
        return code is { Length: 3 } && code.All(char.IsAsciiLetter) ? code : null;
    }

    private static List<RfqLineExtra>? Details(JsonElement line)
    {
        if (!line.TryGetProperty("details", out var details) || details.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var extras = new List<RfqLineExtra>();
        foreach (var detail in details.EnumerateArray().Where(detail => detail.ValueKind == JsonValueKind.Object).Take(RfqLine.MaxDetails))
        {
            var label = Text(detail, "label");
            var value = Text(detail, "value");
            if (label is not null && value is not null)
            {
                extras.Add(new RfqLineExtra(label.Length > RfqLine.MaxDetailLabel ? label[..RfqLine.MaxDetailLabel] : label, value.Length > RfqLine.MaxDetailValue ? value[..RfqLine.MaxDetailValue] : value));
            }
        }

        return extras.Count == 0 ? null : extras;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    // ---- the text the server took out of the files ---------------------------------------------------------------------------------

    /// <summary>What the files say, as plain text, to look values up in.</summary>
    private sealed class Corpus
    {
        private readonly string _compact;
        private readonly HashSet<string> _words;
        private readonly string _text;

        public Corpus(IReadOnlyList<SourceDocument> documents)
        {
            var builder = new StringBuilder();
            foreach (var document in documents)
            {
                foreach (var cell in document.Sheets.SelectMany(sheet => sheet.Rows).SelectMany(row => row))
                {
                    builder.Append(cell.Text).Append('\n');
                }

                foreach (var line in document.Pages.SelectMany(page => page.Lines))
                {
                    builder.Append(line).Append('\n');
                }
            }

            _text = builder.ToString();
            _compact = Compact(_text);
            _words = [.. Words(_text)];
        }

        /// <summary>Whether the text is in the files, ignoring case and spaces: an identifier that a PDF breaks across lines or an Excel cell holds with a space is still found.</summary>
        public bool HasIdentifier(string text) => _compact.Contains(Compact(text), StringComparison.Ordinal);

        /// <summary>Whether at least two thirds of the words of the text are words of the files: a description in the reader's own words is not.</summary>
        public bool HasMostWordsOf(string text)
        {
            var words = Words(text).ToList();
            return words.Count == 0 || words.Count(word => _words.Contains(word)) * 3 >= words.Count * 2;
        }

        /// <summary>Whether the number is written in the files (2, 2.0, 2.5), as a number on its own and not as a part of a longer one.</summary>
        public bool HasNumber(decimal number)
        {
            var plain = number.ToString("0.###", CultureInfo.InvariantCulture);
            return Regex.IsMatch(_text, $@"(?<![\d.,]){Regex.Escape(plain)}(?:\.0+)?(?![\d])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2))
                || Regex.IsMatch(_text, $@"(?<![\d.,]){Regex.Escape(plain.Replace('.', ','))}(?![\d])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        }

        private static string Compact(string text) => new([.. text.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]);

        private static IEnumerable<string> Words(string text) =>
            Regex.Split(text.ToUpperInvariant(), @"[^\p{L}\p{N}]+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)).Where(word => word.Length >= 2);
    }
}
