using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Audit.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.DependencyInjection;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Audit.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// The Audit service's persistence: the activity log's DbContext (connection string <c>ConnectionStrings:Audit</c>, a role
    /// that can only insert and select) and the store that appends events idempotently. No outbox: it only receives events.
    /// </summary>
    public static IServiceCollection AddAuditInfrastructure(this IServiceCollection services)
    {
        services.AddErpPersistence<AuditDbContext>(ServiceNames.Audit, DatabaseSchemas.Activity, "Audit");
        services.AddScoped<IActivityLogStore, ActivityLogStore>();
        services.AddScoped<IAuditDb>(provider => provider.GetRequiredService<AuditDbContext>());
        services.AddScoped<ISourceStatusStore, SourceStatusStore>();
        return services;
    }
}
