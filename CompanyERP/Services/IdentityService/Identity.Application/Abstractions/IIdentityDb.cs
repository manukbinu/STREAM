using CompanyERP.Common.Application.Persistence;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>
/// What Identity's handlers may do with the database: query its tables and save. Handlers depend on this interface, not on the
/// DbContext, so the Application layer stays free of the database provider.
/// </summary>
public interface IIdentityDb : IUnitOfWork
{
    DbSet<User> Users { get; }
}
