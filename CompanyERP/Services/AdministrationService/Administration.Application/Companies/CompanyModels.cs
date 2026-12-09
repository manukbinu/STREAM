using CompanyERP.Administration.Domain.Companies;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>A company as a row of a list.</summary>
public sealed record CompanySummary(
    long Id,
    string Code,
    string Name,
    string? LegalName,
    string? Email,
    string? Phone,
    string? CountryCode,
    string? TimeZone,
    bool IsActive,
    bool IsDeleted,
    uint Version);

/// <summary>A company in full. <see cref="BranchCount"/> is the number of branches it has that are not deleted.</summary>
public sealed record CompanyDetail(
    long Id,
    string Code,
    string Name,
    string? LegalName,
    string? Email,
    string? Phone,
    string? CountryCode,
    string? TimeZone,
    bool IsActive,
    bool IsDeleted,
    uint Version,
    string? RegistrationNumber,
    string? TaxNumber,
    string? Website,
    string? AddressLine1,
    string? AddressLine2,
    string? City,
    string? State,
    string? PostalCode,
    int BranchCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

/// <summary>
/// What the form of a company sends. Every field is as typed: the entity tidies it (spaces, blanks, capitals) and the validator judges it. The commands
/// that carry it derive from it, so a rule on a field is reported against that field (<c>code</c>, <c>email</c>), which is the name of the form control.
/// </summary>
public record CompanyInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public string? LegalName { get; init; }

    public string? RegistrationNumber { get; init; }

    public string? TaxNumber { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public string? Website { get; init; }

    public string? AddressLine1 { get; init; }

    public string? AddressLine2 { get; init; }

    public string? City { get; init; }

    public string? State { get; init; }

    public string? PostalCode { get; init; }

    public string? CountryCode { get; init; }

    public string? TimeZone { get; init; }

    /// <summary>Whether the company may be worked in. A form that does not say, means a company that is switched on.</summary>
    public bool IsActive { get; init; } = true;
}

/// <summary>The body of a save: the form, and the row version it was based on. A save of a stale version is refused.</summary>
public sealed record UpdateCompanyInput : CompanyInput
{
    public uint? Version { get; init; }
}

internal static class CompanyInputExtensions
{
    public static CompanyProfile ToProfile(this CompanyInput input) => new(
        input.Code ?? string.Empty,
        input.Name ?? string.Empty,
        input.LegalName,
        input.RegistrationNumber,
        input.TaxNumber,
        input.Email,
        input.Phone,
        input.Website,
        input.AddressLine1,
        input.AddressLine2,
        input.City,
        input.State,
        input.PostalCode,
        input.CountryCode,
        input.TimeZone);
}
