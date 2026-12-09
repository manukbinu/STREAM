using CompanyERP.Common.Web.Hosting;
using CompanyERP.Contracts;
using CompanyERP.Identity.Application;
using CompanyERP.Identity.Infrastructure;
using CompanyERP.Observability;

return ErpLogging.Run(ServiceNames.Identity, () =>
{
    var builder = WebApplication.CreateBuilder(args);

    builder.AddErpDefaults(new ErpServiceInfo(ServiceNames.Identity, "Identity service"));
    builder.Services.AddIdentityApplication();
    builder.Services.AddIdentityInfrastructure(builder.Configuration);

    var app = builder.Build();

    app.UseErpServicePipeline();
    app.MapErpEndpoints();

    app.Run();
});
