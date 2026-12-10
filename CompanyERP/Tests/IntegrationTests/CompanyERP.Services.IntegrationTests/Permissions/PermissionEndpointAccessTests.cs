using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Permissions.PermissionsTestKit;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>
/// Who may call each endpoint of the permission screens: nobody who is not signed in, and nobody who does not hold the permission the endpoint asks for, whatever else they
/// hold. The backend is the authority; the screens only hide what the person cannot do.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class PermissionEndpointAccessTests(PlatformFixture platform)
{
    private const string Roles = PermissionsTestKit.Roles;
    private const string Users = PermissionsTestKit.Users;

    /// <summary>Every endpoint, and the one permission it asks for (none for the two that are open to any signed-in person or to either of two).</summary>
    private static readonly (string Method, string Path, string Needs)[] All =
    [
        ("GET", Catalog, string.Empty),
        ("GET", Roles + "/1/permissions", PermissionCodes.Administration.Basic.Roles.Permissions.View),
        ("PUT", Roles + "/1/permissions", PermissionCodes.Administration.Basic.Roles.Permissions.Edit),
        ("GET", Roles + "/1/users", PermissionCodes.Administration.Basic.Roles.Role.View),
        ("POST", Roles + "/1/users", PermissionCodes.Administration.Basic.Users.Access.Edit),
        ("DELETE", Roles + "/1/users/1", PermissionCodes.Administration.Basic.Users.Access.Edit),
        ("GET", Users + "/1/permissions", PermissionCodes.Administration.Basic.Users.Access.View),
        ("POST", Users + "/1/permissions", PermissionCodes.Administration.Basic.Users.Access.Edit),
        ("DELETE", Users + "/1/permissions/1", PermissionCodes.Administration.Basic.Users.Access.Edit),
        ("GET", Users + "/1/effective-permissions", PermissionCodes.Administration.Basic.Users.Access.View),
        ("GET", MyEffective, string.Empty),
    ];

    public static TheoryData<string, string> Endpoints => [.. All.Select(endpoint => (endpoint.Method, endpoint.Path))];

    public static TheoryData<string, string, string> EndpointsThatAskForOnePermission => [.. All.Where(endpoint => endpoint.Needs.Length > 0)];

    private static object? BodyOf(string method) => method is "PUT" or "POST" ? new { version = 1, grants = Array.Empty<object>(), userId = 1, node = "x", action = "view", effect = "grant" } : null;

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Without_signing_in_every_endpoint_is_a_401_the_application_can_recognise(string method, string path)
    {
        var visitor = await Visitor.SignInAsync(platform);

        using var response = await visitor.IdentityAsync(new HttpMethod(method), path, BodyOf(method), anonymous: true);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.unauthenticated");
    }

    [Theory]
    [MemberData(nameof(EndpointsThatAskForOnePermission))]
    public async Task Every_endpoint_asks_for_its_own_permission_and_nothing_else_will_do(string method, string path, string needs)
    {
        var caller = await UsersTestKit.WithAsync(platform, [.. EveryPermissionExcept(needs)]);

        using var response = await caller.IdentityAsync(new HttpMethod(method), path, BodyOf(method));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{method} {path}");
        (await CodeAsync(response)).ShouldBe("auth.permission_denied");
    }

    [Fact]
    public async Task The_catalog_is_for_whoever_may_view_a_roles_permissions_or_a_persons_access_and_nobody_else()
    {
        var neither = await UsersTestKit.WithAsync(platform, [.. EveryPermissionExcept(PermissionCodes.Administration.Basic.Roles.Permissions.View, PermissionCodes.Administration.Basic.Users.Access.View)]);
        using (var refused = await neither.IdentityGetAsync(Catalog))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(refused)).ShouldBe("auth.permission_denied");
        }

        var nobody = await Visitor.SignInAsync(platform);
        (await nobody.IdentityGetAsync(Catalog)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, "signed in is not enough");

        var rolesOnly = await UsersTestKit.WithAsync(platform, (RolePermissionsPage, "view"));
        (await rolesOnly.IdentityGetAsync(Catalog)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var peopleOnly = await UsersTestKit.WithAsync(platform, (AccessPage, "view"));
        (await peopleOnly.IdentityGetAsync(Catalog)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var editOnly = await UsersTestKit.WithAsync(platform, (RolePermissionsPage, "edit"), (AccessPage, "edit"));
        (await editOnly.IdentityGetAsync(Catalog)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, "editing is not viewing");
    }

    [Fact]
    public async Task Anybody_signed_in_may_see_their_own_effective_permissions_and_a_person_with_nothing_sees_a_row_for_every_page_all_denied()
    {
        var nobody = await Visitor.SignInAsync(platform);

        var rows = await EffectiveAsync(nobody, MyEffective);

        rows.GetArrayLength().ShouldBeGreaterThan(50);
        rows.EnumerateArray().ShouldAllBe(row => !row.GetProperty("allowed").GetBoolean() && row.StringProperty("source") == "none");
    }

    [Fact]
    public async Task A_person_who_must_change_their_password_first_is_refused_everywhere_here_too()
    {
        var user = await TestAccounts.CreateUserAsync(platform.Identity.Services, null, mustChangePassword: true, true, "system-administrator");
        var visitor = await Visitor.SignInAsync(platform, user);

        foreach (var (method, path) in new[] { ("GET", Catalog), ("GET", MyEffective), ("GET", Users + "/1/permissions") })
        {
            using var response = await visitor.IdentityAsync(new HttpMethod(method), path);

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
            (await CodeAsync(response)).ShouldBe("auth.password_change_required");
        }
    }
}
