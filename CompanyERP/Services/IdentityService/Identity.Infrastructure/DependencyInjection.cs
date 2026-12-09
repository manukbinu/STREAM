using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Identity.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Identity service's persistence and technical services. Intentionally empty until the database
    /// foundation stage adds the DbContext, the outbox and the audit interceptors.
    /// </summary>
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services) => services;
}
