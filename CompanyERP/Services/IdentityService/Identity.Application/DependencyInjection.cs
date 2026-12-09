using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Security;
using CompanyERP.Identity.Application.Users;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Identity.Application;

public static class DependencyInjection
{
    /// <summary>Registers every handler and validator of the Identity service, wrapped in the standard decorators.</summary>
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services)
    {
        services.AddScoped<SecuritySnapshotBuilder>();
        services.AddScoped<UserSafeguards>();
        services.AddScoped<UserAccessForms>();
        return services.AddHandlersFromAssembly(AssemblyReference.Assembly);
    }
}
