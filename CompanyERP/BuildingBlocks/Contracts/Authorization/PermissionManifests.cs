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
    /// Operations: Basic holds the customer, the supplier and the three lists their records pick from; Settings holds which of those lists each branch keeps
    /// to itself (docs/adr/0041). Activity and Report have no menus yet.
    /// </summary>
    public static PermissionManifest Operations { get; } = new(Node.Module("operations", "Operations",
        Node.Section("basic", "Basic",
            Node.Menu("customers", "Customer",
                Node.Page("customer", "Customer", PermissionActions.Records).Route("/operations/customers")).Icon("handshake"),
            Node.Menu("suppliers", "Supplier",
                Node.Page("supplier", "Supplier", PermissionActions.Records).Route("/operations/suppliers")).Icon("truck"),
            Node.Menu("payment-schedules", "Payment Schedule",
                Node.Page("payment-schedule", "Payment Schedule", PermissionActions.Records).Route("/operations/payment-schedules")).Icon("calendar-clock"),
            Node.Menu("terms-and-conditions", "Terms and Conditions",
                Node.Page("terms-and-conditions", "Terms and Conditions", PermissionActions.Records).Route("/operations/terms-and-conditions")).Icon("scroll-text"),
            Node.Menu("document-types", "Document Type",
                Node.Page("document-type", "Document Type", PermissionActions.Records).Route("/operations/document-types")).Icon("file-text")).Icon("layers"),
        Node.Section("activity", "Activity").Icon("clock"),
        Node.Section("report", "Report").Icon("table"),
        Node.Section("settings", "Settings",
            Node.Menu("branch-settings", "Branch-wise Settings",
                Node.Page("branch-settings", "Branch-wise settings", PermissionActions.Settings).Route("/operations/branch-settings")).Icon("sliders-horizontal")).Icon("wrench")).Icon("briefcase"));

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
    /// sidebar, layout) are open to every signed-in user and need no permission to use; they are catalogued so they can appear in navigation.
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
        Node.Menu("login-page", "Login Page",
            Node.Page("login-page", "Login page", PermissionActions.Settings).Route("/settings/login-page")).Icon("log-in"),
        Node.Menu("organization-defaults", "Organization Defaults",
            Node.Page("organization-defaults", "Organization defaults", PermissionActions.Settings).Route("/settings/organization-defaults")).Icon("sliders-horizontal")).Icon("settings"));

    /// <summary>
    /// Every module, in the order the navigation shows them: the business modules in this order, then the system modules. The position here is
    /// written into the catalog as the module's sort order, so a module is placed by where it is listed, not by an order stored apart from it.
    /// </summary>
    public static IReadOnlyList<PermissionManifest> All { get; } = [Administration, Hr, Operations, Finance, Settings];
}
