using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Branding;
using CompanyERP.Administration.Infrastructure.ExchangeRates;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Administration.Infrastructure.Media;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.DependencyInjection;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Administration.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Administration's persistence: its DbContext (connection string <c>ConnectionStrings:Administration</c>), the outbox
    /// dispatcher that delivers its activity events, and the database and outbox health checks. Also the settings it reads
    /// (<c>Branding</c>, <c>ExchangeRates</c>) and the place uploaded images are kept (<c>Media:StoragePath</c>), so one registration is all a host needs.
    /// </summary>
    public static IServiceCollection AddAdministrationInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddErpPersistence<AdministrationDbContext>(ServiceNames.Administration, DatabaseSchemas.Administration, "Administration");
        services.AddScoped<IAdministrationDb>(provider => provider.GetRequiredService<AdministrationDbContext>());
        services.AddErpOutbox<AdministrationDbContext>(configuration);

        services.AddSingleton(configuration.GetSection(BrandingSettings.SectionName).Get<BrandingSettings>() ?? new BrandingSettings());

        services.Configure<MediaOptions>(configuration.GetSection(MediaOptions.SectionName));
        services.AddSingleton<IMediaStore, FileMediaStore>();
        services.Configure<FilesOptions>(configuration.GetSection(FilesOptions.SectionName));
        services.AddSingleton<IPrivateFileStore, PrivateFileStore>();
        services.AddSingleton<ISourceDocumentLoader, SourceDocumentLoader>();
        services.AddScoped<IRoleDirectory, IdentityRoleDirectory>();
        services.AddScoped<IMailGateway, IdentityMailGateway>();
        services.AddScoped<IMailboxGateway, IdentityMailboxGateway>();
        services.AddSingleton<IEnquirySheetWriter, EnquirySheetWriter>();
        services.AddSingleton<ITableDocumentWriter, TableDocumentWriter>();
        services.AddSingleton<IProposalDocumentWriter, ProposalDocumentWriter>();

        // The AI reader of a layout nobody built a reader for (docs/adr/0051): it exists only where a key is configured, and the worker does nothing without one.
        services.Configure<RfqAiOptions>(configuration.GetSection(RfqAiOptions.SectionName));
        services.AddSingleton<IAiRfqReader, AnthropicRfqReader>();
        services.AddHostedService<RfqAiReadingWorker>();
        services.AddSingleton<IExportLimits, ExportLimits>();

        // What suppliers answer by mail (docs/adr/0066): read from the organization's mailbox every few minutes, unless another installation is the one that reads it.
        services.Configure<SupplierReplyOptions>(configuration.GetSection(SupplierReplyOptions.SectionName));
        services.AddSingleton<ISupplierReplySettings, SupplierReplySettings>();
        services.AddHostedService<SupplierReplyWorker>();

        services.Configure<ExchangeRateOptions>(configuration.GetSection(ExchangeRateOptions.SectionName));
        services.AddHttpClient(OnlineExchangeRates.ClientName, client => client.Timeout = TimeSpan.FromSeconds(5));
        services.AddSingleton<IExchangeRates, OnlineExchangeRates>();

        return services;
    }
}
