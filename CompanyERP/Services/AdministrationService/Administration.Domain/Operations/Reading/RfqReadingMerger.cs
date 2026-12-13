using System.Globalization;

namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>
/// Puts what two files say about one RFQ together. A customer sends the SAP form (a PDF, with the material numbers and the delivery dates) and the Ariba bid sheet (an Excel workbook, with the
/// delivery terms and the currency) for the same RFQ, and each has what the other lacks. Their lines are paired (by their words and quantities, then by their place), every field is taken from
/// the file that has it, and where both have it and disagree the first file (the form) is used and a warning says what the other said. Nothing that only one file has is lost.
/// </summary>
public static class RfqReadingMerger
{
    /// <summary>Joins two readings of one RFQ. <paramref name="primary"/> wins where they disagree.</summary>
    public static RfqReading Merge(RfqReading primary, RfqReading secondary)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(secondary);

        var warnings = new List<ReadWarning>(primary.Warnings);
        var lines = new List<ReadLine>();
        var mergedPosition = new Dictionary<int, int>();
        var used = new bool[secondary.Lines.Count];

        for (var index = 0; index < primary.Lines.Count; index++)
        {
            var mine = primary.Lines[index];
            var partner = Partner(mine, index, secondary.Lines, used);
            var position = lines.Count + 1;

            if (partner < 0)
            {
                lines.Add(mine);
                continue;
            }

            used[partner] = true;
            mergedPosition[partner + 1] = position;
            lines.Add(Combine(mine, secondary.Lines[partner], position, primary.Reader, secondary.Reader, warnings));
        }

        // What only the second file has is kept, after the rest, and said.
        for (var index = 0; index < secondary.Lines.Count; index++)
        {
            if (used[index])
            {
                continue;
            }

            lines.Add(secondary.Lines[index]);
            mergedPosition[index + 1] = lines.Count;
            warnings.Add(new ReadWarning(
                "rfq_read.line_in_one_file",
                $"Line {lines.Count} ('{Shorten(secondary.Lines[index].Description)}') is in the {secondary.Reader} and not in the {primary.Reader}.",
                lines.Count));
        }

        var header = MergeHeader(primary, secondary, warnings);

        // The second file's remarks about its own lines are about the lines as they are now numbered.
        foreach (var warning in secondary.Warnings)
        {
            if (warning.Code == "rfq_read.number_from_name" && primary.Header.CustomerRfqNumber is not null)
            {
                continue;
            }

            var line = warning.Line is { } own && mergedPosition.TryGetValue(own, out var moved) ? moved : (int?)null;
            warnings.Add(warning with { Line = warning.Line is null ? null : line });
        }

        if (header.Title is not null && primary.Header.Title is null && secondary.Header.Title is not null)
        {
            warnings.Add(new ReadWarning("rfq_read.title_from_name", "The title of the RFQ was taken from the name of a file. Check it.", Severity: ReadSeverity.Check));
        }

        return new RfqReading(
            $"{primary.Reader} + {secondary.Reader}",
            header,
            lines,
            [.. warnings.DistinctBy(warning => (warning.Code, warning.Message, warning.Line))],
            primary.ExpectedLines ?? secondary.ExpectedLines);
    }

    private static int Partner(ReadLine line, int index, IReadOnlyList<ReadLine> others, bool[] used)
    {
        var words = Compare(line.Description);

        // By what it says and how many, then by where it stands (a file may word it another way), then by what it says alone.
        for (var other = 0; other < others.Count; other++)
        {
            if (!used[other] && Compare(others[other].Description) == words && others[other].Quantity == line.Quantity)
            {
                return other;
            }
        }

        if (index < others.Count && !used[index] && others[index].Quantity == line.Quantity)
        {
            return index;
        }

        for (var other = 0; other < others.Count; other++)
        {
            if (!used[other] && Compare(others[other].Description) == words)
            {
                return other;
            }
        }

        return -1;
    }

    private static ReadLine Combine(ReadLine first, ReadLine second, int position, string firstName, string secondName, List<ReadWarning> warnings)
    {
        void Differ(string what, string said, string other)
        {
            warnings.Add(new ReadWarning(
                "rfq_read.disagree",
                $"Line {position}: the {what} is {said} in the {firstName} and {other} in the {secondName}. The {firstName}'s was used.",
                position));
        }

        if (Compare(first.Description) != Compare(second.Description))
        {
            Differ("description", $"'{Shorten(first.Description)}'", $"'{Shorten(second.Description)}'");
        }

        if (first.Quantity != second.Quantity)
        {
            Differ("quantity", Show(first.Quantity), Show(second.Quantity));
        }

        if (first.RequiredDate is { } date && second.RequiredDate is { } otherDate && date != otherDate)
        {
            Differ("delivery date", Show(date), Show(otherDate));
        }

        if (first.PartNumber is { } part && second.PartNumber is { } otherPart && Compare(part) != Compare(otherPart))
        {
            Differ("manufacturer part number", $"'{part}'", $"'{otherPart}'");
        }

        if (first.ManufacturerName is { } maker && second.ManufacturerName is { } otherMaker && Compare(maker) != Compare(otherMaker))
        {
            Differ("manufacturer", $"'{maker}'", $"'{otherMaker}'");
        }

        // The text of the specification: when the two say the same in other characters (a plus sign that one file lost), the one that kept the characters is used.
        var specification = first.Specification;
        if (second.Specification is { } otherSpecification)
        {
            if (specification is null || Compare(specification) == Compare(otherSpecification))
            {
                specification = otherSpecification;
            }
            else
            {
                warnings.Add(new ReadWarning(
                    "rfq_read.disagree",
                    $"Line {position}: the specification in the {firstName} is not the one in the {secondName}. The {firstName}'s was used.",
                    position));
            }
        }

        return first with
        {
            Description = Wording(first.Description, second.Description)!,
            LineReference = first.LineReference ?? second.LineReference,
            MaterialNumber = first.MaterialNumber ?? second.MaterialNumber,
            UnitText = first.UnitText ?? second.UnitText,
            RequiredDate = first.RequiredDate ?? second.RequiredDate,
            Specification = specification,
            ManufacturerName = Wording(first.ManufacturerName, second.ManufacturerName),
            PartNumber = Wording(first.PartNumber, second.PartNumber),
            Extras = UnionOf(first.Extras ?? [], second.Extras ?? []),
        };
    }

    /// <summary>
    /// The words of a field both files may have: the first's, unless the second says the same in other characters (a plus sign or a space that a PDF's text lost), when the one that kept
    /// them is used. A field only one has is that one's.
    /// </summary>
    private static string? Wording(string? first, string? second) =>
        first is null ? second : second is not null && Compare(first) == Compare(second) ? second : first;

    /// <summary>The facts of the first, then those of the second that the first does not have (by label).</summary>
    private static List<RfqLineExtra> UnionOf(IReadOnlyList<RfqLineExtra> first, IReadOnlyList<RfqLineExtra> second)
    {
        var extras = new List<RfqLineExtra>(first);
        foreach (var extra in second)
        {
            if (extras.All(known => !known.Label.Equals(extra.Label, StringComparison.OrdinalIgnoreCase)))
            {
                extras.Add(extra);
            }
        }

        return extras;
    }

    private static ReadHeader MergeHeader(RfqReading primary, RfqReading secondary, List<ReadWarning> warnings)
    {
        var first = primary.Header;
        var second = secondary.Header;

        void Check(string what, string? said, string? other)
        {
            if (said is not null && other is not null && Compare(said) != Compare(other))
            {
                warnings.Add(new ReadWarning(
                    "rfq_read.disagree",
                    $"The {what} is '{said}' in the {primary.Reader} and '{other}' in the {secondary.Reader}. The {primary.Reader}'s was used."));
            }
        }

        Check("RFQ number", first.CustomerRfqNumber, second.CustomerRfqNumber);
        Check("currency", first.Currency, second.Currency);
        Check("incoterm", first.Incoterm, second.Incoterm);

        return new ReadHeader(
            first.CustomerRfqNumber ?? second.CustomerRfqNumber,
            first.RfqDate ?? second.RfqDate,
            first.Title ?? second.Title,
            first.BuyerName ?? second.BuyerName,
            first.BuyerEmail ?? second.BuyerEmail,
            first.Currency ?? second.Currency,
            first.Incoterm ?? second.Incoterm,
            first.IncotermPlace ?? second.IncotermPlace,
            first.ShipTo ?? second.ShipTo);
    }

    /// <summary>The form a text is compared in: its letters and digits in capitals, so that spaces, signs and case are not disagreements.</summary>
    internal static string Compare(string? text) => string.Concat((text ?? string.Empty).Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private static string Shorten(string text) => text.Length <= 60 ? text : text[..57] + "...";

    private static string Show(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Show(DateOnly value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
