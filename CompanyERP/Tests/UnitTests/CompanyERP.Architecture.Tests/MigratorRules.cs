using CompanyERP.Administration.Infrastructure;
using CompanyERP.Audit.Infrastructure;
using CompanyERP.Identity.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CompanyERP.Architecture.Tests;

/// <summary>
/// The migrator (Tools/CompanyERP.DbMigrator) loads the Infrastructure of every service and no other layer of it. So whatever is registered there must be possible to make on its own: a worker that needs
/// something of the Application layer asks for it when it runs, never in its constructor. In Development a host checks that as it is built, and the migrator would not start.
/// </summary>
public sealed class MigratorRules
{
    [Fact]
    public void Everything_the_migrator_loads_can_be_made_without_the_other_layers_of_the_services()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }));

        // Nothing is connected to: the host is built, never started.
        foreach (var name in new[] { "Identity", "Administration", "Audit" })
        {
            builder.Configuration[$"ConnectionStrings:{name}"] = "Host=nowhere.invalid;Database=none;Username=nobody";
        }

        builder.Services.AddIdentityInfrastructure(builder.Configuration);
        builder.Services.AddAdministrationInfrastructure(builder.Configuration);
        builder.Services.AddAuditInfrastructure();

        Should.NotThrow(() => builder.Build().Dispose());
    }
}
