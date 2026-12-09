using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>What the tests of the people endpoints share: the addresses, a person to call as, and the answers read as JSON.</summary>
internal static class UsersTestKit
{
    public const string Users = "/api/v1/administration/users";

    public const string GoodPassword = "a-good-password-for-the-tests-1";

    public static string Url(long id, string? action = null) => $"{Users}/{id.ToString(CultureInfo.InvariantCulture)}{(action is null ? string.Empty : "/" + action)}";

    public static string NewName() => $"u-{Guid.NewGuid():N}"[..30];

    public static async Task<string?> CodeAsync(HttpResponseMessage response) => (await response.ReadJsonAsync()).StringProperty("code");

    /// <summary>The names of the fields a 400 or 409 puts its messages on.</summary>
    public static async Task<string[]> FieldsAsync(HttpResponseMessage response)
    {
        var body = await response.ReadJsonAsync();
        return body.TryGetProperty("errors", out var errors) ? [.. errors.EnumerateObject().Select(error => error.Name).Order()] : [];
    }

    /// <summary>Someone who may do everything: they hold the System Administrator role (and, being made for the test, every company, so they may manage anybody).</summary>
    public static async Task<Visitor> AdministratorAsync(PlatformFixture platform, bool everyCompany = true)
    {
        var user = await TestAccounts.CreateUserAsync(platform.Identity.Services, roleCodes: "system-administrator");
        if (everyCompany)
        {
            await TestAccounts.GrantAllCompaniesAsync(platform.Identity.Services, user.Id);
        }

        return await Visitor.SignInAsync(platform, user);
    }

    /// <summary>Someone who holds exactly these permissions (a page of the catalog and an action each) and no company.</summary>
    public static async Task<Visitor> WithAsync(PlatformFixture platform, params (string Page, string Action)[] permissions)
    {
        var role = await TestAccounts.CreateRoleAsync(platform.Identity.Services, permissions);
        return await Visitor.SignInAsync(platform, roleCodes: role);
    }

    public static (string Page, string Action) UserPermission(string action) => (PermissionCodes.Administration.Basic.Users.User.Page, action);

    public static (string Page, string Action) AccessPermission(string action) => (PermissionCodes.Administration.Basic.Users.Access.Page, action);

    /// <summary>Makes a person through the API, as an administrator does, and expects it to work. Returns the record.</summary>
    public static async Task<JsonElement> CreateUserAsync(Visitor admin, string? username = null, string? displayName = null, string? email = null, string? password = null)
    {
        var name = username ?? NewName();
        using var response = await admin.IdentityPostAsync(Users, new { username = name, displayName = displayName ?? $"Person {name}", email = email ?? $"{name}@example.test", password = password ?? GoodPassword });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>The person signs in with the password they were given. Returns the signed-in visitor.</summary>
    public static async Task<Visitor> SignInAsync(PlatformFixture platform, JsonElement user, string? password = null) =>
        await Visitor.SignInAsync(
            platform,
            new TestUser(user.GetProperty("id").GetInt64(), user.StringProperty("username")!, user.StringProperty("email") ?? string.Empty, password ?? GoodPassword));

    public static long IdOf(JsonElement record) => record.GetProperty("id").GetInt64();

    public static long VersionOf(JsonElement record) => record.GetProperty("version").GetInt64();
}
