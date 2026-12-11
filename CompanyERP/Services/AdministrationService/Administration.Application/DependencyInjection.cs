using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Administration.Application;

public static class DependencyInjection
{
    /// <summary>Registers every handler and validator of the Administration service, wrapped in the standard decorators.</summary>
    public static IServiceCollection AddAdministrationApplication(this IServiceCollection services) =>
        services.AddHandlersFromAssembly(AssemblyReference.Assembly)
            .AddScoped<BranchReach>()
            .AddScoped<CustomerRows>()
            .AddScoped<SupplierRows>();
}
