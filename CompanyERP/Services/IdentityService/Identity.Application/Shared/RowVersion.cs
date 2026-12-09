using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Shared;

/// <summary>
/// The version of a record, as the screens see it: PostgreSQL's own row version (<c>xmin</c>), which changes every time the row is written. A form carries it back with
/// its changes, and a change made to an older version is refused (409 <c>conflict.stale_record</c>) instead of silently overwriting what someone else did.
/// </summary>
internal static class RowVersion
{
    /// <summary>The name of the shadow property the platform maps to <c>xmin</c> on every table.</summary>
    public const string Property = "xmin";

    /// <summary>The version of a record this unit of work has read or written.</summary>
    public static long Of<TEntity>(IIdentityDb db, TEntity entity)
        where TEntity : class =>
        db.Entry(entity).Property<uint>(Property).CurrentValue;

    /// <summary>
    /// Whether the version the caller holds is still the record's. A version outside the range of a row version can only be an old or invented one: it is stale too.
    /// </summary>
    public static bool IsCurrent<TEntity>(IIdentityDb db, TEntity entity, long version)
        where TEntity : class =>
        version is >= 0 and <= uint.MaxValue && Of(db, entity) == version;

    public static Error Stale => Error.Conflict("conflict.stale_record", "The record was changed by someone else. Reload it and try again.");
}
