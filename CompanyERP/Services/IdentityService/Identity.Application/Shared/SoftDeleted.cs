using CompanyERP.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Shared;

/// <summary>
/// Reading deleted rows, by name. The platform hides them with a named query filter, and lifting it must leave every other filter in force; the version of
/// <c>IgnoreQueryFilters</c> that takes no names is banned for that reason. (The same two helpers exist in Common.Infrastructure, which the application layer does
/// not reference; a test requires the filter name here to be the platform's.)
/// </summary>
internal static class SoftDeleted
{
    public const string FilterName = "SoftDelete";

    /// <summary>Live and deleted rows alike.</summary>
    public static IQueryable<TEntity> IncludeDeleted<TEntity>(this IQueryable<TEntity> query)
        where TEntity : class =>
        query.IgnoreQueryFilters([FilterName]);

    /// <summary>Deleted rows only.</summary>
    public static IQueryable<TEntity> OnlyDeleted<TEntity>(this IQueryable<TEntity> query)
        where TEntity : class, ISoftDeletable =>
        query.IgnoreQueryFilters([FilterName]).Where(entity => entity.IsDeleted);
}
