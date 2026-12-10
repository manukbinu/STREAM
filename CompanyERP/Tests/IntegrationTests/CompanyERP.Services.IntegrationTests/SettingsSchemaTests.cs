using System.Globalization;
using CompanyERP.Services.IntegrationTests.Support;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What the database itself refuses in the tables of the settings, whatever the application does: a row that says nothing, a theme whose owner and scope disagree, a name used twice, a file name
/// that is a path, a checksum that is not one, a second sign-in page, a picture that does not exist. Each rule is written to the real tables, as the owner of the schema, so that the constraints
/// the migration made are the ones that are tested. Rows made here are taken away again.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class SettingsSchemaTests
{
    private static async Task<string> RefusedByAsync(string sql, params (string Name, object Value)[] parameters)
    {
        var exception = await Should.ThrowAsync<PostgresException>(() => AdminDb.ExecuteAsync(sql, parameters));
        return $"{exception.SqlState}:{exception.ConstraintName}";
    }

    private static string Key() => $"test.schema.{Guid.NewGuid():N}";

    private static string Id() => "nextval('administration.id_hilo')";

    // ---- appearance_policies -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_policy_row_must_say_something_and_a_setting_has_one_live_row()
    {
        var key = Key();

        try
        {
            (await RefusedByAsync($"INSERT INTO administration.appearance_policies (id, setting_key, default_value, is_locked, created_by, created_at) VALUES ({Id()}, @key, NULL, false, 1, now())", ("key", key)))
                .ShouldBe("23514:ck_appearance_policies_says_something");

            await AdminDb.ExecuteAsync($"INSERT INTO administration.appearance_policies (id, setting_key, default_value, is_locked, created_by, created_at) VALUES ({Id()}, @key, NULL, true, 1, now())", ("key", key));

            (await RefusedByAsync($"INSERT INTO administration.appearance_policies (id, setting_key, default_value, is_locked, created_by, created_at) VALUES ({Id()}, @key, 'x', false, 1, now())", ("key", key)))
                .ShouldBe("23505:ux_appearance_policies_setting_key");

            // A deleted row frees the key.
            await AdminDb.ExecuteAsync("UPDATE administration.appearance_policies SET is_deleted = true WHERE setting_key = @key", ("key", key));
            await AdminDb.ExecuteAsync($"INSERT INTO administration.appearance_policies (id, setting_key, default_value, is_locked, created_by, created_at) VALUES ({Id()}, @key, 'x', false, 1, now())", ("key", key));
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(key);
        }
    }

    // ---- themes -------------------------------------------------------------------------------------------------------------------------------

    private static string Theme(string scope, string? owner, string name, string settings = "'{}'") =>
        $"INSERT INTO administration.themes (id, scope, owner_user_id, name, normalized_name, settings, created_by, created_at) VALUES ({Id()}, '{scope}', {owner ?? "NULL"}, '{name}', upper('{name}'), {settings}, 1, now())";

    [Fact]
    public async Task A_themes_scope_owner_and_settings_must_agree_and_make_sense()
    {
        var name = $"Schema {Guid.NewGuid():N}"[..14];
        var owner = Random.Shared.NextInt64(1_000_000_000_000, 9_000_000_000_000).ToString(CultureInfo.InvariantCulture);

        try
        {
            (await RefusedByAsync(Theme("company", null, name))).ShouldBe("23514:ck_themes_scope");
            (await RefusedByAsync(Theme("personal", null, name))).ShouldBe("23514:ck_themes_owner_matches_scope");
            (await RefusedByAsync(Theme("organization", owner, name))).ShouldBe("23514:ck_themes_owner_matches_scope");
            (await RefusedByAsync(Theme("personal", owner, name, "'[]'"))).ShouldBe("23514:ck_themes_settings_is_object");
            (await RefusedByAsync(Theme("personal", owner, name, "'\"dark\"'"))).ShouldBe("23514:ck_themes_settings_is_object");

            await AdminDb.ExecuteAsync(Theme("personal", owner, name));
            await AdminDb.ExecuteAsync(Theme("organization", null, name));
        }
        finally
        {
            await AdminDb.ExecuteAsync("DELETE FROM administration.themes WHERE name = @name", ("name", name));
        }
    }

    [Fact]
    public async Task A_name_is_one_name_for_one_owner_and_the_organization_counts_as_an_owner_like_any_other()
    {
        var name = $"Schema {Guid.NewGuid():N}"[..14];
        var ada = Random.Shared.NextInt64(1_000_000_000_000, 9_000_000_000_000).ToString(CultureInfo.InvariantCulture);
        var grace = Random.Shared.NextInt64(1_000_000_000_000, 9_000_000_000_000).ToString(CultureInfo.InvariantCulture);

        try
        {
            await AdminDb.ExecuteAsync(Theme("personal", ada, name));
            (await RefusedByAsync(Theme("personal", ada, name))).ShouldBe("23505:ux_themes_owner_name");

            // Another person, and the organization, may use the name; the organization only once (nobody is an owner: NULLS NOT DISTINCT).
            await AdminDb.ExecuteAsync(Theme("personal", grace, name));
            await AdminDb.ExecuteAsync(Theme("organization", null, name));
            (await RefusedByAsync(Theme("organization", null, name))).ShouldBe("23505:ux_themes_owner_name");

            // A deleted theme frees its name.
            await AdminDb.ExecuteAsync("UPDATE administration.themes SET is_deleted = true WHERE name = @name AND scope = 'organization'", ("name", name));
            await AdminDb.ExecuteAsync(Theme("organization", null, name));
        }
        finally
        {
            await AdminDb.ExecuteAsync("DELETE FROM administration.themes WHERE name = @name", ("name", name));
        }
    }

    // ---- media_assets ----------------------------------------------------------------------------------------------------------------------------

    private static string Asset(string purpose = "login-logo", string contentType = "image/png", long size = 100, int width = 4, int height = 4, string? checksum = null, string? storage = null) =>
        $"INSERT INTO administration.media_assets (id, purpose, file_name, content_type, size_bytes, checksum, width, height, storage_path, created_by, created_at) VALUES ({Id()}, '{purpose}', 'x.png', '{contentType}', {size}, '{checksum ?? new string('a', 64)}', {width}, {height}, '{storage ?? Convert.ToHexStringLower(Guid.NewGuid().ToByteArray())}', 1, now())";

    [Fact]
    public async Task An_image_row_can_only_describe_an_image_the_platform_accepts_and_a_file_that_is_a_random_name_not_a_path()
    {
        (await RefusedByAsync(Asset(purpose: "favicon"))).ShouldBe("23514:ck_media_assets_purpose");
        (await RefusedByAsync(Asset(contentType: "image/gif"))).ShouldBe("23514:ck_media_assets_content_type");
        (await RefusedByAsync(Asset(contentType: "text/html"))).ShouldBe("23514:ck_media_assets_content_type");
        (await RefusedByAsync(Asset(size: 0))).ShouldBe("23514:ck_media_assets_size");
        (await RefusedByAsync(Asset(width: 0))).ShouldBe("23514:ck_media_assets_size");
        (await RefusedByAsync(Asset(height: -1))).ShouldBe("23514:ck_media_assets_size");
        (await RefusedByAsync(Asset(checksum: new string('A', 64)))).ShouldBe("23514:ck_media_assets_checksum", "lower-case hexadecimal only");
        (await RefusedByAsync(Asset(checksum: new string('a', 63)))).ShouldBe("23514:ck_media_assets_checksum");
        (await RefusedByAsync(Asset(storage: "../../etc/passwd"))).ShouldBe("23514:ck_media_assets_storage_path");
        (await RefusedByAsync(Asset(storage: "logo.png"))).ShouldBe("23514:ck_media_assets_storage_path");
        (await RefusedByAsync(Asset(storage: new string('a', 31)))).ShouldBe("23514:ck_media_assets_storage_path");
        (await RefusedByAsync(Asset(storage: new string('A', 32)))).ShouldBe("23514:ck_media_assets_storage_path");
    }

    [Fact]
    public async Task A_file_belongs_to_one_row_for_ever_deleted_rows_included()
    {
        var storage = Convert.ToHexStringLower(Guid.NewGuid().ToByteArray());

        try
        {
            await AdminDb.ExecuteAsync(Asset(storage: storage));
            await AdminDb.ExecuteAsync("UPDATE administration.media_assets SET is_deleted = true WHERE storage_path = @storage", ("storage", storage));

            (await RefusedByAsync(Asset(storage: storage))).ShouldBe("23505:ux_media_assets_storage_path");
        }
        finally
        {
            await AdminDb.ExecuteAsync("DELETE FROM administration.media_assets WHERE storage_path = @storage", ("storage", storage));
        }
    }

    // ---- login_page_settings ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_page_can_only_point_at_a_picture_that_exists()
    {
        await SettingsKit.ForgetLoginPageAsync();
        await AdminDb.ExecuteAsync("DELETE FROM administration.login_page_settings");

        try
        {
            (await RefusedByAsync($"INSERT INTO administration.login_page_settings (id, logo_asset_id, created_by, created_at) VALUES ({Id()}, 987654321987, 1, now())"))
                .ShouldBe("23503:fk_login_page_settings_logo_asset");
            (await RefusedByAsync($"INSERT INTO administration.login_page_settings (id, background_asset_id, created_by, created_at) VALUES ({Id()}, 987654321987, 1, now())"))
                .ShouldBe("23503:fk_login_page_settings_background_asset");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task The_application_role_may_do_what_the_service_does_to_these_tables_and_nothing_to_their_structure()
    {
        // The service connects as erp_administration_app: the default privileges of the schema give it the tables of this migration like every other.
        await using var connection = new NpgsqlConnection(CompanyERP.TestSupport.TestDatabases.AdministrationApp);
        await connection.OpenAsync(Ct);

        foreach (var table in new[] { "appearance_policies", "themes", "login_page_settings", "media_assets" })
        {
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM administration.{table}", connection);
            (await count.ExecuteScalarAsync(Ct)).ShouldNotBeNull();

            await using var ddl = new NpgsqlCommand($"ALTER TABLE administration.{table} ADD COLUMN hacked int", connection);
            var refused = await Should.ThrowAsync<PostgresException>(() => ddl.ExecuteNonQueryAsync(Ct));
            refused.SqlState.ShouldBe("42501");
        }
    }
}
