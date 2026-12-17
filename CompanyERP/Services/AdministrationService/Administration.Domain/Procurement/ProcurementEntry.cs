using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// A record of Procurement's basic data: an item, or one of the lists an item picks from (a unit of measure, a product group). Unlike the lists of Operations it
/// belongs to the company, not to a branch, because an RFQ read in one branch must find the unit or the item whichever branch added it. Once something
/// uses it, it is switched off rather than deleted. (A manufacturer is not one of them: it is a supplier of the Manufacturer category, docs/adr/0063.)
/// </summary>
public abstract class ProcurementEntry : CompanyEntity, IHasAuditLabel
{
    /// <summary>Whether the entry is offered in dropdowns. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
    [RecordedByActivity]
    public bool IsActive { get; protected set; }

    public abstract string AuditLabel { get; }

    /// <summary>What the entry is called in a sentence: "Unit of measure".</summary>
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
