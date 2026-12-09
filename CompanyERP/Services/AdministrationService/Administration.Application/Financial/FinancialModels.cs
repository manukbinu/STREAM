using CompanyERP.SharedKernel.Organization;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>A financial period as a row of a list (or of the periods of a year). Dates are calendar dates (<c>yyyy-MM-dd</c>); the status is one of Draft, Open, Closed, Locked.</summary>
/// <param name="YearCode">The code of the year the period belongs to.</param>
/// <param name="StatusChangedByName">Who last changed the status, as they were called then.</param>
public sealed record FinancialPeriodSummary(
    long Id,
    long FinancialYearId,
    string YearCode,
    int SequenceNumber,
    string Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    FinancialPeriodStatus Status,
    bool IsActive,
    bool IsDeleted,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedByName,
    uint Version);

/// <summary>A financial period in full: the row of a list, and when it was made and last changed.</summary>
public sealed record FinancialPeriodDetail(
    long Id,
    long FinancialYearId,
    string YearCode,
    int SequenceNumber,
    string Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    FinancialPeriodStatus Status,
    bool IsActive,
    bool IsDeleted,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedByName,
    uint Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

/// <summary>A financial year as a row of a list. <see cref="PeriodCount"/> is the number of its periods that are not deleted.</summary>
public sealed record FinancialYearSummary(
    long Id,
    string Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    FinancialPeriodStatus Status,
    bool IsActive,
    bool IsDeleted,
    int PeriodCount,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedByName,
    uint Version);

/// <summary>A financial year in full: the row of a list, its periods in order, and when it was made and last changed.</summary>
public sealed record FinancialYearDetail(
    long Id,
    string Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    FinancialPeriodStatus Status,
    bool IsActive,
    bool IsDeleted,
    int PeriodCount,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedByName,
    uint Version,
    IReadOnlyList<FinancialPeriodSummary> Periods,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

/// <summary>
/// What the form of a financial year sends. Every field is as typed: the entity tidies it and the validator judges it. There is no company here: a year belongs to
/// the company the person is working in, and nothing a request says can change that. The commands derive from it, so a failure is reported against the field,
/// which is the name of the form control.
/// </summary>
public record FinancialYearInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public DateOnly? StartDate { get; init; }

    public DateOnly? EndDate { get; init; }

    /// <summary>Whether the year is offered in the header. A form that does not say, means a year that is switched on.</summary>
    public bool IsActive { get; init; } = true;
}

/// <summary>The body of a new year: the form, and how its periods are made (<c>monthly</c>, <c>quarterly</c> or <c>none</c>; nothing at all is monthly).</summary>
public sealed record CreateFinancialYearInput : FinancialYearInput
{
    public string? PeriodPattern { get; init; }
}

/// <summary>The body of a save: the form, and the row version it was based on. A save of a stale version is refused.</summary>
public sealed record UpdateFinancialYearInput : FinancialYearInput
{
    public uint? Version { get; init; }
}

/// <summary>What the form of a financial period sends. The year it belongs to is not here: it is named once, when the period is made, and never changes.</summary>
public record FinancialPeriodInput
{
    public int? SequenceNumber { get; init; }

    public string? Code { get; init; }

    public string? Name { get; init; }

    public DateOnly? StartDate { get; init; }

    public DateOnly? EndDate { get; init; }

    /// <summary>Whether the period is offered in the header. A form that does not say, means a period that is switched on.</summary>
    public bool IsActive { get; init; } = true;
}

/// <summary>The body of a new period: the form, and the year it is a period of. A period made without a number is the next one in its year.</summary>
public sealed record CreateFinancialPeriodInput : FinancialPeriodInput
{
    public long? FinancialYearId { get; init; }
}

/// <summary>The body of a save: the form, and the row version it was based on. A save of a stale version is refused.</summary>
public sealed record UpdateFinancialPeriodInput : FinancialPeriodInput
{
    public uint? Version { get; init; }
}

/// <summary>The body of a reopening: why. The reason is kept in the activity log with the entry.</summary>
public sealed record ReopenInput
{
    public string? Reason { get; init; }
}

/// <summary>The four actions of the life cycle that change the status.</summary>
public enum FinancialAction
{
    Open,
    Close,
    Lock,
    Reopen,
}
