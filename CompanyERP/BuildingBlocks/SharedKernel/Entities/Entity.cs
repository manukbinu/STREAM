namespace CompanyERP.SharedKernel.Entities;

/// <summary>Root of every persisted type: a BIGINT primary key.</summary>
public abstract class Entity
{
    /// <summary>
    /// Generated before the row is inserted (a per-schema sequence, handed out in blocks), so the id is already known when the
    /// activity event for the change is written in the same save. Ids below 1000 are reserved for seeded rows.
    /// </summary>
    public long Id { get; protected set; }
}
