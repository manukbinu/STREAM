using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Audit.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Audit service's persistence and technical services. Intentionally empty until the database
    /// foundation stage adds the DbContext, the outbox and the audit interceptors.
    /// </summary>
    public static IServiceCollection AddAuditInfrastructure(this IServiceCollection services) => services;
}
