using CompanyERP.Common.Application.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Audit.Application;

public static class DependencyInjection
{
    /// <summary>Registers every handler and validator of the Audit service, wrapped in the standard decorators.</summary>
    public static IServiceCollection AddAuditApplication(this IServiceCollection services)
    {
        return services.AddHandlersFromAssembly(AssemblyReference.Assembly);
    }
}
