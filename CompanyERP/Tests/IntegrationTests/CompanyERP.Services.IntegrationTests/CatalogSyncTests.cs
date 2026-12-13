using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The permission catalog in the real test database against the manifests it is written from: what the navigation shows (icon, route, order, whether a
/// page is personal) is data in the catalog, rewritten by the sync on every run, so changing a manifest is all it takes and re-running is safe.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class CatalogSyncTests(PlatformFixture platform)
{
    private sealed record NodeRow(string Code, string? ParentCode, string Type, string Name, string? Icon, string? Route, int SortOrder, bool IsActive, bool IsPersonal);

    private IServiceProvider Identity => platform.Identity.Services;

    private async Task SyncAsync(IReadOnlyList<PermissionManifest> manifests)
    {
        await using var scope = Identity.CreateAsyncScope();
        await IdentitySeed.SyncCatalogAsync(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), manifests, Ct);
    }

    private static async Task<Dictionary<string, NodeRow>> NodesAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT node.code, parent.code, node.type, node.name, node.icon, node.route, node.sort_order, node.is_active, node.is_personal
            FROM identity.permission_nodes node LEFT JOIN identity.permission_nodes parent ON parent.id = node.parent_id
            WHERE NOT node.is_deleted
            """, connection);

        var rows = new Dictionary<string, NodeRow>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows[reader.GetString(0)] = new NodeRow(
                reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetInt32(6), reader.GetBoolean(7), reader.GetBoolean(8));
        }

        return rows;
    }

    private static async Task<Dictionary<string, string>> VersionsAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT code, xmin::text FROM identity.permission_nodes", connection);

        var rows = new Dictionary<string, string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows[reader.GetString(0)] = reader.GetString(1);
        }

        return rows;
    }

    private static async Task<long> ChangeFeedCountAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM identity.authz_changes", connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(Ct);
    }

    private static void ShouldMatchTheManifests(Dictionary<string, NodeRow> catalog)
    {
        foreach (var (manifest, position) in PermissionManifests.All.Select((manifest, position) => (manifest, position)))
        {
            foreach (var node in manifest.Nodes())
            {
                catalog.ShouldContainKey(node.Code);
                var row = catalog[node.Code];

                row.ParentCode.ShouldBe(node.ParentCode, node.Code);
                row.Type.ShouldBe(node.Type.ToString(), node.Code);
                row.Name.ShouldBe(node.Name, node.Code);
                row.Icon.ShouldBe(node.Icon, node.Code);
                row.Route.ShouldBe(node.Route, node.Code);
                row.IsPersonal.ShouldBe(node.IsPersonal, node.Code);
                row.IsActive.ShouldBeTrue(node.Code);
                row.SortOrder.ShouldBe(node.ParentCode is null ? position : node.SortOrder, node.Code);
            }
        }
    }

    [Fact]
    public async Task The_catalog_carries_every_icon_route_order_and_personal_flag_of_the_manifests()
    {
        var catalog = await NodesAsync();

        ShouldMatchTheManifests(catalog);
        catalog["administration"].SortOrder.ShouldBe(0);
        catalog["settings"].SortOrder.ShouldBe(5, "a module is placed by its position in the list of manifests");
        catalog.Values.Count(node => node.IsPersonal).ShouldBe(12, "six personal menus (the last is Mail) and their six pages");
    }

    [Fact]
    public async Task Syncing_again_changes_nothing_not_even_a_row_or_a_line_of_the_change_feed()
    {
        var versions = await VersionsAsync();
        var feed = await ChangeFeedCountAsync();

        await SyncAsync(PermissionManifests.All);
        await SyncAsync(PermissionManifests.All);

        (await VersionsAsync()).ShouldBe(versions, ignoreOrder: true);
        (await ChangeFeedCountAsync()).ShouldBe(feed, "a catalog that did not change must not make every service forget what it knows");
    }

    [Fact]
    public async Task Syncing_rewrites_what_has_drifted_in_rows_that_already_exist_and_touches_nothing_else()
    {
        string[] drifted = ["administration.basic.companies", "administration.basic.companies.company", "settings.theme", "settings.theme.theme", "settings"];
        var before = await VersionsAsync();

        try
        {
            await ExecuteAsync(
                "UPDATE identity.permission_nodes SET icon = 'old-icon', route = '/old/route', sort_order = 77, is_personal = NOT is_personal WHERE code = ANY(@codes)",
                ("codes", drifted));
            var damaged = await NodesAsync();
            damaged["settings.theme"].Icon.ShouldBe("old-icon", "the test has really changed the rows");
            damaged["settings"].SortOrder.ShouldBe(77);

            await SyncAsync(PermissionManifests.All);

            var repaired = await NodesAsync();
            ShouldMatchTheManifests(repaired);
            var after = await VersionsAsync();
            after.Where(pair => !drifted.Contains(pair.Key)).ShouldBe(before.Where(pair => !drifted.Contains(pair.Key)), ignoreOrder: true, "only the rows that had drifted were written");
        }
        finally
        {
            await SyncAsync(PermissionManifests.All);
        }
    }

    [Fact]
    public async Task A_module_takes_its_order_from_its_place_in_the_list_it_is_synced_from()
    {
        try
        {
            await SyncAsync([PermissionManifests.Settings, PermissionManifests.Administration]);

            var swapped = await NodesAsync();
            swapped["settings"].SortOrder.ShouldBe(0);
            swapped["administration"].SortOrder.ShouldBe(1);
            swapped["administration.basic"].SortOrder.ShouldBe(0, "the order inside a module does not depend on the modules' order");
        }
        finally
        {
            await SyncAsync(PermissionManifests.All);
        }

        var restored = await NodesAsync();
        restored["administration"].SortOrder.ShouldBe(0);
        restored["settings"].SortOrder.ShouldBe(5);
        ShouldMatchTheManifests(restored);
    }

    [Fact]
    public async Task A_page_that_is_made_personal_in_a_manifest_is_made_personal_in_the_catalog_and_back()
    {
        var manifest = new PermissionManifest(Node.Module(
            "settings",
            "Settings",
            Node.Menu("theme", "Theme", Node.Page("theme", "Theme", PermissionActions.Settings).Route("/settings/theme-renamed")).Icon("palette-2")).Icon("settings"));

        try
        {
            await SyncAsync([manifest]);

            var changed = await NodesAsync();
            changed["settings.theme.theme"].IsPersonal.ShouldBeFalse("no longer personal in this manifest");
            changed["settings.theme.theme"].Route.ShouldBe("/settings/theme-renamed");
            changed["settings.theme"].Icon.ShouldBe("palette-2");
            changed["settings.typography"].IsActive.ShouldBeFalse("what a manifest no longer names is switched off, never deleted");
        }
        finally
        {
            await SyncAsync(PermissionManifests.All);
        }

        ShouldMatchTheManifests(await NodesAsync());
    }
}
