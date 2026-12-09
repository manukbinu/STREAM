using CompanyERP.Common.Web.Hosting;
using CompanyERP.Contracts;
using CompanyERP.Gateway;
using CompanyERP.Observability;

return ErpLogging.Run(ServiceNames.Gateway, () =>
{
    var builder = WebApplication.CreateBuilder(args);

    builder.AddErpSerilog(ServiceNames.Gateway);
    builder.Services.AddErpCore(builder.Configuration, new ErpServiceInfo(ServiceNames.Gateway, "API gateway"));
    builder.Services.AddGatewayRateLimiting(builder.Configuration);
    builder.Services.AddGatewayHealth(builder.Configuration);
    builder.Services
        .AddReverseProxy()
        .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

    var app = builder.Build();

    app.UseErpCorePipeline();

    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
    }

    app.UseHttpsRedirection();
    app.UseRateLimiter();

    app.MapGatewayEndpoints();
    app.MapReverseProxy();

    app.Run();
});
