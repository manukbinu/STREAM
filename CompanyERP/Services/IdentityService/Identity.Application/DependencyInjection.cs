using CompanyERP.Common.Application.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Identity.Application;

public static class DependencyInjection
{
    /// <summary>Registers every handler and validator of the Identity service, wrapped in the standard decorators.</summary>
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services) =>
        services.AddHandlersFromAssembly(AssemblyReference.Assembly);
}
