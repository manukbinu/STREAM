using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Organization;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Users;

/// <summary>One company of a person's access as the form sends it: every branch of it, or the branches listed.</summary>
public sealed record AccessCompanyRequest(long CompanyId, bool AllBranches, IReadOnlyList<long>? BranchIds);

/// <summary>Everything the plan of an access change depends on, read beforehand, so deciding it needs no database.</summary>
/// <param name="Caller">The caller's own scope: what they may give and take away.</param>
/// <param name="AssignableRoleIds">The roles the caller may give or take away (they hold everything the role grants).</param>
/// <param name="LiveRoleIds">Every role that exists and is not deleted.</param>
/// <param name="CurrentRoleIds">The roles the person holds now (live ones).</param>
/// <param name="TargetHasAllCompanies">The person has every company: their company list is not edited, only their roles and defaults.</param>
/// <param name="CurrentAccess">The person's access rows now.</param>
/// <param name="Companies">The copies of the companies that matter: those named in the request, those the person has, and every one for a person who has them all.</param>
/// <param name="Branches">The copies of the branches of those companies.</param>
public sealed record AccessPlanInput(
    OrgScope Caller,
    IReadOnlySet<long> AssignableRoleIds,
    IReadOnlySet<long> LiveRoleIds,
    IReadOnlySet<long> CurrentRoleIds,
    bool TargetHasAllCompanies,
    IReadOnlyList<ScopeAccess> CurrentAccess,
    long? CurrentDefaultCompanyId,
    long? CurrentDefaultBranchId,
    IReadOnlyList<ScopeCompany> Companies,
    IReadOnlyList<ScopeBranch> Branches,
    IReadOnlyList<long> RequestedRoleIds,
    IReadOnlyList<AccessCompanyRequest> RequestedCompanies,
    long? RequestedDefaultCompanyId,
    long? RequestedDefaultBranchId);

/// <summary>What saving the access form changes: the roles and access rows to add and to remove, and the defaults.</summary>
public sealed record AccessPlan(
    IReadOnlyList<long> RolesToAdd,
    IReadOnlyList<long> RolesToRemove,
    IReadOnlyList<ScopeAccess> AccessToAdd,
    IReadOnlyList<ScopeAccess> AccessToRemove,
    IReadOnlyList<long> RoleIdsAfter,
    IReadOnlyList<ScopeAccess> AccessAfter,
    long? DefaultCompanyId,
    long? DefaultBranchId)
{
    public bool RolesChange => RolesToAdd.Count > 0 || RolesToRemove.Count > 0;

    public bool AccessChanges => AccessToAdd.Count > 0 || AccessToRemove.Count > 0;

    public bool DefaultsChange { get; init; }

    /// <summary>Nothing would be written: the form was saved as it was.</summary>
    public bool IsEmpty => !RolesChange && !AccessChanges && !DefaultsChange;
}

/// <summary>
/// Decides what saving a person's access does. The save replaces the person's roles and companies, but only within what the caller may touch: a role or a piece of
/// access the caller may not manage is kept exactly as it is, and a request that adds it or takes it away is refused (403), because it is somebody else's decision, or
/// would give more than the caller has. A pure function of what was read, so every rule is tested without a database.
///
/// <list type="number">
/// <item>The request is checked on its own terms first (a role or company that does not exist, a company listed twice, no branch chosen, a branch that is not the
/// company's): those are 400 or 422, whoever asks.</item>
/// <item>Then what it changes is compared with what the caller may manage: roles they hold everything of, and companies and branches they have themselves (a whole company
/// only if they have every branch of it).</item>
/// <item>Then the defaults, which must be among what the person has once the change is made.</item>
/// </list>
/// A company with every branch ignores any branch ids sent with it. For a person who has every company the list of companies is not edited at all.
/// </summary>
public static class AccessPlanner
{
    public const string RoleExceedsYourPermissions = "access.role_exceeds_your_permissions";
    public const string OutsideYourScope = "access.outside_your_scope";
    public const string BranchNotInCompany = "access.branch_not_in_company";
    public const string NoBranches = "access.no_branches";
    public const string InvalidDefault = "access.invalid_default";

    public static Result<AccessPlan> Plan(AccessPlanInput input)
    {
        var requestedRoles = input.RequestedRoleIds.ToHashSet();
        var unknownRole = requestedRoles.Where(id => !input.LiveRoleIds.Contains(id)).Order().Cast<long?>().FirstOrDefault();
        if (unknownRole is { } missing)
        {
            return FieldErrors.Invalid("roleIds", $"Role {missing} does not exist.");
        }

        var wanted = new List<ScopeAccess>();
        if (!input.TargetHasAllCompanies)
        {
            var read = ReadCompanies(input);
            if (read.IsFailure)
            {
                return read.Error;
            }

            wanted = read.Value;
        }

        var rolesToAdd = requestedRoles.Except(input.CurrentRoleIds).Order().ToList();
        var rolesToRemove = input.CurrentRoleIds.Except(requestedRoles).Order().ToList();
        if (rolesToAdd.Concat(rolesToRemove).Any(id => !input.AssignableRoleIds.Contains(id)))
        {
            return Error.Forbidden(
                RoleExceedsYourPermissions,
                "You cannot give or take away a role that grants something you do not hold yourself. Send it exactly as it is.");
        }

        var current = input.CurrentAccess.ToHashSet();
        var accessAfter = input.TargetHasAllCompanies ? [.. input.CurrentAccess] : wanted;
        var accessToAdd = input.TargetHasAllCompanies ? [] : accessAfter.Where(row => !current.Contains(row)).ToList();
        var accessToRemove = input.TargetHasAllCompanies ? [] : current.Where(row => !accessAfter.Contains(row)).OrderBy(row => row.CompanyId).ThenBy(row => row.BranchId).ToList();

        if (accessToAdd.Concat(accessToRemove).Any(row => !ScopeRules.CanManage(input.Caller, row.CompanyId, row.BranchId)))
        {
            return Error.Forbidden(
                OutsideYourScope,
                "You cannot give or take away access to a company or branch that is not yours. Send it exactly as it is.");
        }

        var defaults = CheckDefaults(input, accessAfter);
        if (defaults.IsFailure)
        {
            return defaults.Error;
        }

        var (defaultCompanyId, defaultBranchId) = defaults.Value;
        return new AccessPlan(rolesToAdd, rolesToRemove, accessToAdd, accessToRemove, [.. requestedRoles.Order()], accessAfter, defaultCompanyId, defaultBranchId)
        {
            DefaultsChange = defaultCompanyId != input.CurrentDefaultCompanyId || defaultBranchId != input.CurrentDefaultBranchId,
        };
    }

    /// <summary>The access rows the request asks for, or why it cannot be so.</summary>
    private static Result<List<ScopeAccess>> ReadCompanies(AccessPlanInput input)
    {
        var wanted = new List<ScopeAccess>();
        var seen = new HashSet<long>();

        for (var index = 0; index < input.RequestedCompanies.Count; index++)
        {
            var entry = input.RequestedCompanies[index];
            var field = $"companies[{index}]";

            if (!seen.Add(entry.CompanyId))
            {
                return FieldErrors.Invalid($"{field}.companyId", "List each company once.");
            }

            // A company deleted at its source cannot be given, but one the person already has is theirs until someone takes it away.
            var company = input.Companies.FirstOrDefault(candidate => candidate.Id == entry.CompanyId);
            if (company is null || (company.IsSourceDeleted && !input.CurrentAccess.Any(row => row.CompanyId == entry.CompanyId)))
            {
                return FieldErrors.Invalid($"{field}.companyId", "That company does not exist.");
            }

            if (entry.AllBranches)
            {
                wanted.Add(new ScopeAccess(entry.CompanyId, null));
                continue;
            }

            var branchIds = (entry.BranchIds ?? []).Distinct().ToList();
            if (branchIds.Count == 0)
            {
                return new Error(NoBranches, "Choose at least one branch, or all of them.", ErrorType.BusinessRule, FieldErrors.On($"{field}.branchIds", "Choose at least one branch, or all of them."));
            }

            foreach (var branchId in branchIds)
            {
                var branch = input.Branches.FirstOrDefault(candidate => candidate.Id == branchId && candidate.CompanyId == entry.CompanyId);
                var held = input.CurrentAccess.Contains(new ScopeAccess(entry.CompanyId, branchId));
                if (branch is null || (branch.IsSourceDeleted && !held))
                {
                    return new Error(BranchNotInCompany, "A branch you chose is not one of that company's.", ErrorType.BusinessRule, FieldErrors.On($"{field}.branchIds", $"Branch {branchId} is not a branch of that company."));
                }

                wanted.Add(new ScopeAccess(entry.CompanyId, branchId));
            }
        }

        return wanted;
    }

    /// <summary>The defaults must be one of the person's companies (switched off or not), and the branch one of that company's that they have.</summary>
    private static Result<(long? Company, long? Branch)> CheckDefaults(AccessPlanInput input, IReadOnlyList<ScopeAccess> accessAfter)
    {
        var company = input.RequestedDefaultCompanyId;
        var branch = input.RequestedDefaultBranchId;

        if (company is null && branch is null)
        {
            return (null, null);
        }

        if (company is null)
        {
            return Invalid("defaultBranchId", "Choose the company the default branch belongs to.");
        }

        var has = input.TargetHasAllCompanies
            ? input.Companies.Any(candidate => candidate.Id == company && !candidate.IsSourceDeleted)
            : accessAfter.Any(row => row.CompanyId == company);
        if (!has)
        {
            return Invalid("defaultCompanyId", "The default company must be one of the person's companies.");
        }

        if (branch is not null)
        {
            var wholeCompany = input.TargetHasAllCompanies || accessAfter.Any(row => row.CompanyId == company && row.BranchId is null);
            var hasBranch = wholeCompany
                ? input.Branches.Any(candidate => candidate.Id == branch && candidate.CompanyId == company && !candidate.IsSourceDeleted)
                : accessAfter.Any(row => row.CompanyId == company && row.BranchId == branch);

            if (!hasBranch)
            {
                return Invalid("defaultBranchId", "The default branch must be one of that company's branches that the person has.");
            }
        }

        return (company, branch);
    }

    private static Error Invalid(string field, string message) =>
        new(InvalidDefault, message, ErrorType.BusinessRule, FieldErrors.On(field, message));
}
