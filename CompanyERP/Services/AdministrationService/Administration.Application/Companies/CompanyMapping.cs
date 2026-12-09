using System.Linq.Expressions;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Contracts.Security;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

internal static class CompanyMapping
{
    /// <summary>The row version is PostgreSQL's <c>xmin</c>: a shadow property of every entity, read by name.</summary>
    public const string VersionProperty = "xmin";

    /// <summary>A row of a list, read straight from the database: only the columns it shows, and the version.</summary>
    public static readonly Expression<Func<Company, CompanySummary>> SummaryOf = company => new CompanySummary(
        company.Id,
        company.Code,
        company.Name,
        company.LegalName,
        company.Email,
        company.Phone,
        company.CountryCode,
        company.TimeZone,
        company.IsActive,
        company.IsDeleted,
        EF.Property<uint>(company, VersionProperty));

    public static CompanyDetail DetailOf(Company company, uint version, int branchCount) => new(
        company.Id,
        company.Code,
        company.Name,
        company.LegalName,
        company.Email,
        company.Phone,
        company.CountryCode,
        company.TimeZone,
        company.IsActive,
        company.IsDeleted,
        version,
        company.RegistrationNumber,
        company.TaxNumber,
        company.Website,
        company.AddressLine1,
        company.AddressLine2,
        company.City,
        company.State,
        company.PostalCode,
        branchCount,
        company.CreatedAt,
        company.ModifiedAt);

    /// <summary>The row version the entity has in memory: what it was read at, or what the last save of it gave it.</summary>
    public static uint VersionOf(IAdministrationDb db, Company company) => db.Entry(company).Property<uint>(VersionProperty).CurrentValue;

    /// <summary>A company's detail as it stands now, with the number of branches it has.</summary>
    public static async Task<CompanyDetail> DetailAsync(IAdministrationDb db, Company company, CancellationToken cancellationToken) =>
        DetailOf(company, VersionOf(db, company), await db.BranchesOf(company.Id).CountAsync(cancellationToken));
}

internal static class CompanyVisibility
{
    /// <summary>
    /// The companies a caller may see: every one, for a person who may use every company; otherwise the ones in their scope, in whatever state (a company
    /// that is switched off or deleted stays findable, so it can be switched on or restored), and the ones they made themselves. The last is what
    /// lets a person who creates a company see it at once, before Identity has heard of it and put it in their scope.
    /// </summary>
    public static IQueryable<Company> VisibleTo(this IQueryable<Company> companies, SecuritySnapshot snapshot)
    {
        if (snapshot.Scope.AllCompanies)
        {
            return companies;
        }

        var inScope = snapshot.Scope.Companies.Select(company => company.CompanyId).ToArray();
        var userId = snapshot.UserId;
        return companies.Where(company => inScope.Contains(company.Id) || company.CreatedBy == userId);
    }
}
