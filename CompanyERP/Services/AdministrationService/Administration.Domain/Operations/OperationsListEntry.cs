using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// An entry of one of the lists an Operations record picks from (a payment schedule, a set of terms, a document type). It is made in a
/// branch, and whether the other branches see it is the company's choice (<see cref="OperationsSettings"/>). Once something uses it, it is
/// switched off rather than deleted.
/// </summary>
public abstract class OperationsListEntry : BranchEntity, IHasAuditLabel
{
    /// <summary>Whether the entry is offered in dropdowns. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
    [RecordedByActivity]
    public bool IsActive { get; protected set; }

    public abstract string AuditLabel { get; }

    /// <summary>What the entry is called in a sentence: "Payment schedule".</summary>
    protected abstract string Noun { get; }

    public bool Activate() => ChangeStatus(true);

    public bool Deactivate() => ChangeStatus(false);

    private bool ChangeStatus(bool active)
    {
        if (IsActive == active)
        {
            return false;
        }

        IsActive = active;
        Raise(
            ActivityNames.ChangeStatus,
            $"{(active ? "Activated" : "Deactivated")} {Noun} '{AuditLabel}'",
            oldValues: new { isActive = !active },
            newValues: new { isActive = active });
        return true;
    }
}
