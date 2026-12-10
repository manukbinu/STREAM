using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>What the tests of the permission endpoints share: the addresses, the pages they work on, the people who call, and the answers read as JSON.</summary>
internal static class PermissionsTestKit
{
    private const string Base = "/api/v1/administration";

    public const string Catalog = Base + "/permissions/catalog";

    public const string Roles = Base + "/roles";

    public const string Users = Base + "/users";

    public const string MyEffective = "/api/v1/me/effective-permissions";

    public const string CompanyPage = PermissionCodes.Administration.Basic.Companies.Company.Page;

    public const string BranchPage = PermissionCodes.Administration.Basic.Branches.Branch.Page;

    public const string YearPage = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page;

    public const string AccessPage = PermissionCodes.Administration.Basic.Users.Access.Page;

    public const string RolePermissionsPage = PermissionCodes.Administration.Basic.Roles.Permissions.Page;

    public const string RolePage = PermissionCodes.Administration.Basic.Roles.Role.Page;

    public const string AdministrationModule = PermissionCodes.Administration.Module;

    public static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);

    public static string RolePermissions(long roleId) => $"{Roles}/{Id(roleId)}/permissions";

    public static string RoleUsers(long roleId, string? rest = null) => $"{Roles}/{Id(roleId)}/users{rest}";

    public static string UserRules(long userId, string? rest = null) => $"{Users}/{Id(userId)}/permissions{rest}";

    public static string Effective(long userId) => $"{Users}/{Id(userId)}/effective-permissions";

    public static object Grant(string node, string action) => new { node, action };

    // --- the people who call ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Somebody who holds the System Administrator role: everything, and every company.</summary>
    public static Task<Visitor> AdministratorAsync(PlatformFixture platform) => UsersTestKit.AdministratorAsync(platform);

    /// <summary>
    /// Somebody who may manage who has what and nothing more: view and edit a role's permissions, view a role, and view and edit a person's access, together with the permissions
    /// given. They hold no company, which is enough for a person with no access of their own.
    /// </summary>
    public static Task<Visitor> ManagerAsync(PlatformFixture platform, params (string Page, string Action)[] and) =>
        UsersTestKit.WithAsync(platform, [.. Management, .. and]);

    /// <summary>The permissions of managing access, each as a page and an action.</summary>
    public static (string Page, string Action)[] Management { get; } =
    [
        (RolePermissionsPage, "view"),
        (RolePermissionsPage, "edit"),
        (RolePage, "view"),
        (AccessPage, "view"),
        (AccessPage, "edit"),
    ];

    /// <summary>Every permission of the catalog except these, as pages and actions: for a caller who holds nearly everything.</summary>
    public static (string Page, string Action)[] EveryPermissionExcept(params string[] codes)
    {
        var skip = codes.ToHashSet(StringComparer.Ordinal);
        return
        [
            .. PermissionManifests.All
                .SelectMany(manifest => manifest.Nodes().Where(node => node.Type == ManifestNodeType.Page).SelectMany(page => page.Actions.Select(action => (Page: page.Code, Action: action))))
                .Where(permission => !skip.Contains($"{permission.Page}.{permission.Action}")),
        ];
    }

    // --- roles ---------------------------------------------------------------------------------------------------------------------------------------

    public static async Task<JsonElement> CreateRoleAsync(Visitor admin, string? name = null)
    {
        using var response = await admin.IdentityPostAsync(Roles, new { code = $"p6-{Guid.NewGuid():N}"[..30], name = name ?? "A role to give permissions", description = (string?)null });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static async Task<long> RoleIdAsync(IServiceProvider identity, string code) =>
        await TestAccounts.ReadAsync(identity, db => db.Roles.Where(role => role.Code == code).Select(role => role.Id).SingleAsync(Ct));

    public static async Task<JsonElement> ReadRoleAsync(Visitor caller, long roleId)
    {
        using var response = await caller.IdentityGetAsync(RolePermissions(roleId));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static async Task<JsonElement> SaveRoleAsync(Visitor caller, long roleId, long version, params object[] grants)
    {
        using var response = await caller.IdentityPutAsync(RolePermissions(roleId), new { version, grants });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static long VersionOf(JsonElement body) => body.GetProperty("version").GetInt64();

    /// <summary>The grants of an answer, each as <c>node|action</c>, in the order the answer gave them.</summary>
    public static string[] GrantsOf(JsonElement body) =>
        [.. body.GetProperty("grants").EnumerateArray().Select(grant => $"{grant.StringProperty("node")}|{grant.StringProperty("action")}")];

    public static string Of(string node, string action) => $"{node}|{action}";

    // --- people and rules -----------------------------------------------------------------------------------------------------------------------------

    public static async Task<JsonElement> ReadRulesAsync(Visitor caller, long userId)
    {
        using var response = await caller.IdentityGetAsync(UserRules(userId));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static async Task<JsonElement> SaveRuleAsync(Visitor caller, long userId, string node, string action, string effect, string? reason = null)
    {
        using var response = await caller.IdentityPostAsync(UserRules(userId), new { node, action, effect, reason });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>The rules of an answer, each as <c>node|action|effect</c>, in the order the answer gave them.</summary>
    public static string[] RulesOf(JsonElement body) =>
        [.. body.GetProperty("rules").EnumerateArray().Select(rule => $"{rule.StringProperty("node")}|{rule.StringProperty("action")}|{rule.StringProperty("effect")}")];

    public static long RuleIdOf(JsonElement body, string node, string action) =>
        body.GetProperty("rules").EnumerateArray().Single(rule => rule.StringProperty("node") == node && rule.StringProperty("action") == action).GetProperty("id").GetInt64();

    public static async Task<JsonElement> EffectiveAsync(Visitor caller, string path)
    {
        using var response = await caller.IdentityGetAsync(path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>The permission codes an effective view allows, sorted ordinally: the page, a dot and the action of every row that is allowed.</summary>
    public static string[] AllowedBy(JsonElement effective) =>
        [
            .. effective.EnumerateArray()
                .Where(row => row.GetProperty("allowed").GetBoolean())
                .Select(row => $"{row.StringProperty("page")}.{row.StringProperty("action")}")
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>The permission codes the person holds, as the application reads them (their own token, <c>/me/permissions</c>).</summary>
    public static async Task<string[]> HeldByAsync(Visitor person)
    {
        using var response = await person.IdentityGetAsync("/api/v1/me/permissions");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return [.. (await response.ReadJsonAsync()).GetProperty("permissions").EnumerateArray().Select(permission => permission.GetString()!)];
    }

    public static async Task<string?> CodeAsync(HttpResponseMessage response) => (await response.ReadJsonAsync()).StringProperty("code");

    public static async Task<string[]> FieldsAsync(HttpResponseMessage response)
    {
        var body = await response.ReadJsonAsync();
        return body.TryGetProperty("errors", out var errors) ? [.. errors.EnumerateObject().Select(error => error.Name).Order(StringComparer.Ordinal)] : [];
    }

    public static async Task<string> MessageAsync(HttpResponseMessage response) => (await response.ReadJsonAsync()).StringProperty("detail") ?? string.Empty;
}
