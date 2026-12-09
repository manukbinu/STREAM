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
        }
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

/// <summary>The modules the platform knows. Every service and the migrator read the same list.</summary>
public static class PermissionManifests
{
    /// <summary>
    /// Administration: a business module, so it has the four standard sections. Report and Settings have no menus yet; the client has not
    /// defined them, and the sections exist so that permission can already be granted on them.
    /// </summary>
    public static PermissionManifest Administration { get; } = new(Node.Module("administration", "Administration",
        Node.Section("basic", "Basic",
            Node.Menu("companies", "Companies", Node.Page("company", "Company", PermissionActions.Records)),
            Node.Menu("branches", "Branches", Node.Page("branch", "Branch", PermissionActions.Records)),
            Node.Menu("users", "Users",
                Node.Page("user", "User", PermissionActions.Records),
                Node.Page("access", "User access", PermissionActions.Settings)),
            Node.Menu("roles", "Roles",
                Node.Page("role", "Role", PermissionActions.Records),
                Node.Page("permissions", "Role permissions", PermissionActions.Settings))),
        Node.Section("activity", "Activity",
            Node.Menu("activity-logs", "Activity Log", Node.Page("activity-log", "Activity log", PermissionActions.Reports))),
        Node.Section("report", "Report"),
        Node.Section("settings", "Settings")));

    /// <summary>
    /// Settings: a system module, not a business area, so its menus are listed directly. The personal menus (typography, theme, navbar,
    /// sidebar, layout) are open to every signed-in user and need no permission to use; they are catalogued so they can appear in navigation.
    /// Login Page and Organization Defaults are administrators' pages and are permission-controlled like any other.
    /// </summary>
    public static PermissionManifest Settings { get; } = new(Node.Module("settings", "Settings",
        Node.Menu("typography", "Typography", Node.Page("typography", "Typography", PermissionActions.Settings)),
        Node.Menu("theme", "Theme", Node.Page("theme", "Theme", PermissionActions.Settings)),
        Node.Menu("navbar", "Navbar", Node.Page("navbar", "Navbar", PermissionActions.Settings)),
        Node.Menu("sidebar", "Sidebar", Node.Page("sidebar", "Sidebar", PermissionActions.Settings)),
        Node.Menu("layout", "Layout", Node.Page("layout", "Layout", PermissionActions.Settings)),
        Node.Menu("login-page", "Login Page", Node.Page("login-page", "Login page", PermissionActions.Settings)),
        Node.Menu("organization-defaults", "Organization Defaults", Node.Page("organization-defaults", "Organization defaults", PermissionActions.Settings))));

    public static IReadOnlyList<PermissionManifest> All { get; } = [Administration, Settings];
}
