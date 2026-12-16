using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// The numbers by which one manufacturer knows an item: the part number it gives the item (EC2DA) and the model, serial, drawing, position, tag and assembly numbers of the equipment the
/// item is for, as a customer's item text names them. Each is different for each manufacturer, any of them may be empty, and each is at most <see cref="Max"/> characters.
/// </summary>
public sealed record ItemNumbers(
    string? PartNumber = null,
    string? ModelNumber = null,
    string? SerialNumber = null,
    string? DrawingNumber = null,
    string? PositionNumber = null,
    string? TagNumber = null,
    string? AssemblyNumber = null)
{
    public const int Max = 100;

    /// <summary>No numbers at all.</summary>
    public static ItemNumbers None { get; } = new();

    /// <summary>Whether none is given (blank counts as none).</summary>
    public bool IsEmpty => Each().All(number => string.IsNullOrWhiteSpace(number.Value));

    /// <summary>The same numbers tidied: spaces collapsed, a blank one none.</summary>
    public ItemNumbers Tidied() => new(
        ProcurementText.Tidy(PartNumber),
        ProcurementText.Tidy(ModelNumber),
        ProcurementText.Tidy(SerialNumber),
        ProcurementText.Tidy(DrawingNumber),
        ProcurementText.Tidy(PositionNumber),
        ProcurementText.Tidy(TagNumber),
        ProcurementText.Tidy(AssemblyNumber));

    /// <summary>The numbers tidied, and judged: none may be longer than <see cref="Max"/>.</summary>
    /// <exception cref="DomainException">A number is too long. The validators judge it first.</exception>
    public ItemNumbers Checked()
    {
        var clean = Tidied();
        if (clean.Each().Any(number => number.Value is { Length: > Max }))
        {
            throw new DomainException("item.invalid_manufacturer_number", $"A number of a manufacturer can have at most {Max} characters.");
        }

        return clean;
    }

    /// <summary>The numbers that are given, as the log words them: "part EC2DA; model M-1". Nothing of a number that is empty.</summary>
    public string Describe() => string.Join("; ", Each().Where(number => !string.IsNullOrWhiteSpace(number.Value)).Select(number => $"{number.Label} {number.Value}"));

    private IEnumerable<(string Label, string? Value)> Each() =>
    [
        ("part", PartNumber),
        ("model", ModelNumber),
        ("serial", SerialNumber),
        ("drawing", DrawingNumber),
        ("position", PositionNumber),
        ("tag", TagNumber),
        ("assembly", AssemblyNumber),
    ];
}
