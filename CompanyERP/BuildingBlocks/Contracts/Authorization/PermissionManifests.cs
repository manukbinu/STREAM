namespace CompanyERP.Contracts.Authorization;

/// <summary>
/// The permission codes the code base checks, as constants, so that <c>[HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Create)]</c>
/// is checked by the compiler. A test requires this class and the manifests to describe exactly the same codes.
/// </summary>
public static class PermissionCodes
{
    public static class Administration
    {
        public const string Module = "administration";

        public static class Basic
        {
            public const string Section = "administration.basic";

            public static class Companies
            {
                public const string Menu = "administration.basic.companies";

                public static class Company
                {
                    public const string Page = "administration.basic.companies.company";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class Branches
            {
                public const string Menu = "administration.basic.branches";

                public static class Branch
                {
                    public const string Page = "administration.basic.branches.branch";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class Users
            {
                public const string Menu = "administration.basic.users";

                public static class User
                {
                    public const string Page = "administration.basic.users.user";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }

                /// <summary>A user's roles, direct permissions and company/branch access: a page of its own, apart from editing the profile.</summary>
                public static class Access
                {
                    public const string Page = "administration.basic.users.access";
                    public const string View = Page + ".view";
                    public const string Edit = Page + ".edit";
                }
            }

            public static class Roles
            {
                public const string Menu = "administration.basic.roles";

                public static class Role
                {
                    public const string Page = "administration.basic.roles.role";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }

                /// <summary>What a role grants: a page of its own, so it can be given only to centrally trusted administrators.</summary>
                public static class Permissions
                {
                    public const string Page = "administration.basic.roles.permissions";
                    public const string View = Page + ".view";
                    public const string Edit = Page + ".edit";
                }
            }

            public static class Countries
            {
                public const string Menu = "administration.basic.countries";

                public static class Country
                {
                    public const string Page = "administration.basic.countries.country";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class FinancialManagement
            {
                public const string Menu = "administration.basic.financial-management";

                public static class FinancialYear
                {
                    public const string Page = "administration.basic.financial-management.financial-year";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Open = Page + ".open";
                    public const string Close = Page + ".close";
                    public const string Lock = Page + ".lock";
                    public const string Reopen = Page + ".reopen";
                    public const string ReopenLocked = Page + ".reopen-locked";
                }

                public static class FinancialPeriod
                {
                    public const string Page = "administration.basic.financial-management.financial-period";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Open = Page + ".open";
                    public const string Close = Page + ".close";
                    public const string Lock = Page + ".lock";
                    public const string Reopen = Page + ".reopen";
                    public const string ReopenLocked = Page + ".reopen-locked";
                }
            }
        }

        public static class Settings
        {
            public const string Section = "administration.settings";

            public static class MailConfiguration
            {
                public const string Menu = "administration.settings.mail-configuration";

                public static class Mail
                {
                    public const string Page = "administration.settings.mail-configuration.mail-configuration";
                    public const string View = Page + ".view";
                    public const string Edit = Page + ".edit";
                }
            }
        }

        public static class Activity
        {
            public const string Section = "administration.activity";

            public static class ActivityLogs
            {
                public const string Menu = "administration.activity.activity-logs";

                public static class ActivityLog
                {
                    public const string Page = "administration.activity.activity-logs.activity-log";
                    public const string View = Page + ".view";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class DeletedRecords
            {
                public const string Menu = "administration.activity.deleted-records";

                /// <summary>Opening the screen. Seeing and restoring a record take that record's own View and Restore permissions.</summary>
                public static class DeletedRecord
                {
                    public const string Page = "administration.activity.deleted-records.deleted-record";
                    public const string View = Page + ".view";
                }
            }
        }
    }

    public static class Hr
    {
        public const string Module = "hr";
    }

    public static class Operations
    {
        public const string Module = "operations";

        public static class Basic
        {
            public const string Section = "operations.basic";

            public static class Customers
            {
                public const string Menu = "operations.basic.customers";

                public static class Customer
                {
                    public const string Page = "operations.basic.customers.customer";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class Suppliers
            {
                public const string Menu = "operations.basic.suppliers";

                public static class Supplier
                {
                    public const string Page = "operations.basic.suppliers.supplier";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class PaymentSchedules
            {
                public const string Menu = "operations.basic.payment-schedules";

                public static class PaymentSchedule
                {
                    public const string Page = "operations.basic.payment-schedules.payment-schedule";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class TermsAndConditions
            {
                public const string Menu = "operations.basic.terms-and-conditions";

                public static class Terms
                {
                    public const string Page = "operations.basic.terms-and-conditions.terms-and-conditions";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class DocumentTypes
            {
                public const string Menu = "operations.basic.document-types";

                public static class DocumentType
                {
                    public const string Page = "operations.basic.document-types.document-type";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class SupplierCategories
            {
                public const string Menu = "operations.basic.supplier-categories";

                public static class SupplierCategory
                {
                    public const string Page = "operations.basic.supplier-categories.supplier-category";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class RfqTypes
            {
                public const string Menu = "operations.basic.rfq-types";

                public static class RfqType
                {
                    public const string Page = "operations.basic.rfq-types.rfq-type";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            /// <summary>The kinds of charge a cost sheet can have (docs/adr/0070).</summary>
            public static class ChargeTypes
            {
                public const string Menu = "operations.basic.charge-types";

                public static class ChargeType
                {
                    public const string Page = "operations.basic.charge-types.charge-type";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }
        }

        public static class Activity
        {
            public const string Section = "operations.activity";

            public static class Rfqs
            {
                public const string Menu = "operations.activity.rfqs";

                public static class Rfq
                {
                    public const string Page = "operations.activity.rfqs.rfq";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Send = Page + ".send";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }

                /// <summary>
                /// The principal documents of an RFQ's bid (docs/adr/0059): a tab of the RFQ's window, not a page of its own, with a right of its own because what a principal quoted says who the supplier is.
                /// </summary>
                public static class PrincipalDocuments
                {
                    public const string Page = "operations.activity.rfqs.principal-documents";
                    public const string View = Page + ".view";
                    public const string Edit = Page + ".edit";
                }
            }

            /// <summary>
            /// What suppliers quote for the RFQs, with their mails, files and prices (docs/adr/0067). Sending a revision to a supplier takes the right to send enquiries as well
            /// (<see cref="Rfqs.Rfq.Send"/>).
            /// </summary>
            public static class SupplierQuotations
            {
                public const string Menu = "operations.activity.supplier-quotations";

                public static class SupplierQuotation
                {
                    public const string Page = "operations.activity.supplier-quotations.supplier-quotation";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            /// <summary>
            /// The suppliers' prices for an RFQ side by side, and which supplier is selected for each item (docs/adr/0069). It shows what suppliers ask for their items, so it has rights of its own; completing
            /// one, and taking it back, is a change like any other.
            /// </summary>
            public static class PriceComparisons
            {
                public const string Menu = "operations.activity.price-comparisons";

                public static class PriceComparison
                {
                    public const string Page = "operations.activity.price-comparisons.price-comparison";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            /// <summary>
            /// What the customer is asked for the items of an RFQ: the selected suppliers' prices, the charges and the profit (docs/adr/0070). It shows the company's own profit, so it has rights of its own.
            /// Submitting one, and taking it back, is a change like any other; approving and returning is for whoever holds the role the company chose, and can view it.
            /// </summary>
            public static class CostSheets
            {
                public const string Menu = "operations.activity.cost-sheets";

                public static class CostSheet
                {
                    public const string Page = "operations.activity.cost-sheets.cost-sheet";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            /// <summary>
            /// What the customers are offered (docs/adr/0071). It shows final prices and no cost, charge, profit or supplier, so whoever talks to customers can hold it without the pages before. A new revision,
            /// finalising, not accepting and reopening change the price comparison and the cost sheet too: the right to do that here is enough.
            /// </summary>
            public static class Proposals
            {
                public const string Menu = "operations.activity.proposals";

                public static class Proposal
                {
                    public const string Page = "operations.activity.proposals.proposal";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";

                    /// <summary>Sending it to the customer from the organization's mailbox, and saying that it was sent another way.</summary>
                    public const string Send = Page + ".send";

                    /// <summary>Saying how it ended: the customer accepted it, or did not.</summary>
                    public const string Finalise = Page + ".finalise";

                    /// <summary>Opening one again that had ended.</summary>
                    public const string Reopen = Page + ".reopen";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }
        }

        public static class Settings
        {
            public const string Section = "operations.settings";

            public static class BranchSettings
            {
                public const string Menu = "operations.settings.branch-settings";

                public static class Branches
                {
                    public const string Page = "operations.settings.branch-settings.branch-settings";
                    public const string View = Page + ".view";
                    public const string Edit = Page + ".edit";
                }
            }

            public static class RfqSettings
            {
                public const string Menu = "operations.settings.rfq-settings";

                public static class Rfqs
                {
                    public const string Page = "operations.settings.rfq-settings.rfq-settings";
                    public const string View = Page + ".view";
                    public const string Edit = Page + ".edit";
                }
            }

            /// <summary>Each person's own mail (docs/adr/0054): the page is a place to find it from Operations. What it saves is the person's own, so it has no <c>edit</c> to grant.</summary>
            public static class MailConfiguration
            {
                public const string Menu = "operations.settings.mail-configuration";

                public static class Mail
                {
                    public const string Page = "operations.settings.mail-configuration.mail-configuration";
                    public const string View = Page + ".view";
                }
            }
        }
    }

    public static class Procurement
    {
        public const string Module = "procurement";

        public static class Basic
        {
            public const string Section = "procurement.basic";

            public static class Items
            {
                public const string Menu = "procurement.basic.items";

                public static class Item
                {
                    public const string Page = "procurement.basic.items.item";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class ProductGroups
            {
                public const string Menu = "procurement.basic.product-groups";

                public static class ProductGroup
                {
                    public const string Page = "procurement.basic.product-groups.product-group";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class UnitsOfMeasure
            {
                public const string Menu = "procurement.basic.units-of-measure";

                public static class UnitOfMeasure
                {
                    public const string Page = "procurement.basic.units-of-measure.unit-of-measure";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }

            public static class ProductCertificates
            {
                public const string Menu = "procurement.basic.product-certificates";

                public static class ProductCertificate
                {
                    public const string Page = "procurement.basic.product-certificates.product-certificate";
                    public const string View = Page + ".view";
                    public const string Create = Page + ".create";
                    public const string Edit = Page + ".edit";
                    public const string Delete = Page + ".delete";
                    public const string Restore = Page + ".restore";
                    public const string Export = Page + ".export";
                    public const string Print = Page + ".print";
                }
            }
        }
    }

    public static class Finance
    {
        public const string Module = "finance";
    }

    public static class Settings
    {
        public const string Module = "settings";

        public static class LoginPage
        {
            public const string Page = "settings.login-page.login-page";
            public const string View = Page + ".view";
            public const string Edit = Page + ".edit";
        }

        public static class OrganizationDefaults
        {
            public const string Page = "settings.organization-defaults.organization-defaults";
            public const string View = Page + ".view";
            public const string Edit = Page + ".edit";
        }
    }
}

/// <summary>
/// The modules the platform knows. Every service and the migrator read the same list. Beside the permissions, a manifest describes how the
/// module appears in the navigation: the icon of a module or a menu, the route of a page, and which pages are personal (see <see cref="NodeSpec.IsPersonal"/>).
/// </summary>
public static class PermissionManifests
{
    /// <summary>
    /// Administration: a business module, so it has the four standard sections. Report has no menus yet; the client has not
    /// defined them, and the section exists so that permission can already be granted on it. The navigation shows such a section as "to be defined".
    /// Settings holds Mail Configuration: how the system sends email.
    /// A section is a menu that opens and closes (an accordion), so it has an icon like a menu: the one the collapsed sidebar shows for it.
    /// The menu names are singular, as the client listed them (Company, Branch, User, Role). The access and permissions pages have no route: they are
    /// tabs of the user and role records, which open in the record modal; they exist so that permission can be given for them apart from editing the record.
    /// Financial Management is the one menu with two pages of its own, Financial Year and Financial Period, each with the five actions of the life cycle.
    /// </summary>
    public static PermissionManifest Administration { get; } = new(Node.Module("administration", "Administration",
        Node.Section("basic", "Basic",
            Node.Menu("companies", "Company",
                Node.Page("company", "Company", PermissionActions.Records).Route("/administration/companies")).Icon("building"),
            Node.Menu("branches", "Branch",
                Node.Page("branch", "Branch", PermissionActions.Records).Route("/administration/branches")).Icon("map-pin"),
            Node.Menu("users", "User",
                Node.Page("user", "User", PermissionActions.Records).Route("/administration/users"),
                Node.Page("access", "User access", PermissionActions.Settings)).Icon("users"),
            Node.Menu("roles", "Role",
                Node.Page("role", "Role", PermissionActions.Records).Route("/administration/roles"),
                Node.Page("permissions", "Role permissions", PermissionActions.Settings)).Icon("shield-check"),
            Node.Menu("countries", "Country",
                Node.Page("country", "Country", PermissionActions.Records).Route("/administration/countries")).Icon("globe"),
            Node.Menu("financial-management", "Financial Management",
                Node.Page("financial-year", "Financial Year", PermissionActions.Financial).Route("/administration/financial-years"),
                Node.Page("financial-period", "Financial Period", PermissionActions.Financial).Route("/administration/financial-periods")).Icon("calendar-days")).Icon("layers"),
        Node.Section("activity", "Activity",
            Node.Menu("activity-logs", "Activity Log",
                Node.Page("activity-log", "Activity log", PermissionActions.Reports).Route("/administration/activity-log")).Icon("history"),
            Node.Menu("deleted-records", "Deleted Records",
                Node.Page("deleted-record", "Deleted records", [PermissionActions.View]).Route("/administration/deleted-records")).Icon("trash-2")).Icon("clock"),
        Node.Section("report", "Report").Icon("table"),
        Node.Section("settings", "Settings",
            Node.Menu("mail-configuration", "Mail Configuration",
                Node.Page("mail-configuration", "Mail configuration", PermissionActions.Settings).Route("/administration/mail-configuration")).Icon("mail")).Icon("wrench")).Icon("building-2"));

    /// <summary>HR: a business module the client has named and not yet defined (see <see cref="NotYetDefined"/>).</summary>
    public static PermissionManifest Hr { get; } = NotYetDefined("hr", "HR", "users");

    /// <summary>
    /// Operations: Basic holds the customer, the supplier and the lists their records and those of Activity pick from; Activity holds the RFQ (docs/adr/0044) and, as a right of its own and no page, the
    /// principal documents of its bid (docs/adr/0059), what suppliers quote for it (docs/adr/0067), their prices side by side (docs/adr/0069) and what the customer is asked (docs/adr/0070); Settings holds which
    /// of those lists each branch keeps to itself (docs/adr/0041), the roles that approve RFQs and cost sheets and those told when a supplier's quotation arrives (docs/adr/0046, 0066, 0070) and a page for each
    /// person's own mail (docs/adr/0048, 0054). Report has no menus yet.
    /// </summary>
    public static PermissionManifest Operations { get; } = new(Node.Module("operations", "Operations",
        Node.Section("basic", "Basic",
            Node.Menu("customers", "Customer",
                Node.Page("customer", "Customer", PermissionActions.Records).Route("/operations/customers")).Icon("handshake"),
            Node.Menu("supplier-categories", "Supplier Category",
                Node.Page("supplier-category", "Supplier Category", PermissionActions.Records).Route("/operations/supplier-categories")).Icon("tags"),
            Node.Menu("suppliers", "Supplier",
                Node.Page("supplier", "Supplier", PermissionActions.Records).Route("/operations/suppliers")).Icon("truck"),
            Node.Menu("payment-schedules", "Payment Schedule",
                Node.Page("payment-schedule", "Payment Schedule", PermissionActions.Records).Route("/operations/payment-schedules")).Icon("calendar-clock"),
            Node.Menu("terms-and-conditions", "Terms and Conditions",
                Node.Page("terms-and-conditions", "Terms and Conditions", PermissionActions.Records).Route("/operations/terms-and-conditions")).Icon("scroll-text"),
            Node.Menu("document-types", "Document Type",
                Node.Page("document-type", "Document Type", PermissionActions.Records).Route("/operations/document-types")).Icon("file-text"),
            Node.Menu("rfq-types", "RFQ Type",
                Node.Page("rfq-type", "RFQ Type", PermissionActions.Records).Route("/operations/rfq-types")).Icon("tags"),
            Node.Menu("charge-types", "Charge Type",
                Node.Page("charge-type", "Charge Type", PermissionActions.Records).Route("/operations/charge-types")).Icon("tags")).Icon("layers"),
        Node.Section("activity", "Activity",
            Node.Menu("rfqs", "RFQ",
                Node.Page("rfq", "RFQ", PermissionActions.Sendable).Route("/operations/rfqs"),
                Node.Page("principal-documents", "Principal documents", PermissionActions.Settings)).Icon("file-question"),
            Node.Menu("supplier-quotations", "Supplier Quotation",
                Node.Page("supplier-quotation", "Supplier Quotation", PermissionActions.Records).Route("/operations/supplier-quotations")).Icon("inbox"),
            Node.Menu("price-comparisons", "Price Comparison",
                Node.Page("price-comparison", "Price Comparison", PermissionActions.Records).Route("/operations/price-comparisons")).Icon("scale"),
            Node.Menu("cost-sheets", "Cost Sheet",
                Node.Page("cost-sheet", "Cost Sheet", PermissionActions.Records).Route("/operations/cost-sheets")).Icon("wallet"),
            Node.Menu("proposals", "Proposal",
                Node.Page("proposal", "Proposal", PermissionActions.Offers).Route("/operations/proposals")).Icon("file-text")).Icon("clock"),
        Node.Section("report", "Report").Icon("table"),
        Node.Section("settings", "Settings",
            Node.Menu("branch-settings", "Branch-wise Settings",
                Node.Page("branch-settings", "Branch-wise settings", PermissionActions.Settings).Route("/operations/branch-settings")).Icon("sliders-horizontal"),
            Node.Menu("rfq-settings", "RFQ Settings",
                Node.Page("rfq-settings", "RFQ settings", PermissionActions.Settings).Route("/operations/rfq-settings")).Icon("sliders-horizontal"),
            Node.Menu("mail-configuration", "Mail Configuration",
                Node.Page("mail-configuration", "Mail configuration", [PermissionActions.View]).Route("/operations/mail-configuration")).Icon("mail")).Icon("wrench")).Icon("briefcase"));

    /// <summary>
    /// Procurement: Basic holds the item and the lists an item picks from (its main group and sub group, from the product groups a customer sorts what it buys into; its unit of
    /// measure) and the certificates an RFQ line can ask a supplier for (docs/adr/0065), which belong to the company and not to a branch. A manufacturer is a supplier of the Manufacturer category (docs/adr/0063), so it has no page here: it is added in Operations, Basic, Supplier.
    /// Activity, Report and Settings have no menus yet.
    /// </summary>
    public static PermissionManifest Procurement { get; } = new(Node.Module("procurement", "Procurement",
        Node.Section("basic", "Basic",
            Node.Menu("items", "Item",
                Node.Page("item", "Item", PermissionActions.Records).Route("/procurement/items")).Icon("package"),
            Node.Menu("product-groups", "Item Group",
                Node.Page("product-group", "Item Group", PermissionActions.Records).Route("/procurement/product-groups")).Icon("folder-tree"),
            Node.Menu("units-of-measure", "Unit of Measure",
                Node.Page("unit-of-measure", "Unit of Measure", PermissionActions.Records).Route("/procurement/units-of-measure")).Icon("ruler"),
            Node.Menu("product-certificates", "Product Certificate",
                Node.Page("product-certificate", "Product Certificate", PermissionActions.Records).Route("/procurement/product-certificates")).Icon("shield-check")).Icon("layers"),
        Node.Section("activity", "Activity").Icon("clock"),
        Node.Section("report", "Report").Icon("table"),
        Node.Section("settings", "Settings").Icon("wrench")).Icon("shopping-cart"));

    /// <summary>Finance: a business module the client has named and not yet defined.</summary>
    public static PermissionManifest Finance { get; } = NotYetDefined("finance", "Finance", "wallet");

    /// <summary>
    /// A business module with the four standard sections and nothing in them. The navigation shows it, each section reading "to be defined", to whoever
    /// is granted the module itself. Its pages are added to its sections when the client defines them.
    /// </summary>
    private static PermissionManifest NotYetDefined(string key, string name, string icon) => new(Node.Module(key, name,
        Node.Section("basic", "Basic").Icon("layers"),
        Node.Section("activity", "Activity").Icon("clock"),
        Node.Section("report", "Report").Icon("table"),
        Node.Section("settings", "Settings").Icon("wrench")).Icon(icon));

    /// <summary>
    /// Settings: a system module, not a business area, so its menus are listed directly. The personal menus (typography, theme, navbar,
    /// sidebar, layout, mail) are open to every signed-in user and need no permission to use; they are catalogued so they can appear in navigation.
    /// Mail is the person's own address that mail is sent from (docs/adr/0048); the organization's way of sending is Administration, Mail configuration.
    /// Login Page and Organization Defaults are administrators' pages and are permission-controlled like any other.
    /// </summary>
    public static PermissionManifest Settings { get; } = new(Node.Module("settings", "Settings",
        Node.Menu("typography", "Typography",
            Node.Page("typography", "Typography", PermissionActions.Settings).Route("/settings/typography").Personal()).Icon("type").Personal(),
        Node.Menu("theme", "Theme",
            Node.Page("theme", "Theme", PermissionActions.Settings).Route("/settings/theme").Personal()).Icon("palette").Personal(),
        Node.Menu("navbar", "Navbar",
            Node.Page("navbar", "Navbar", PermissionActions.Settings).Route("/settings/navbar").Personal()).Icon("panel-top").Personal(),
        Node.Menu("sidebar", "Sidebar",
            Node.Page("sidebar", "Sidebar", PermissionActions.Settings).Route("/settings/sidebar").Personal()).Icon("panel-left").Personal(),
        Node.Menu("layout", "Layout",
            Node.Page("layout", "Layout", PermissionActions.Settings).Route("/settings/layout").Personal()).Icon("layout-dashboard").Personal(),
        Node.Menu("mail", "Mail",
            Node.Page("mail", "Mail", PermissionActions.Settings).Route("/settings/mail").Personal()).Icon("mail").Personal(),
        Node.Menu("login-page", "Login Page",
            Node.Page("login-page", "Login page", PermissionActions.Settings).Route("/settings/login-page")).Icon("log-in"),
        Node.Menu("organization-defaults", "Organization Defaults",
            Node.Page("organization-defaults", "Organization defaults", PermissionActions.Settings).Route("/settings/organization-defaults")).Icon("sliders-horizontal")).Icon("settings"));

    /// <summary>
    /// Every module, in the order the navigation shows them: the business modules in this order, then the system modules. The position here is
    /// written into the catalog as the module's sort order, so a module is placed by where it is listed, not by an order stored apart from it.
    /// </summary>
    public static IReadOnlyList<PermissionManifest> All { get; } = [Administration, Hr, Operations, Procurement, Finance, Settings];
}
