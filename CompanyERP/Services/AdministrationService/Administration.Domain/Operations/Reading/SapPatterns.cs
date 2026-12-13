using System.Text.RegularExpressions;

namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>The patterns of the SAP forms, written once for the readers that share them.</summary>
internal static partial class SapPatterns
{
    /// <summary>A label SAP writes before a value (<c>Short Text :INDICATOR</c>). The longer names come first, so "Classification Text" is not read as "Class".</summary>
    [GeneratedRegex(
        @"^(?<key>Short Text|Old Material Number|PO Material Text|Purchase Order Text|Basic Data Text|Classification Text|Class|Characteristics|MPN Text|Manufacturer Part Number|Manufacturer number|OEM Part Number|OEM Model Number|OEM Serial Number|Drawing Number|Position Number|Tag Number|Assembly Number)\s*:(?<value>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000)]
    public static partial Regex Marker();

    [GeneratedRegex(@"^MPN Details\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex MpnDetails();

    /// <summary>The heading above the plant and the store a line is for.</summary>
    [GeneratedRegex(@"^Agreement\s*/\s*LineNo\.?\s+Plant Description", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex PlantHeader();

    /// <summary>A characteristic: its name, up to the first colon, and its value.</summary>
    [GeneratedRegex(@"^(?<label>[^:]+?)\s*:(?<value>.*)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Characteristic();

    /// <summary>The number of a manufacturer as SAP writes it: the customer's own number for it, a dash and its name (<c>0020019327 -COMEM</c>).</summary>
    [GeneratedRegex(@"^\d+\s*-\s*(?<name>.+)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex ManufacturerNumber();

    /// <summary>A line of the table of an RFQ form: the line, the material number, the quantity, the unit, the prices, and the delivery date.</summary>
    [GeneratedRegex(
        @"^(?<ref>\d{5})\s+(?<material>\d{5,})\s+(?<qty>\d[\d.,]*)\s+(?<unit>[A-Za-z][A-Za-z0-9%/.-]*)(?:\s+[\d.,]+)*?(?:\s+(?<date>\d{2}\.\d{2}\.\d{4}))?\s*$",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000)]
    public static partial Regex ItemRow();

    [GeneratedRegex(@"^DATE\s*:\s*(?<date>\d{2}\.\d{2}\.\d{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex HeadDate();

    [GeneratedRegex(@"^RFQ Number\s*:?\s*(?<number>\S+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex HeadNumber();

    [GeneratedRegex(@"Total number of line items\s*:\s*(?<count>\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex TotalLines();

    [GeneratedRegex(@"[\w.+'-]+@[\w-]+(?:\.[\w-]+)+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Email();

    /// <summary>The answer to "TPI applicable?" that SAP writes after the buyer's name.</summary>
    [GeneratedRegex(@"^(?<name>.*?)\s+(?:YES|NO)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex NameWithTpi();

    /// <summary>The number of an RFQ and what follows it in a file's name (<c>RFQ 6000158172-TRANSFORMERS - RFQ</c>).</summary>
    [GeneratedRegex(@"RFQ[\s_-]*(?<number>\d{5,})(?:[\s_.-]+(?<rest>.+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex FileName();
}
