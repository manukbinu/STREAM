using System.Linq.Expressions;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Contracts.Security;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>A branch as a row of a list.</summary>
public sealed record BranchSummary(
    long Id,
    long CompanyId,
    string Code,
    string Name,
    string? Email,
    string? Phone,
    string? City,
    string? CountryCode,
    bool IsActive,
    bool IsDeleted,
    uint Version);

/// <summary>A branch in full.</summary>
public sealed record BranchDetail(
    long Id,
    long CompanyId,
    string Code,
    string Name,
    string? Email,
    string? Phone,
    string? City,
    string? CountryCode,
    bool IsActive,
    bool IsDeleted,
    uint Version,
    string? AddressLine1,
    string? AddressLine2,
    string? State,
    string? PostalCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

/// <summary>
/// What the form of a branch sends. Every field is as typed: the entity tidies it and the validator judges it. There is no company here: a branch belongs
/// to the company the person is working in, and nothing a request says can change that. The commands derive from it, so a failure is reported against the
/// field, which is the name of the form control.
/// </summary>
public record BranchInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public string? AddressLine1 { get; init; }

    public string? AddressLine2 { get; init; }

    public string? City { get; init; }

    public string? State { get; init; }

    public string? PostalCode { get; init; }

    public string? CountryCode { get; init; }

    /// <summary>Whether the branch may be worked in. A form that does not say, means a branch that is switched on.</summary>
    public bool IsActive { get; init; } = true;
}

/// <summary>The body of a save: the form, and the row version it was based on. A save of a stale version is refused.</summary>
public sealed record UpdateBranchInput : BranchInput
{
    public uint? Version { get; init; }
}

internal static class BranchInputExtensions
{
    public static BranchProfile ToProfile(this BranchInput input) => new(
        input.Code ?? string.Empty,
        input.Name ?? string.Empty,
        input.Email,
        input.Phone,
        input.AddressLine1,
        input.AddressLine2,
        input.City,
        input.State,
        input.PostalCode,
        input.CountryCode);
}

internal static class BranchMapping
{
    public const string VersionProperty = "xmin";

    public static readonly Expression<Func<Branch, BranchSummary>> SummaryOf = branch => new BranchSummary(
        branch.Id,
        branch.CompanyId,
        branch.Code,
        branch.Name,
        branch.Email,
        branch.Phone,
        branch.City,
        branch.CountryCode,
        branch.IsActive,
        branch.IsDeleted,
        EF.Property<uint>(branch, VersionProperty));

    public static BranchDetail DetailOf(Branch branch, uint version) => new(
        branch.Id,
        branch.CompanyId,
        branch.Code,
        branch.Name,
        branch.Email,
        branch.Phone,
        branch.City,
        branch.CountryCode,
        branch.IsActive,
        branch.IsDeleted,
        version,
        branch.AddressLine1,
        branch.AddressLine2,
        branch.State,
        branch.PostalCode,
        branch.CreatedAt,
        branch.ModifiedAt);

    public static uint VersionOf(IAdministrationDb db, Branch branch) => db.Entry(branch).Property<uint>(VersionProperty).CurrentValue;

    public static BranchDetail DetailOf(IAdministrationDb db, Branch branch) => DetailOf(branch, VersionOf(db, branch));
}

internal static class BranchVisibility
{
    /// <summary>
    /// The branches of the working company a caller may see: every one, for a person assigned to all of the company's branches; otherwise the ones in the
    /// list they were assigned, in whatever state (a branch that is switched off or deleted stays findable, so it can be switched on or restored).
    /// The query is already limited to the working company, so a list of branches of another company can never widen it.
    /// </summary>
    public static IQueryable<Branch> VisibleTo(this IQueryable<Branch> branches, SecuritySnapshot snapshot, long companyId)
    {
        var scope = snapshot.Scope.FindCompany(companyId);
        if (scope is null)
        {
            return branches.Where(branch => false);
        }

        if (scope.AllBranches)
        {
            return branches;
        }

        var assigned = scope.Branches.Select(branch => branch.BranchId).ToArray();
        return branches.Where(branch => assigned.Contains(branch.Id));
    }
}
