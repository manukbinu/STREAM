using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Administration.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Administration service's persistence and technical services. Intentionally empty until the database
    /// foundation stage adds the DbContext, the outbox and the audit interceptors.
    /// </summary>
    public static IServiceCollection AddAdministrationInfrastructure(this IServiceCollection services) => services;
}
