using CompanyERP.Common.Web.Hosting;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts;
using CompanyERP.Administration.Application;
using CompanyERP.Administration.Infrastructure;
using CompanyERP.Observability;

return ErpLogging.Run(ServiceNames.Administration, () =>
{
    var builder = WebApplication.CreateBuilder(args);

    builder.AddErpDefaults(new ErpServiceInfo(ServiceNames.Administration, "Administration service"));
    builder.Services.AddAdministrationApplication();
    builder.Services.AddAdministrationInfrastructure(builder.Configuration);
    builder.Services.AddErpRemoteSecurity(builder.Configuration);

    var app = builder.Build();

    app.UseErpServicePipeline();
    app.MapErpEndpoints();

    app.Run();
});
