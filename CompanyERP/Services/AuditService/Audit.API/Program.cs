using CompanyERP.Common.Web.Hosting;
using CompanyERP.Contracts;
using CompanyERP.Audit.Application;
using CompanyERP.Audit.Infrastructure;
using CompanyERP.Observability;

return ErpLogging.Run(ServiceNames.Audit, () =>
{
    var builder = WebApplication.CreateBuilder(args);

    builder.AddErpDefaults(new ErpServiceInfo(ServiceNames.Audit, "Audit service"));
    builder.Services.AddAuditApplication();
    builder.Services.AddAuditInfrastructure();

    var app = builder.Build();

    app.UseErpServicePipeline();
    app.MapErpEndpoints();

    app.Run();
});
