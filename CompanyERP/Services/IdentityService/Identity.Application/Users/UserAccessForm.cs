using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Organization;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Users;

/// <summary>A role on the access form: every live role is listed, whether or not the person has it, and whether the caller may give or take it away.</summary>
/// <param name="Assignable">The caller holds every permission the role grants, so they may add or remove it.</param>
public sealed record AccessRole(long Id, string Code, string Name, bool IsSystem, bool IsActive, bool Assigned, bool Assignable);

/// <summary>A branch on the access form.</summary>
/// <param name="Assignable">The caller has this branch themselves (or every branch of its company), so they may give it or take it away.</param>
public sealed record AccessBranch(long Id, string Code, string Name, bool IsActive, bool Assigned, bool Assignable);

/// <summary>A company on the access form: the ones the caller may offer, and any the person has already.</summary>
/// <param name="IsActive">The company is switched on and not deleted. A switched-off company can still be assigned: the access is back when it is switched on.</param>
/// <param name="Assigned">The person has the company (every branch of it, or the branches that are marked).</param>
/// <param name="AllBranches">The person has every branch of the company, branches added later too.</param>
/// <param name="Assignable">The company is in the caller's own scope, so they may work on it; the branches say which of them they may give.</param>
public sealed record AccessCompany(long Id, string Code, string Name, bool IsActive, bool Assigned, bool AllBranches, bool Assignable, IReadOnlyList<AccessBranch> Branches);

/// <summary>
/// Everything the access page of a person shows and changes: their roles, their companies and branches, and where they start. A form model that also says what the
/// caller may offer, so the screen never has to guess. <paramref name="Version"/> is the version of the person's record: the save sends it back, and is refused if
/// anything about the person has changed since (see <see cref="SaveUserAccessCommand"/>).
/// </summary>
/// <param name="HasAllCompanies">The person may use every company (the bootstrap administrator). Their company list below is only information.</param>
public sealed record UserAccess(
    long Version,
    bool HasAllCompanies,
    IReadOnlyList<AccessRole> Roles,
    IReadOnlyList<AccessCompany> Companies,
    long? DefaultCompanyId,
    long? DefaultBranchId);

/// <summary>Builds the access form of a person for the person who is asking.</summary>
internal sealed class UserAccessForms(IIdentityDb db, UserSafeguards safeguards, ICallerSecurity caller)
{
    /// <param name="user">The person, tracked (their version is read from the tracking entry, so it is the one a save of this unit of work leaves).</param>
    public async Task<UserAccess> BuildAsync(User user, CancellationToken cancellationToken)
    {
        var callerScope = safeguards.CallerScope;

        // Roles: every live role, with whether the person has it and whether the caller may give it.
        var roles = await db.Roles.AsNoTracking()
            .OrderBy(role => role.Name).ThenBy(role => role.Id)
            .Select(role => new { role.Id, role.Code, role.Name, role.IsSystem, role.IsActive })
            .ToListAsync(cancellationToken);
        var held = (await db.UserRoles.AsNoTracking().Where(assignment => assignment.UserId == user.Id).Select(assignment => assignment.RoleId).ToListAsync(cancellationToken)).ToHashSet();
        var assignable = RoleAssignability.Assignable(
            await RoleGrantReader.CatalogAsync(db, cancellationToken),
            await RoleGrantReader.ForRolesAsync(db, null, cancellationToken),
            caller.Snapshot);

        var accessRoles = roles
            .Select(role => new AccessRole(role.Id, role.Code, role.Name, role.IsSystem, role.IsActive, held.Contains(role.Id), assignable.Contains(role.Id)))
            .ToList();

        // Companies: what the caller may offer, and whatever the person has.
        var rows = user.HasAllCompaniesAccess
            ? []
            : await db.UserOrgAccess.AsNoTracking()
                .Where(row => row.UserId == user.Id)
                .Select(row => new ScopeAccess(row.OrgCompanyId, row.OrgBranchId))
                .ToListAsync(cancellationToken);

        var mine = rows.Select(row => row.CompanyId).Distinct().ToList();
        var offered = callerScope.Companies.Select(company => company.CompanyId).ToList();

        var companyCopies = callerScope.AllCompanies
            ? await db.OrgCompanies.AsNoTracking().ToListAsync(cancellationToken)
            : await db.OrgCompanies.AsNoTracking().Where(company => offered.Contains(company.Id) || mine.Contains(company.Id)).ToListAsync(cancellationToken);

        var shown = companyCopies.Where(company => !company.IsSourceDeleted || mine.Contains(company.Id)).OrderBy(company => company.Id).ToList();
        var shownIds = shown.Select(company => company.Id).ToList();
        var branchCopies = await db.OrgBranches.AsNoTracking().Where(branch => shownIds.Contains(branch.OrgCompanyId)).ToListAsync(cancellationToken);

        var companies = new List<AccessCompany>(shown.Count);
        foreach (var company in shown)
        {
            var companyRows = rows.Where(row => row.CompanyId == company.Id).ToList();
            var all = user.HasAllCompaniesAccess || companyRows.Any(row => row.BranchId is null);
            var assigned = user.HasAllCompaniesAccess || companyRows.Count > 0;
            var heldBranches = companyRows.Where(row => row.BranchId is not null).Select(row => row.BranchId!.Value).ToHashSet();

            var branches = branchCopies
                .Where(branch => branch.OrgCompanyId == company.Id && (!branch.IsSourceDeleted || heldBranches.Contains(branch.Id)))
                .OrderBy(branch => branch.Id)
                .Select(branch => new AccessBranch(
                    branch.Id,
                    branch.Code,
                    branch.Name,
                    branch.IsUsable,
                    all || heldBranches.Contains(branch.Id),
                    !user.HasAllCompaniesAccess && ScopeRules.CanManageBranch(callerScope, company.Id, branch.Id)))
                .ToList();

            companies.Add(new AccessCompany(
                company.Id,
                company.Code,
                company.Name,
                company.IsUsable,
                assigned,
                all,
                !user.HasAllCompaniesAccess && (callerScope.AllCompanies || callerScope.Contains(company.Id)),
                branches));
        }

        // Where they start: only what is still theirs, so the form never sends back a default that the save would refuse.
        var defaultCompany = companies.FirstOrDefault(company => company.Id == user.DefaultCompanyId && company.Assigned);
        var defaultBranch = defaultCompany?.Branches.FirstOrDefault(branch => branch.Id == user.DefaultBranchId && branch.Assigned);

        return new UserAccess(RowVersion.Of(db, user), user.HasAllCompaniesAccess, accessRoles, companies, defaultCompany?.Id, defaultBranch?.Id);
    }
}
