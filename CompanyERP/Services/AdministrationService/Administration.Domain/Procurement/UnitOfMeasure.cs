using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// A unit things are counted or measured in: <c>EA</c> (each), <c>KG</c>, <c>M</c>. The other names a customer or a supplier calls it by (Pieces, PCS) are its aliases, rows
/// of their own that name it, so that a customer's RFQ saying "Pieces" finds the unit. A change to them is written in the log as a change of the unit.
/// </summary>
[ActivityScope("Procurement", "Basic")]
public sealed class UnitOfMeasure : ProcurementEntry
{
    public const int MaxCode = 10;
    public const int MaxName = 100;

    private UnitOfMeasure()
    {
    }

    public string Code { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>Goes up when only the aliases change, so that the row's version moves with them.</summary>
    [OperationalData]
    public int Revision { get; private set; }

    public override string AuditLabel => Name;

    protected override string Noun => "Unit of measure";

    /// <summary>A unit code is 1 to <see cref="MaxCode"/> letters, digits, hyphens or underscores.</summary>
    public static bool IsCode(string? value)
    {
        var code = OrgText.CleanRequired(value);
        return code.Length is >= 1 and <= MaxCode && code.All(character => character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_');
    }

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static UnitOfMeasure Create(string code, string name, bool isActive = true)
    {
        var unit = new UnitOfMeasure { IsActive = isActive };
        unit.Update(code, name);
        return unit;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string code, string name)
    {
        var cleanCode = OrgText.CleanRequired(code);
        var cleanName = ProcurementText.TidyRequired(name);

        if (!IsCode(cleanCode))
        {
            throw new DomainException("unit_of_measure.invalid_code", $"A unit of measure code is 1 to {MaxCode} letters, digits, hyphens or underscores.");
        }

        if (cleanName.Length is 0 or > MaxName)
        {
            throw new DomainException("unit_of_measure.invalid_name", $"A unit of measure needs a name of at most {MaxName} characters.");
        }

        Code = cleanCode;
        NormalizedCode = OrgText.NormalizeCode(cleanCode);
        Name = cleanName;
        NormalizedName = ProcurementText.Normalize(cleanName);
    }

    /// <summary>Says in the log what changed among the rows that belong to the unit, and moves its version.</summary>
    public void RecordRelatedChange(string description, object? oldValues, object? newValues)
    {
        Revision++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }
}

/// <summary>Another name for a unit of measure. Changes are logged as changes of the unit.</summary>
[NotAudited]
public sealed class UnitAlias : CompanyEntity
{
    private UnitAlias()
    {
    }

    public long UnitOfMeasureId { get; private set; }

    public string Alias { get; private set; } = string.Empty;

    public string NormalizedAlias { get; private set; } = string.Empty;

    public static UnitAlias Create(UnitOfMeasure unit, string alias) => new()
    {
        UnitOfMeasureId = unit.Id,
        CompanyId = unit.CompanyId,
        Alias = ProcurementText.TidyRequired(alias),
        NormalizedAlias = ProcurementText.Normalize(alias),
    };
}
