using CompanyERP.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Common.Infrastructure.Persistence;

public static class QueryableExtensions
{
    /// <summary>
    /// Includes soft-deleted rows. It lifts only the soft-delete filter: company and branch isolation stay in force. (The
    /// parameterless <c>IgnoreQueryFilters()</c> is banned because it would lift those too.)
    /// </summary>
    public static IQueryable<TEntity> IncludeDeleted<TEntity>(this IQueryable<TEntity> query)
        where TEntity : class =>
        query.IgnoreQueryFilters([ErpFilters.SoftDelete]);

    /// <summary>Only soft-deleted rows, for example a recycle-bin screen.</summary>
    public static IQueryable<TEntity> OnlyDeleted<TEntity>(this IQueryable<TEntity> query)
        where TEntity : class, ISoftDeletable =>
        query.IgnoreQueryFilters([ErpFilters.SoftDelete]).Where(entity => entity.IsDeleted);
}
