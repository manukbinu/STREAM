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

    // Administration holds the financial periods, so it is the service that checks the period a request names (docs/adr/0016): it belongs to the company, is switched on and is
    // not a draft. The services that hold none check the form of the header and nothing more.
    builder.Services.AddErpWorkingPeriodCheck();

    var app = builder.Build();

    app.UseErpServicePipeline();
    app.MapErpEndpoints();

    app.Run();
});
