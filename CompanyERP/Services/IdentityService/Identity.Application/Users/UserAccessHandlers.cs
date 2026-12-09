using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Organization;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Organization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Users;

/// <summary>The access page of a person: their roles, companies and branches, where they start, and what the caller may change.</summary>
public sealed record GetUserAccessQuery(long Id) : IQuery<UserAccess>;

internal sealed class GetUserAccessHandler(IIdentityDb db, UserAccessForms forms) : IHandler<GetUserAccessQuery, UserAccess>
{
    public async Task<Result<UserAccess>> HandleAsync(GetUserAccessQuery request, CancellationToken cancellationToken)
    {
        // Tracked, so that the version on the form is read from the same place a save would check it.
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == request.Id, cancellationToken);

        // The platform's own identity has no roles and no companies: there is nothing to show.
        return user is null || user.IsSystem ? UserErrors.NotFound : await forms.BuildAsync(user, cancellationToken);
    }
}

/// <summary>
/// Saves the access page of a person: their roles, their companies and branches, and where they start. One transaction, and it answers with the page as it now is.
///
/// <list type="bullet">
/// <item><b>The version.</b> <paramref name="Version"/> is the one the page was read at: the version of the person's record. If the person has changed since (their access,
/// their roles, their name, whether they are switched on, anything written to their record) the save is refused, 409 <c>conflict.stale_record</c>, and nothing is
/// written. A save that changes something writes the person's record too, even when only their roles or companies change, so that every change to their access
/// moves their version: two people saving the same page cannot both win. A save that changes nothing writes nothing, and the version stays.</item>
/// <item><b>What may be changed.</b> Only what the caller may give: a role whose every permission they hold, a company or branch they have themselves. Anything else is
/// kept exactly as it is, and a request that adds or removes it is refused (403). The rules are <see cref="AccessPlanner"/>'s.</item>
/// <item><b>The last administrator.</b> The last active System Administrator cannot lose the role.</item>
/// <item><b>The record.</b> Roles and companies each raise one activity against the person, only when they changed.</item>
/// </list>
/// </summary>
/// <param name="RoleIds">Every role the person is to have. Null (not sent) is refused: it would take them all away.</param>
/// <param name="Companies">Every company the person is to have, and which of its branches. Null (not sent) is refused for the same reason.</param>
public sealed record SaveUserAccessCommand(
    long Id,
    long? Version,
    IReadOnlyList<long>? RoleIds,
    IReadOnlyList<AccessCompanyRequest>? Companies,
    long? DefaultCompanyId,
    long? DefaultBranchId) : ICommand<UserAccess>;

internal sealed class SaveUserAccessCommandValidator : AbstractValidator<SaveUserAccessCommand>
{
    private const int MaxEntries = 1000;

    public SaveUserAccessCommandValidator()
    {
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version the page was read at.");

        RuleFor(command => command.RoleIds)
            .NotNull().WithMessage("Send the roles the person has, empty if they have none.")
            .Must(ids => ids is null || ids.Count <= MaxEntries).WithMessage($"Send at most {MaxEntries} roles.");

        RuleFor(command => command.Companies)
            .NotNull().WithMessage("Send the companies the person has, empty if they have none.")
            .Must(companies => companies is null || companies.Count <= MaxEntries).WithMessage($"Send at most {MaxEntries} companies.");

        RuleForEach(command => command.Companies).NotNull().WithMessage("Each company needs its id and its branches.");
    }
}

internal sealed class SaveUserAccessHandler(
    IIdentityDb db,
    UserSafeguards safeguards,
    UserAccessForms forms,
    ICallerSecurity caller)
    : IHandler<SaveUserAccessCommand, UserAccess>
{
    public async Task<Result<UserAccess>> HandleAsync(SaveUserAccessCommand command, CancellationToken cancellationToken)
    {
        var loaded = await safeguards.LoadForChangeAsync(command.Id, includeDeleted: false, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var user = loaded.Value;
        if (!RowVersion.IsCurrent(db, user, command.Version!.Value))
        {
            return RowVersion.Stale;
        }

        // The database is told the version too: a save that lands between this look and the commit is refused by the row itself.
        db.Entry(user).Property<uint>(RowVersion.Property).OriginalValue = (uint)command.Version.Value;

        // What there is now.
        var liveRoles = await db.Roles.AsNoTracking().Select(role => new { role.Id, role.Code, role.Name }).ToListAsync(cancellationToken);
        var heldRoles = await db.UserRoles.Where(assignment => assignment.UserId == user.Id).ToListAsync(cancellationToken);
        var liveRoleIds = liveRoles.Select(role => role.Id).ToHashSet();
        var currentRoleIds = heldRoles.Where(assignment => liveRoleIds.Contains(assignment.RoleId)).Select(assignment => assignment.RoleId).ToHashSet();

        var currentRows = user.HasAllCompaniesAccess
            ? []
            : await db.UserOrgAccess.Where(row => row.UserId == user.Id).ToListAsync(cancellationToken);
        var currentAccess = currentRows.Select(row => new ScopeAccess(row.OrgCompanyId, row.OrgBranchId)).ToList();

        var requested = command.Companies ?? [];
        var wantedCompanyIds = requested.Select(entry => entry.CompanyId)
            .Concat(currentAccess.Select(row => row.CompanyId))
            .Concat(new[] { command.DefaultCompanyId, user.DefaultCompanyId }.OfType<long>())
            .Distinct()
            .ToList();

        var companyCopies = user.HasAllCompaniesAccess
            ? await db.OrgCompanies.AsNoTracking().ToListAsync(cancellationToken)
            : await db.OrgCompanies.AsNoTracking().Where(company => wantedCompanyIds.Contains(company.Id)).ToListAsync(cancellationToken);
        var copyIds = companyCopies.Select(company => company.Id).ToList();
        var branchCopies = await db.OrgBranches.AsNoTracking().Where(branch => copyIds.Contains(branch.OrgCompanyId)).ToListAsync(cancellationToken);

        var assignable = RoleAssignability.Assignable(
            await RoleGrantReader.CatalogAsync(db, cancellationToken),
            await RoleGrantReader.ForRolesAsync(db, null, cancellationToken),
            caller.Snapshot);

        var planned = AccessPlanner.Plan(new AccessPlanInput(
            safeguards.CallerScope,
            assignable,
            liveRoleIds,
            currentRoleIds,
            user.HasAllCompaniesAccess,
            currentAccess,
            user.DefaultCompanyId,
            user.DefaultBranchId,
            [.. companyCopies.Select(company => new ScopeCompany(company.Id, company.IsActive, company.IsSourceDeleted))],
            [.. branchCopies.Select(branch => new ScopeBranch(branch.Id, branch.OrgCompanyId, branch.IsActive, branch.IsSourceDeleted))],
            command.RoleIds ?? [],
            requested,
            command.DefaultCompanyId,
            command.DefaultBranchId));
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        if (plan.IsEmpty)
        {
            return await forms.BuildAsync(user, cancellationToken);
        }

        var administrator = liveRoles.FirstOrDefault(role => role.Code == SystemRoles.SystemAdministrator);
        if (administrator is not null
            && plan.RolesToRemove.Contains(administrator.Id)
            && await safeguards.IsLastActiveAdministratorAsync(user.Id, cancellationToken))
        {
            return UserErrors.LastAdministrator;
        }

        // Roles.
        foreach (var roleId in plan.RolesToAdd)
        {
            db.UserRoles.Add(UserRole.Create(user.Id, roleId));
        }

        foreach (var assignment in heldRoles.Where(assignment => plan.RolesToRemove.Contains(assignment.RoleId)))
        {
            db.UserRoles.Remove(assignment);
        }

        // Companies and branches.
        foreach (var row in currentRows.Where(row => plan.AccessToRemove.Contains(new ScopeAccess(row.OrgCompanyId, row.OrgBranchId))))
        {
            db.UserOrgAccess.Remove(row);
        }

        foreach (var add in plan.AccessToAdd)
        {
            db.UserOrgAccess.Add(add.BranchId is null ? UserOrgAccess.ToCompany(user.Id, add.CompanyId) : UserOrgAccess.ToBranch(user.Id, add.CompanyId, add.BranchId.Value));
        }

        // The record of what changed: one activity for the roles and one for the companies, each only if it changed.
        var names = await AccessDescription.NamesAsync(db, currentAccess.Concat(plan.AccessAfter), [command.DefaultCompanyId, user.DefaultCompanyId], cancellationToken);
        if (plan.RolesChange)
        {
            RecordRoles(user, plan, liveRoles.ToDictionary(role => role.Id, role => (role.Code, role.Name)), currentRoleIds);
        }

        if (plan.AccessChanges || plan.DefaultsChange)
        {
            var changed = user.ChangeAccess(
                plan.DefaultCompanyId,
                plan.DefaultBranchId,
                $"Changed the companies and branches of '{user.Username}'",
                AccessDescription.Of(currentAccess, user.DefaultCompanyId, user.DefaultBranchId, names),
                AccessDescription.Of(plan.AccessAfter, plan.DefaultCompanyId, plan.DefaultBranchId, names));
            if (changed.IsFailure)
            {
                return changed.Error;
            }
        }

        // Whatever changed, the person's own record is written: that is what moves its version, so a page read before this save cannot be saved over it.
        db.Entry(user).Property(candidate => candidate.DefaultCompanyId).IsModified = true;

        await db.SaveChangesAsync(cancellationToken);
        return await forms.BuildAsync(user, cancellationToken);
    }

    private static void RecordRoles(User user, AccessPlan plan, Dictionary<long, (string Code, string Name)> roles, IReadOnlySet<long> before)
    {
        object Describe(IEnumerable<long> ids) => new
        {
            roles = ids.Where(roles.ContainsKey).Order().Select(id => new { id, code = roles[id].Code, name = roles[id].Name }).ToList(),
        };

        string Names(IEnumerable<long> ids) => string.Join(", ", ids.Where(roles.ContainsKey).Select(id => roles[id].Name));

        var parts = new List<string>();
        if (plan.RolesToAdd.Count > 0)
        {
            parts.Add($"added {Names(plan.RolesToAdd)}");
        }

        if (plan.RolesToRemove.Count > 0)
        {
            parts.Add($"removed {Names(plan.RolesToRemove)}");
        }

        user.RecordRoleChange($"Changed the roles of '{user.Username}' ({string.Join("; ", parts)})", Describe(before), Describe(plan.RoleIdsAfter));
    }
}

/// <summary>What the activity log says about a person's access: the companies and branches by name, not only by id.</summary>
internal static class AccessDescription
{
    public sealed record Names(IReadOnlyDictionary<long, (string Code, string Name)> Companies, IReadOnlyDictionary<long, (string Code, string Name)> Branches);

    public static async Task<Names> NamesAsync(IIdentityDb db, IEnumerable<ScopeAccess> rows, IEnumerable<long?> defaultCompanies, CancellationToken cancellationToken)
    {
        var all = rows.ToList();
        var companyIds = all.Select(row => row.CompanyId).Concat(defaultCompanies.OfType<long>()).Distinct().ToList();
        var branchIds = all.Where(row => row.BranchId is not null).Select(row => row.BranchId!.Value).Distinct().ToList();

        var companies = await db.OrgCompanies.AsNoTracking().Where(company => companyIds.Contains(company.Id)).Select(company => new { company.Id, company.Code, company.Name }).ToListAsync(cancellationToken);
        var branches = await db.OrgBranches.AsNoTracking().Where(branch => branchIds.Contains(branch.Id)).Select(branch => new { branch.Id, branch.Code, branch.Name }).ToListAsync(cancellationToken);

        return new Names(
            companies.ToDictionary(company => company.Id, company => (company.Code, company.Name)),
            branches.ToDictionary(branch => branch.Id, branch => (branch.Code, branch.Name)));
    }

    /// <summary>The access as it is written into an activity: each company with whether the person has every branch, and the branches they have.</summary>
    public static object Of(IEnumerable<ScopeAccess> rows, long? defaultCompanyId, long? defaultBranchId, Names names) => new
    {
        companies = rows
            .GroupBy(row => row.CompanyId)
            .OrderBy(group => group.Key)
            .Select(group => new
            {
                id = group.Key,
                code = names.Companies.TryGetValue(group.Key, out var company) ? company.Code : null,
                name = company.Name,
                allBranches = group.Any(row => row.BranchId is null),
                branches = group
                    .Where(row => row.BranchId is not null)
                    .OrderBy(row => row.BranchId)
                    .Select(row => new
                    {
                        id = row.BranchId!.Value,
                        code = names.Branches.TryGetValue(row.BranchId!.Value, out var branch) ? branch.Code : null,
                        name = branch.Name,
                    })
                    .ToList(),
            })
            .ToList(),
        defaultCompanyId,
        defaultBranchId,
    };
}
