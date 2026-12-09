using CompanyERP.Common.Web.Hosting;
using CompanyERP.Contracts;
using CompanyERP.Identity.API;
using CompanyERP.Identity.Application;
using CompanyERP.Identity.Infrastructure;
using CompanyERP.Observability;

return ErpLogging.Run(ServiceNames.Identity, () =>
{
    var builder = WebApplication.CreateBuilder(args);

    builder.AddErpDefaults(new ErpServiceInfo(ServiceNames.Identity, "Identity service"));
    builder.Services.AddIdentityApplication();
    builder.Services.AddIdentityInfrastructure(builder.Configuration);
    builder.Services.AddIdentityApi(builder.Configuration);

    var app = builder.Build();

    // The rate limiter sits after routing (it reads each endpoint's limit) and before authentication (so a flood is stopped cheaply).
    app.UseErpServicePipeline(beforeSecurity: pipeline => pipeline.UseRateLimiter());
    app.MapErpEndpoints();

    app.Run();
});
