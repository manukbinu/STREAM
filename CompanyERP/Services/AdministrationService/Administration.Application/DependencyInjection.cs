using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Application.Organization;
using CompanyERP.Administration.Application.Procurement;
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
            .AddScoped<SupplierRows>()
            .AddScoped<ItemRows>()
            .AddScoped<ItemFactory>()
            .AddScoped<SupplierResolver>()
            .AddScoped<DocumentNumberService>()
            .AddScoped<RfqRows>()
            .AddScoped<RfqBidRows>()
            .AddScoped<RfqCreator>()
            .AddScoped<RfqDetails>()
            .AddScoped<Notifier>()
            .AddScoped<RfqLineMatcher>()
            .AddScoped<EnquiryPlanner>()
            .AddScoped<EnquiryLetterhead>()
            .AddScoped<QuotationLoader>()
            .AddScoped<QuotationSheets>()
            .AddScoped<QuotationAnswers>()
            .AddScoped<SupplierQuotationMaker>()
            .AddScoped<SupplierQuotationDetails>()
            .AddScoped<SheetPrices>()
            .AddScoped<ComparisonLoader>()
            .AddScoped<ComparisonWriter>()
            .AddScoped<PriceComparisonDetails>()
            .AddScoped<RecordChain>()
            .AddScoped<CostSheetLoader>()
            .AddScoped<CostSheetWriter>()
            .AddScoped<CostSheetDetails>()
            .AddScoped<ProposalLoader>()
            .AddScoped<ProposalScreening>()
            .AddScoped<ProposalStarts>()
            .AddScoped<ProposalWriter>()
            .AddScoped<ProposalDocuments>()
            .AddScoped<ProposalDetails>()
            .AddScoped<ProposalRelease>()
            .AddScoped<ProposalRounds>()
            .AddScoped<ReplyFactsLoader>()
            .AddScoped<SupplierReplyFiling>()
            .AddScoped<ProposalReplyFiling>()
            .AddScoped<SupplierReplyIntake>()
            .AddScoped<SupplierReplyStatusReader>()
            .AddSingleton<ISupplierReplyReader, SupplierReplyReader>()
            .AddScoped<Exports.ExportLetterhead>()
            .AddScoped<Exports.IListExportSource, Exports.UnitsExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.ProductGroupsExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.ProductCertificatesExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.ItemsExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.RfqsExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.SuppliersExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.SupplierQuotationsExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.PriceComparisonsExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.CostSheetsExportSource>()
            .AddScoped<Exports.IListExportSource, Exports.ProposalsExportSource>();
}
