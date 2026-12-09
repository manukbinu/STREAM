using CompanyERP.Contracts.Organization;

namespace CompanyERP.Identity.Application.Organization;

/// <summary>The person who made a company or branch, as far as giving them access to it needs to know.</summary>
/// <param name="AccessToTheCompany">The person's access rows for the company the change is about (and none for any other).</param>
public sealed record CreatorState(long UserId, bool IsSystem, bool HasAllCompaniesAccess, IReadOnlyList<ScopeAccess> AccessToTheCompany);

/// <summary>The access rows to add and to remove so that the person who created something can use it.</summary>
public sealed record CreatorAccessPlan(IReadOnlyList<ScopeAccess> Add, IReadOnlyList<ScopeAccess> Remove)
{
    public static CreatorAccessPlan Nothing { get; } = new([], []);

    public bool IsEmpty => Add.Count == 0 && Remove.Count == 0;
}

/// <summary>
/// The rule that the person who creates a company or a branch is given access to it, so that what they have just made does not vanish from their own screens.
/// Only a <see cref="OrgChangeKind.Created"/> event does it; a person who already has what they would be given gets nothing more, so receiving the event again
/// changes nothing; and nobody who needs no row gets one (the system, someone who may use every company).
///
/// <list type="bullet">
/// <item>A company: every branch of it. (A person cannot have had a branch row for a company that did not exist; if one is there anyway it is replaced, so a person
/// has either the one row for the whole company or one row per branch.)</item>
/// <item>A branch: that branch, but only when the person has a list of branches in that company. Someone who has every branch of it already has the new one, and
/// someone with no access to that company is not given the branch of a company they cannot use.</item>
/// </list>
/// </summary>
public static class CreatorAccess
{
    public static CreatorAccessPlan Plan(OrgChangedEvent change, CreatorState? creator)
    {
        if (change.Change != OrgChangeKind.Created || creator is null || creator.IsSystem || creator.HasAllCompaniesAccess)
        {
            return CreatorAccessPlan.Nothing;
        }

        var rows = creator.AccessToTheCompany.Where(row => row.CompanyId == change.CompanyId).ToList();

        if (change.Entity == OrgEntities.Company)
        {
            return rows.Any(row => row.BranchId is null)
                ? CreatorAccessPlan.Nothing
                : new CreatorAccessPlan([new ScopeAccess(change.Id, null)], rows);
        }

        if (rows.Count == 0 || rows.Any(row => row.BranchId is null || row.BranchId == change.Id))
        {
            return CreatorAccessPlan.Nothing;
        }

        return new CreatorAccessPlan([new ScopeAccess(change.CompanyId, change.Id)], []);
    }
}
