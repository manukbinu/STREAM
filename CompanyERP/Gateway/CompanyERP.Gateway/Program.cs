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

    // The application's files come before the rate limiter: loading it takes dozens of requests, and a limit is for the API.
    app.UseErpSpa();
    app.UseRateLimiter();

    app.MapGatewayEndpoints();
    app.MapReverseProxy();

    app.Run();
});
