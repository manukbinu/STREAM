namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>How much a person should make of a remark about what was read.</summary>
public enum ReadSeverity
{
    /// <summary>Something that was done for them and is worth knowing.</summary>
    Info = 0,

    /// <summary>Something taken from a guess, a file name or a machine, which they must look at before they rely on it.</summary>
    Check = 1,

    /// <summary>Something that is missing, does not agree, or could not be matched, which they probably have to put right.</summary>
    Warning = 2,
}

/// <summary>A remark about what was read, with a stable code a screen can switch on and, when it is about one line, which.</summary>
public sealed record ReadWarning(string Code, string Message, int? Line = null, ReadSeverity Severity = ReadSeverity.Warning);

/// <summary>What a customer's file says about the RFQ as a whole. Whatever it does not say is null.</summary>
public sealed record ReadHeader(
    string? CustomerRfqNumber = null,
    DateOnly? RfqDate = null,
    string? Title = null,
    string? BuyerName = null,
    string? BuyerEmail = null,
    string? Currency = null,
    string? Incoterm = null,
    string? IncotermPlace = null,
    string? ShipTo = null);

/// <summary>One line of what a customer's file asks for, as the file says it: the unit is still the customer's word, the item is still unknown.</summary>
public sealed record ReadLine(
    string Description,
    decimal Quantity,
    string? LineReference = null,
    string? MaterialNumber = null,
    string? UnitText = null,
    DateOnly? RequiredDate = null,
    string? Specification = null,
    string? ManufacturerName = null,
    string? PartNumber = null,
    IReadOnlyList<RfqLineExtra>? Extras = null);

/// <summary>
/// What a reader made of a file (or of two, merged): which reader, the head, the lines, and everything it wants the person to know. <paramref name="ExpectedLines"/> is how many lines the
/// file itself says it has, when it says; a reader that finds another number says so in a warning.
/// </summary>
public sealed record RfqReading(string Reader, ReadHeader Header, IReadOnlyList<ReadLine> Lines, IReadOnlyList<ReadWarning> Warnings, int? ExpectedLines = null);

/// <summary>Reads one layout of a customer's file. A layout is what a file looks like, not whose it is: other customers send the same SAP forms.</summary>
public interface IRfqLayoutReader
{
    /// <summary>What the layout is called, as the person sees it ("SAP RFQ form").</summary>
    string Name { get; }

    SourceKind Kind { get; }

    /// <summary>Whether the document is of this layout. It looks at the document's own words, never at its file name.</summary>
    bool Recognizes(SourceDocument document);

    /// <summary>Reads a document <see cref="Recognizes"/> said yes to.</summary>
    RfqReading Read(SourceDocument document);
}
