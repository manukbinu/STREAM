using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.LoginPage;
using CompanyERP.Administration.Domain.Media;
using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Administration.Domain.Themes;
using CompanyERP.Administration.Domain.WorkingContexts;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace CompanyERP.Administration.Infrastructure.Persistence;

/// <summary>
/// Administration's database: the platform tables every context gets (the outbox), each person's appearance choices and themes, what the organization says about the appearance
/// (its defaults and locks, its themes), the sign-in page and the images it shows, the companies and their branches, the financial years and periods of every company, and what
/// each person last chose to work in. The branch table is the one branch-scoped rows of this service will refer to, and
/// the period table the one period-scoped rows will, and which the posting checks read.
/// Every save notes, in the same transaction, which companies, branches, years and periods it changes and queues the event that tells the destinations that subscribe to
/// them (Identity, for companies and branches; see <see cref="OrgChangeTracking"/>).
/// </summary>
public sealed class AdministrationDbContext(
    DbContextOptions<AdministrationDbContext> options,
    IOrgContext orgContext,
    TimeProvider timeProvider,
    ICurrentUser currentUser,
    IOptions<OutboxOptions> outbox)
    : ErpDbContext(options, orgContext), IAdministrationDb
{
    // Kept in a field of their own: the base class takes the organizational context too, and capturing the parameter would be a second claim on it.
    private readonly IOrgContext _org = orgContext;

    protected override string Schema => DatabaseSchemas.Administration;

    /// <summary>The platform adds the key <c>(id, company_id)</c> to it, which the composite foreign keys of branch-scoped tables refer to.</summary>
    protected override Type BranchEntityType => typeof(Branch);

    /// <summary>The platform adds the key <c>(id, company_id)</c> to it, which the composite foreign keys of period-scoped tables refer to, and reads the period from it when it guards a posting.</summary>
    protected override Type FinancialPeriodEntityType => typeof(FinancialPeriod);

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    public DbSet<AppearancePolicy> AppearancePolicies => Set<AppearancePolicy>();

    public DbSet<Theme> Themes => Set<Theme>();

    public IQueryable<Theme> ThemesIncludingDeleted() => Themes.IncludeDeleted();

    public DbSet<LoginPageSettings> LoginPages => Set<LoginPageSettings>();

    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<Country> Countries => Set<Country>();

    public IQueryable<Country> CountriesIncludingDeleted() => Countries.IncludeDeleted();

    public DbSet<Emirate> Emirates => Set<Emirate>();

    public DbSet<PaymentSchedule> PaymentSchedules => Set<PaymentSchedule>();

    public DbSet<TermsAndConditions> TermsAndConditions => Set<TermsAndConditions>();

    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();

    public DbSet<OperationsSettings> OperationsSettings => Set<OperationsSettings>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();

    public DbSet<CustomerTerm> CustomerTerms => Set<CustomerTerm>();

    public DbSet<CustomerDocument> CustomerDocuments => Set<CustomerDocument>();

    public DbSet<CustomerFile> CustomerFiles => Set<CustomerFile>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<SupplierBankAccount> SupplierBankAccounts => Set<SupplierBankAccount>();

    public DbSet<SupplierContact> SupplierContacts => Set<SupplierContact>();

    public DbSet<SupplierTerm> SupplierTerms => Set<SupplierTerm>();

    public DbSet<SupplierDocument> SupplierDocuments => Set<SupplierDocument>();

    public DbSet<SupplierFile> SupplierFiles => Set<SupplierFile>();

    public DbSet<SupplierManufacturer> SupplierManufacturers => Set<SupplierManufacturer>();

    public DbSet<SupplierProductGroup> SupplierProductGroups => Set<SupplierProductGroup>();

    public DbSet<SupplierCategory> SupplierCategories => Set<SupplierCategory>();

    public IQueryable<SupplierCategory> SupplierCategoriesIncludingDeleted() => SupplierCategories.IncludeDeleted();

    public DbSet<RfqType> RfqTypes => Set<RfqType>();

    public IQueryable<RfqType> RfqTypesIncludingDeleted() => RfqTypes.IncludeDeleted();

    public DbSet<ChargeType> ChargeTypes => Set<ChargeType>();

    public IQueryable<ChargeType> ChargeTypesIncludingDeleted() => ChargeTypes.IncludeDeleted();

    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();

    public IQueryable<UnitOfMeasure> UnitsOfMeasureIncludingDeleted() => UnitsOfMeasure.IncludeDeleted();

    public DbSet<UnitAlias> UnitAliases => Set<UnitAlias>();

    public DbSet<ProductCertificate> ProductCertificates => Set<ProductCertificate>();

    public IQueryable<ProductCertificate> ProductCertificatesIncludingDeleted() => ProductCertificates.IncludeDeleted();

    public DbSet<ProductCertificateGroup> ProductCertificateGroups => Set<ProductCertificateGroup>();

    public DbSet<RfqLineCertificate> RfqLineCertificates => Set<RfqLineCertificate>();

    public DbSet<ProductGroup> ProductGroups => Set<ProductGroup>();

    public IQueryable<ProductGroup> ProductGroupsIncludingDeleted() => ProductGroups.IncludeDeleted();

    public DbSet<ManufacturerAlias> ManufacturerAliases => Set<ManufacturerAlias>();

    public DbSet<Item> Items => Set<Item>();

    public IQueryable<Item> ItemsIncludingDeleted() => Items.IncludeDeleted();

    public DbSet<ItemCustomerCode> ItemCustomerCodes => Set<ItemCustomerCode>();

    public DbSet<ItemSupplier> ItemSuppliers => Set<ItemSupplier>();

    public DbSet<ItemSupplierApproval> ItemSupplierApprovals => Set<ItemSupplierApproval>();

    public DbSet<ItemManufacturer> ItemManufacturers => Set<ItemManufacturer>();

    public DbSet<Rfq> Rfqs => Set<Rfq>();

    public IQueryable<Rfq> RfqsIncludingDeleted() => Rfqs.IncludeDeleted();

    public DbSet<RfqLine> RfqLines => Set<RfqLine>();

    public DbSet<RfqFile> RfqFiles => Set<RfqFile>();

    public DbSet<RfqBid> RfqBids => Set<RfqBid>();

    public DbSet<RfqPrincipal> RfqPrincipals => Set<RfqPrincipal>();

    public DbSet<RfqBidDocument> RfqBidDocuments => Set<RfqBidDocument>();

    public DbSet<RfqEnquiry> RfqEnquiries => Set<RfqEnquiry>();

    public DbSet<RfqEnquiryLine> RfqEnquiryLines => Set<RfqEnquiryLine>();

    public DbSet<RfqEnquiryFile> RfqEnquiryFiles => Set<RfqEnquiryFile>();

    public DbSet<RfqImport> RfqImports => Set<RfqImport>();

    public DbSet<SupplierQuotation> SupplierQuotations => Set<SupplierQuotation>();

    public IQueryable<SupplierQuotation> SupplierQuotationsIncludingDeleted() => SupplierQuotations.IncludeDeleted();

    public DbSet<SupplierQuotationRevision> SupplierQuotationRevisions => Set<SupplierQuotationRevision>();

    public DbSet<SupplierQuotationLine> SupplierQuotationLines => Set<SupplierQuotationLine>();

    public DbSet<SupplierQuotationMail> SupplierQuotationMails => Set<SupplierQuotationMail>();

    public DbSet<SupplierQuotationFile> SupplierQuotationFiles => Set<SupplierQuotationFile>();

    public DbSet<PriceComparison> PriceComparisons => Set<PriceComparison>();

    public IQueryable<PriceComparison> PriceComparisonsIncludingDeleted() => PriceComparisons.IncludeDeleted();

    public DbSet<PriceComparisonRevision> PriceComparisonRevisions => Set<PriceComparisonRevision>();

    public DbSet<PriceComparisonLine> PriceComparisonLines => Set<PriceComparisonLine>();

    public DbSet<PriceComparisonOffer> PriceComparisonOffers => Set<PriceComparisonOffer>();

    public DbSet<CostSheet> CostSheets => Set<CostSheet>();

    public IQueryable<CostSheet> CostSheetsIncludingDeleted() => CostSheets.IncludeDeleted();

    public DbSet<CostSheetRevision> CostSheetRevisions => Set<CostSheetRevision>();

    public DbSet<CostSheetLine> CostSheetLines => Set<CostSheetLine>();

    public DbSet<CostSheetCharge> CostSheetCharges => Set<CostSheetCharge>();

    public DbSet<Proposal> Proposals => Set<Proposal>();

    public IQueryable<Proposal> ProposalsIncludingDeleted() => Proposals.IncludeDeleted();

    public DbSet<ProposalRevision> ProposalRevisions => Set<ProposalRevision>();

    public DbSet<ProposalLine> ProposalLines => Set<ProposalLine>();

    public DbSet<ProposalTerm> ProposalTerms => Set<ProposalTerm>();

    public DbSet<ProposalMail> ProposalMails => Set<ProposalMail>();

    public DbSet<ProposalFile> ProposalFiles => Set<ProposalFile>();

    public DbSet<SupplierReplyInbox> SupplierReplyInboxes => Set<SupplierReplyInbox>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    public DbSet<RfqSettings> RfqSettings => Set<RfqSettings>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationRead> NotificationReads => Set<NotificationRead>();

    public IQueryable<T> AcrossBranches<T>(bool includeDeleted = false)
        where T : BranchEntity =>
        includeDeleted
            ? Set<T>().IgnoreQueryFilters([ErpFilters.Branch, ErpFilters.SoftDelete])
            : Set<T>().IgnoreQueryFilters([ErpFilters.Branch]);

    public DbSet<UserWorkingContext> UserWorkingContexts => Set<UserWorkingContext>();

    public DbSet<FinancialYear> FinancialYears => Set<FinancialYear>();

    public DbSet<FinancialPeriod> FinancialPeriods => Set<FinancialPeriod>();

    public IQueryable<Company> CompaniesIncludingDeleted() => Companies.IncludeDeleted();

    public IQueryable<Branch> BranchesIncludingDeleted() => Branches.IncludeDeleted();

    public IQueryable<Branch> BranchesOf(long companyId) =>
        Branches.IgnoreQueryFilters([ErpFilters.Company]).Where(branch => branch.CompanyId == companyId);

    public IQueryable<FinancialYear> FinancialYearsIncludingDeleted() => FinancialYears.IncludeDeleted();

    public IQueryable<FinancialPeriod> FinancialPeriodsIncludingDeleted() => FinancialPeriods.IncludeDeleted();

    public IQueryable<FinancialYear> FinancialYearsOf(long companyId) =>
        FinancialYears.IgnoreQueryFilters([ErpFilters.Company, ErpFilters.SoftDelete]).Where(year => year.CompanyId == companyId);

    public IQueryable<FinancialPeriod> FinancialPeriodsOf(long companyId) =>
        FinancialPeriods.IgnoreQueryFilters([ErpFilters.Company, ErpFilters.SoftDelete]).Where(period => period.CompanyId == companyId);

    /// <summary>
    /// Queues the change for every destination that is told about this kind of record (<see cref="OutboxOptions.OrgDestinationsFor"/>): Identity hears of companies and
    /// branches, and not of years or periods, unless its configuration says it keeps a copy of them. A change nobody subscribes to is queued for nobody.
    /// </summary>
    public void StageOrgEvent(OrgChangedEvent change)
    {
        var payload = JsonSerializer.Serialize(change, ActivityJson.Options);

        foreach (var destination in outbox.Value.OrgDestinationsFor(change.Entity))
        {
            Set<OutboxMessage>().Add(OutboxMessage.Create(change.EventId, destination, OutboxMessageTypes.OrgChanged, payload, change.OccurredAt));
        }
    }

    /// <summary>The key of the advisory lock that serializes saves of the organization's defaults (a number of this service: no other lock uses it). "ERPOrgDf" in ASCII.</summary>
    private const long OrganizationDefaultsLockKey = 0x4552_504F_7267_4466;

    public async Task LockOrganizationDefaultsAsync(CancellationToken cancellationToken) =>
        _ = await Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({OrganizationDefaultsLockKey})", cancellationToken);

    public async Task LockDocumentNumberAsync(string kind, int year, CancellationToken cancellationToken)
    {
        var company = _org.CompanyId ?? throw new OrgContextNotSetException("A document number is taken in a company.");

        // One lock for each company, kind and year, so only the saves that would give the same number wait for each other. The key is hashed by the database into the lock's number: two keys that
        // happen to share one only wait for each other when they need not, which does no harm. The key is data, never part of the statement.
        var key = $"document-number:{company}:{kind}:{year}";
        _ = await Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    public async Task<bool> LockFinancialYearAsync(long companyId, long yearId, bool exclusive, CancellationToken cancellationToken)
    {
        // The statement is built from the model (schema, table and column names), and the two lock modes are constants of this method. FOR NO KEY UPDATE is what an UPDATE of the
        // row takes, so it waits for, and is waited for by, every other change of the year and by everything that holds it FOR SHARE; unlike FOR UPDATE it does not stand in the
        // way of a period being inserted (whose foreign key takes only a key share), which is what lets a period be made while its year is merely being read.
        var year = Model.FindEntityType(typeof(FinancialYear))!;
        var table = StoreObjectIdentifier.Create(year, StoreObjectType.Table)!.Value;
        var id = year.FindProperty(nameof(FinancialYear.Id))!.GetColumnName(table);
        var company = year.FindProperty(nameof(FinancialYear.CompanyId))!.GetColumnName(table);
        var mode = exclusive ? "FOR NO KEY UPDATE" : "FOR SHARE";

        await Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = Database.GetDbConnection().CreateCommand();
#pragma warning disable CA2100 // the names come from the model and the mode from the line above, never from input
            command.CommandText = $"SELECT \"{id}\" FROM \"{table.Schema}\".\"{table.Name}\" WHERE \"{id}\" = @id AND \"{company}\" = @company {mode}";
#pragma warning restore CA2100
            command.Transaction = Database.CurrentTransaction?.GetDbTransaction();
            AddParameter(command, "id", yearId);
            AddParameter(command, "company", companyId);

            return await command.ExecuteScalarAsync(cancellationToken) is not null;
        }
        finally
        {
            await Database.CloseConnectionAsync();
        }
    }

    private static void AddParameter(System.Data.Common.DbCommand command, string name, long value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        OrgChangeTracking.Stage(this, _org.CompanyId, timeProvider, currentUser);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        OrgChangeTracking.Stage(this, _org.CompanyId, timeProvider, currentUser);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AdministrationDbContext).Assembly);

        // The text function the queries compare and sort with: the database's own lower(), which is built in and so is never created by a migration.
        modelBuilder.HasDbFunction(typeof(SqlText).GetMethod(nameof(SqlText.Lower), [typeof(string)])!).HasName("lower").IsBuiltIn();

        base.OnModelCreating(modelBuilder);
    }
}
