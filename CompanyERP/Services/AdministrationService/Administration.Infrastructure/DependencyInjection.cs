using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.DependencyInjection;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Administration.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Administration's persistence: its DbContext (connection string <c>ConnectionStrings:Administration</c>), the outbox
    /// dispatcher that delivers its activity events, and the database and outbox health checks.
    /// </summary>
    public static IServiceCollection AddAdministrationInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddErpPersistence<AdministrationDbContext>(ServiceNames.Administration, DatabaseSchemas.Administration, "Administration");
        services.AddErpOutbox<AdministrationDbContext>(configuration);
        return services;
    }
}
