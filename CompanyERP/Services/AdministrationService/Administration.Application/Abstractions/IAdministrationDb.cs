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
using CompanyERP.Common.Application.Persistence;
using CompanyERP.Contracts.Organization;
using CompanyERP.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>
/// What Administration's handlers may do with the database: query its tables and save. Handlers depend on this interface, not on the
/// DbContext, so the Application layer stays free of the database provider.
/// </summary>
public interface IAdministrationDb : IUnitOfWork
{
    /// <summary>Lets a handler throw away unsaved work, for example before trying again after a concurrent change.</summary>
    ChangeTracker ChangeTracker { get; }

    DbSet<UserPreference> UserPreferences { get; }

    /// <summary>What the organization says about each appearance setting (its default and whether people may change it), one live row per setting it says something about.</summary>
    DbSet<AppearancePolicy> AppearancePolicies { get; }

    /// <summary>The themes that exist: every person's own and the organization's. Who may read which is decided by the handler, not by a filter.</summary>
    DbSet<Theme> Themes { get; }

    /// <summary>Every theme, the deleted ones included: what a deleted theme is looked at and brought back through.</summary>
    IQueryable<Theme> ThemesIncludingDeleted();

    /// <summary>What the sign-in page says and shows: at most one live row, for the whole organization.</summary>
    DbSet<LoginPageSettings> LoginPages { get; }

    /// <summary>The uploaded images that are in use. Their files are in the media folder, under the names the rows give.</summary>
    DbSet<MediaAsset> MediaAssets { get; }

    /// <summary>The companies not deleted. Global master data: there is no company filter, and who may <em>see</em> a company is decided by the handler.</summary>
    DbSet<Company> Companies { get; }

    /// <summary>The countries not deleted. Global master data.</summary>
    DbSet<Country> Countries { get; }

    /// <summary>Every country, deleted ones included.</summary>
    IQueryable<Country> CountriesIncludingDeleted();

    /// <summary>The seven emirates. Global reference data.</summary>
    DbSet<Emirate> Emirates { get; }

    /// <summary>The payment schedules of the working company that the selected branch added. To read what a person may see, use <c>BranchReach</c>.</summary>
    DbSet<PaymentSchedule> PaymentSchedules { get; }

    /// <summary>The terms and conditions, as <see cref="PaymentSchedules"/>.</summary>
    DbSet<TermsAndConditions> TermsAndConditions { get; }

    /// <summary>The document types, as <see cref="PaymentSchedules"/>.</summary>
    DbSet<DocumentType> DocumentTypes { get; }

    /// <summary>What the working company keeps branch-wise: at most one live row.</summary>
    DbSet<OperationsSettings> OperationsSettings { get; }

    /// <summary>The customers of the working company that the selected branch added. To read what a person may see, use <c>BranchReach</c>.</summary>
    DbSet<Customer> Customers { get; }

    /// <summary>The points of contact of the working company's customers.</summary>
    DbSet<CustomerContact> CustomerContacts { get; }

    /// <summary>Which terms apply to which customer.</summary>
    DbSet<CustomerTerm> CustomerTerms { get; }

    /// <summary>The documents kept with customers.</summary>
    DbSet<CustomerDocument> CustomerDocuments { get; }

    /// <summary>The uploaded files of customers, attached or not yet.</summary>
    DbSet<CustomerFile> CustomerFiles { get; }

    /// <summary>The suppliers of the working company that the selected branch added. To read what a person may see, use <c>BranchReach</c>.</summary>
    DbSet<Supplier> Suppliers { get; }

    /// <summary>The bank accounts of the working company's suppliers.</summary>
    DbSet<SupplierBankAccount> SupplierBankAccounts { get; }

    /// <summary>The points of contact of the working company's suppliers.</summary>
    DbSet<SupplierContact> SupplierContacts { get; }

    /// <summary>Which terms apply to which supplier.</summary>
    DbSet<SupplierTerm> SupplierTerms { get; }

    /// <summary>The documents kept with suppliers.</summary>
    DbSet<SupplierDocument> SupplierDocuments { get; }

    /// <summary>The uploaded files of suppliers, attached or not yet.</summary>
    DbSet<SupplierFile> SupplierFiles { get; }

    /// <summary>The manufacturers each supplier deals in: the other makes it sells, apart from its own when it is a manufacturer itself.</summary>
    DbSet<SupplierManufacturer> SupplierManufacturers { get; }

    /// <summary>The main groups and sub groups each supplier deals in.</summary>
    DbSet<SupplierProductGroup> SupplierProductGroups { get; }

    // Procurement's basic data belongs to the working company, not to a branch, so a handler reads it as it is: no branch to reach through, and the company filter is the platform's.

    /// <summary>The units of measure of the working company, not deleted.</summary>
    DbSet<UnitOfMeasure> UnitsOfMeasure { get; }

    /// <summary>Every unit of measure of the working company, deleted ones included.</summary>
    IQueryable<UnitOfMeasure> UnitsOfMeasureIncludingDeleted();

    /// <summary>The other names of the units of measure.</summary>
    DbSet<UnitAlias> UnitAliases { get; }

    /// <summary>The product certificates of the working company, not deleted.</summary>
    DbSet<ProductCertificate> ProductCertificates { get; }

    /// <summary>Every product certificate of the working company, deleted ones included.</summary>
    IQueryable<ProductCertificate> ProductCertificatesIncludingDeleted();

    /// <summary>The main groups and sub groups each product certificate is for.</summary>
    DbSet<ProductCertificateGroup> ProductCertificateGroups { get; }

    /// <summary>The certificates the lines of the RFQs ask for. Read them with their line.</summary>
    DbSet<RfqLineCertificate> RfqLineCertificates { get; }

    /// <summary>The product groups of the working company (main groups, sub groups and product groups), not deleted.</summary>
    DbSet<ProductGroup> ProductGroups { get; }

    /// <summary>Every product group of the working company, deleted ones included.</summary>
    IQueryable<ProductGroup> ProductGroupsIncludingDeleted();

    /// <summary>
    /// The other names of the manufacturers. A manufacturer is a supplier of the Manufacturer category (docs/adr/0063): <c>ManufacturerId</c> is the supplier's id. To read the manufacturers themselves
    /// use <c>Manufacturers.Query</c>.
    /// </summary>
    DbSet<ManufacturerAlias> ManufacturerAliases { get; }

    /// <summary>The items of the working company, not deleted.</summary>
    DbSet<Item> Items { get; }

    /// <summary>Every item of the working company, deleted ones included.</summary>
    IQueryable<Item> ItemsIncludingDeleted();

    /// <summary>The numbers customers call the items by.</summary>
    DbSet<ItemCustomerCode> ItemCustomerCodes { get; }

    /// <summary>The suppliers named for each item.</summary>
    DbSet<ItemSupplier> ItemSuppliers { get; }

    /// <summary>What each supplier named for an item is approved for there: a manufacturer's goods, or its own make.</summary>
    DbSet<ItemSupplierApproval> ItemSupplierApprovals { get; }

    /// <summary>The manufacturers each item may come from (a list of its own), each with the numbers it knows the item by.</summary>
    DbSet<ItemManufacturer> ItemManufacturers { get; }

    /// <summary>
    /// The RFQs of the working company that the selected branch made, or with no branch selected the ones of the branches the person may use: the platform's own branch filter, with no
    /// reach beyond it. To see the RFQs of every branch (to know whether an item is used, say) use <see cref="AcrossBranches{T}"/>.
    /// </summary>
    DbSet<Rfq> Rfqs { get; }

    /// <summary>The supplier categories of the working company (a company list, not a branch's), not deleted.</summary>
    DbSet<SupplierCategory> SupplierCategories { get; }

    /// <summary>Every supplier category of the working company, deleted ones included.</summary>
    IQueryable<SupplierCategory> SupplierCategoriesIncludingDeleted();

    /// <summary>The RFQ types of the working company (a company list, not a branch's), not deleted.</summary>
    DbSet<RfqType> RfqTypes { get; }

    /// <summary>Every RFQ type of the working company, deleted ones included.</summary>
    IQueryable<RfqType> RfqTypesIncludingDeleted();

    /// <summary>The kinds of charges on a cost sheet of the working company (a company list, not a branch's), not deleted.</summary>
    DbSet<ChargeType> ChargeTypes { get; }

    /// <summary>Every charge type of the working company, deleted ones included.</summary>
    IQueryable<ChargeType> ChargeTypesIncludingDeleted();

    /// <summary>Every RFQ the person's branches made, deleted ones included. Only the soft-delete filter is lifted: the branch and the company stay as they are.</summary>
    IQueryable<Rfq> RfqsIncludingDeleted();

    /// <summary>The lines of the working company's RFQs.</summary>
    DbSet<RfqLine> RfqLines { get; }

    /// <summary>The uploaded files of RFQs, attached or not yet.</summary>
    DbSet<RfqFile> RfqFiles { get; }

    /// <summary>The answers of the working company's RFQs' bids (docs/adr/0059): at most one live row for an RFQ.</summary>
    DbSet<RfqBid> RfqBids { get; }

    /// <summary>The principal's part of the bids: at most one live row for an RFQ. Read and changed only by whoever holds the right to the principal's documents.</summary>
    DbSet<RfqPrincipal> RfqPrincipals { get; }

    /// <summary>The documents of the bids, with their files, attached to an RFQ or not yet. A principal's are read only by whoever holds the right to them.</summary>
    DbSet<RfqBidDocument> RfqBidDocuments { get; }

    DbSet<RfqEnquiry> RfqEnquiries { get; }

    DbSet<RfqEnquiryLine> RfqEnquiryLines { get; }

    DbSet<RfqEnquiryFile> RfqEnquiryFiles { get; }

    /// <summary>The readings of customers' files into RFQs, of the branches the person works in (the platform's branch filter, like the RFQs they made).</summary>
    DbSet<RfqImport> RfqImports { get; }

    /// <summary>
    /// What suppliers quote for the working company's RFQs (docs/adr/0067), of the branches the person works in: the platform's branch filter, like the RFQs they are for.
    /// </summary>
    DbSet<SupplierQuotation> SupplierQuotations { get; }

    /// <summary>Every supplier quotation of the person's branches, deleted ones included.</summary>
    IQueryable<SupplierQuotation> SupplierQuotationsIncludingDeleted();

    /// <summary>The versions of the supplier quotations. Read them, and what follows, with their quotation.</summary>
    DbSet<SupplierQuotationRevision> SupplierQuotationRevisions { get; }

    /// <summary>The items of the versions, with what the supplier answers.</summary>
    DbSet<SupplierQuotationLine> SupplierQuotationLines { get; }

    /// <summary>The mails of the supplier quotations, received and sent.</summary>
    DbSet<SupplierQuotationMail> SupplierQuotationMails { get; }

    /// <summary>The files of the supplier quotations, and the ones uploaded for one and not saved yet.</summary>
    DbSet<SupplierQuotationFile> SupplierQuotationFiles { get; }

    /// <summary>
    /// The suppliers' prices for the working company's RFQs side by side (docs/adr/0069), of the branches the person works in: the platform's branch filter, like the RFQs they are for.
    /// </summary>
    DbSet<PriceComparison> PriceComparisons { get; }

    /// <summary>Every price comparison of the person's branches, deleted ones included.</summary>
    IQueryable<PriceComparison> PriceComparisonsIncludingDeleted();

    /// <summary>The versions of the price comparisons. Read them, and what follows, with their comparison.</summary>
    DbSet<PriceComparisonRevision> PriceComparisonRevisions { get; }

    /// <summary>The items of the versions, with what a person decided about each.</summary>
    DbSet<PriceComparisonLine> PriceComparisonLines { get; }

    /// <summary>What the suppliers offered for the items, as it stood when the comparison was completed. A draft has none.</summary>
    DbSet<PriceComparisonOffer> PriceComparisonOffers { get; }

    /// <summary>What the customers are asked for the items of the working company's RFQs (docs/adr/0070), of the branches the person works in: the platform's branch filter, like the RFQs they are for.</summary>
    DbSet<CostSheet> CostSheets { get; }

    /// <summary>Every cost sheet of the person's branches, deleted ones included.</summary>
    IQueryable<CostSheet> CostSheetsIncludingDeleted();

    /// <summary>The versions of the cost sheets. Read them, and what follows, with their cost sheet.</summary>
    DbSet<CostSheetRevision> CostSheetRevisions { get; }

    /// <summary>The items of the versions, as they stood when the sheet was submitted. One that can be changed has none.</summary>
    DbSet<CostSheetLine> CostSheetLines { get; }

    /// <summary>The charges of the versions: for the whole RFQ, and for single items.</summary>
    DbSet<CostSheetCharge> CostSheetCharges { get; }

    /// <summary>What the customers of the RFQs are offered (docs/adr/0071), of the branches the person works in (the platform's branch filter, like the RFQs).</summary>
    DbSet<Proposal> Proposals { get; }

    /// <summary>Every proposal of the person's branches, deleted ones included.</summary>
    IQueryable<Proposal> ProposalsIncludingDeleted();

    /// <summary>The versions of the proposals. Read them, and what follows, with their proposal.</summary>
    DbSet<ProposalRevision> ProposalRevisions { get; }

    /// <summary>The items of the versions, as the customer was sent them. One that has not been sent has none.</summary>
    DbSet<ProposalLine> ProposalLines { get; }

    /// <summary>The terms and conditions of the versions.</summary>
    DbSet<ProposalTerm> ProposalTerms { get; }

    /// <summary>The mails of the proposals, received and sent.</summary>
    DbSet<ProposalMail> ProposalMails { get; }

    /// <summary>The files of the proposals: as they were sent, what came with a mail, what a person put in, and uploads that belong to none yet.</summary>
    DbSet<ProposalFile> ProposalFiles { get; }

    /// <summary>Where the reading of the suppliers' replies stands: at most one live row, for the whole organization.</summary>
    DbSet<SupplierReplyInbox> SupplierReplyInboxes { get; }

    /// <summary>The running numbers of the working company's documents.</summary>
    DbSet<DocumentSequence> DocumentSequences { get; }

    /// <summary>What the working company has chosen about its RFQs: at most one live row.</summary>
    DbSet<RfqSettings> RfqSettings { get; }

    /// <summary>
    /// What people are told in the application, of every company: a notification belongs to no company's filter, so a handler that reads them limits itself to the person (what is addressed to
    /// them, or to a role they hold) and to where they may work.
    /// </summary>
    DbSet<Notification> Notifications { get; }

    /// <summary>Which notifications each person has read.</summary>
    DbSet<NotificationRead> NotificationReads { get; }

    /// <summary>
    /// The rows of a branch-scoped table that every branch of the working company added. Only the branch filter is lifted, by name (and the
    /// soft-delete one when asked): another company's rows stay out of reach. Which of them a person may see is <c>BranchReach</c>'s to say.
    /// </summary>
    IQueryable<T> AcrossBranches<T>(bool includeDeleted = false)
        where T : BranchEntity;

    /// <summary>The branches of the working company, not deleted. Reading it with no working company is refused by the platform.</summary>
    DbSet<Branch> Branches { get; }

    /// <summary>What people last chose to work in. Never company-filtered: it is read across companies to find the one used last.</summary>
    DbSet<UserWorkingContext> UserWorkingContexts { get; }

    /// <summary>The financial years of the working company, not deleted. Reading it with no working company is refused by the platform.</summary>
    DbSet<FinancialYear> FinancialYears { get; }

    /// <summary>The financial periods of the working company, not deleted. Reading it with no working company is refused by the platform.</summary>
    DbSet<FinancialPeriod> FinancialPeriods { get; }

    /// <summary>
    /// Takes the lock that makes saves of the organization's defaults happen one at a time, and holds it until the end of the transaction the caller is in. The defaults are one row for each
    /// setting, replaced as a whole, so two administrators saving at the same moment could otherwise each leave their half; with the lock, the second waits for the first, reads what it left,
    /// and replaces it. Needs a transaction: outside one the lock is gone as soon as it is taken.
    /// </summary>
    Task LockOrganizationDefaultsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Takes the lock that makes the numbers of one kind of document in one year of the working company be given one at a time, and holds it until the end of the transaction the
    /// caller is in. The caller then reads the sequence, takes the next number and saves the document, so two documents saved at the same moment get two numbers, and a document that
    /// is not saved takes none. Needs a transaction: outside one the lock is gone as soon as it is taken.
    /// </summary>
    Task LockDocumentNumberAsync(string kind, int year, CancellationToken cancellationToken);

    /// <summary>The tracker's entry for an entity, for what a handler must say about a row that is not a column of its own: the version it was read at.</summary>
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;

    /// <summary>Every company, deleted ones included. Only the soft-delete filter is lifted.</summary>
    IQueryable<Company> CompaniesIncludingDeleted();

    /// <summary>Every branch of the working company, deleted ones included. Only the soft-delete filter is lifted: another company's branches stay out of reach.</summary>
    IQueryable<Branch> BranchesIncludingDeleted();

    /// <summary>Every financial year of the working company, deleted ones included. Only the soft-delete filter is lifted: another company's years stay out of reach.</summary>
    IQueryable<FinancialYear> FinancialYearsIncludingDeleted();

    /// <summary>Every financial period of the working company, deleted ones included. Only the soft-delete filter is lifted: another company's periods stay out of reach.</summary>
    IQueryable<FinancialPeriod> FinancialPeriodsIncludingDeleted();

    /// <summary>
    /// The financial years of one named company, deleted ones included, whichever company the request is working in. Both filters are lifted, by name, and the company is
    /// named in the query itself, so no other company's rows can come back. For naming what a person worked in before they moved to another company.
    /// </summary>
    IQueryable<FinancialYear> FinancialYearsOf(long companyId);

    /// <summary>The financial periods of one named company, deleted ones included, whichever company the request is working in (see <see cref="FinancialYearsOf"/>).</summary>
    IQueryable<FinancialPeriod> FinancialPeriodsOf(long companyId);

    /// <summary>
    /// Locks the row of one financial year of the company until the end of the transaction the caller is in, and says whether there is such a row (deleted or not).
    /// What changes a year, or depends on its periods being what they are (opening it, closing it, adding a period to it), takes it first and reads afterwards, so
    /// two of them never decide on the same state at once. <paramref name="exclusive"/> is for what changes the year or its periods as a whole; shared is for what
    /// only needs the year to stay as it is while it works (a period being opened). Needs a transaction: outside one the lock is gone as soon as it is taken.
    /// </summary>
    Task<bool> LockFinancialYearAsync(long companyId, long yearId, bool exclusive, CancellationToken cancellationToken);

    /// <summary>
    /// The branches, not deleted, of one named company, whichever company the request is working in. Only the company filter is lifted, by name, and the
    /// company is named in the query itself, so no other company's rows can come back.
    /// </summary>
    IQueryable<Branch> BranchesOf(long companyId);

    /// <summary>Adds a company or branch change to the outbox, to be delivered to Identity. It is saved, or not, with whatever else the unit of work saves.</summary>
    void StageOrgEvent(OrgChangedEvent change);
}
