using CompanyERP.Common.Infrastructure.DependencyInjection;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Identity.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Identity's persistence: its DbContext (connection string <c>ConnectionStrings:Identity</c>), the outbox dispatcher that
    /// delivers its activity events, and the database and outbox health checks.
    /// </summary>
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddErpPersistence<IdentityDbContext>(ServiceNames.Identity, DatabaseSchemas.Identity, "Identity");
        services.AddScoped<IIdentityDb>(provider => provider.GetRequiredService<IdentityDbContext>());
        services.AddErpOutbox<IdentityDbContext>(configuration);
        return services;
    }
}
