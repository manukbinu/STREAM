using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// What the tests of the settings of Stage 8 need: the people who may change them, and a way to put back what a test changed. The organization's defaults and the sign-in page are
/// shared by every test of the database (there is one of each for the whole organization), so a test changes only what is its own (settings no other test uses) and takes it away
/// again in <c>finally</c>, even when it fails.
/// </summary>
internal static class SettingsKit
{
    public const string AppearanceUrl = "/api/v1/settings/appearance";
    public const string PreferencesUrl = "/api/v1/settings/preferences";
    public const string DefaultsUrl = "/api/v1/settings/organization-defaults";
    public const string ThemesUrl = "/api/v1/settings/themes";
    public const string LoginPageUrl = "/api/v1/settings/login-page";
    public const string MediaUrl = "/api/v1/settings/media";
    public const string BrandingUrl = "/api/v1/public/branding";

    /// <summary>A person who may read and change the organization's defaults and the sign-in page: and nothing else.</summary>
    public static Task<AdminPerson> AdministratorAsync(PlatformFixture platform) =>
        AdminPerson.CreateAsync(
            platform,
            PermissionCodes.Settings.OrganizationDefaults.View,
            PermissionCodes.Settings.OrganizationDefaults.Edit,
            PermissionCodes.Settings.LoginPage.View,
            PermissionCodes.Settings.LoginPage.Edit);

    /// <summary>A signed-in person with no permission at all: every person of the organization may keep their own appearance, and that is all they may do here.</summary>
    public static Task<AdminPerson> EveryoneAsync(PlatformFixture platform) => AdminPerson.CreateAsync(platform);

    /// <summary>The body of a save of the organization's defaults.</summary>
    public static string Defaults(params (string Key, string? Value, bool Locked)[] entries) =>
        "{\"settings\":{" + string.Join(',', entries.Select(entry => $"{JsonSerializer.Serialize(entry.Key)}:{{\"value\":{JsonSerializer.Serialize(entry.Value)},\"locked\":{(entry.Locked ? "true" : "false")}}}")) + "}}";

    /// <summary>The body of a save of a person's own choices.</summary>
    public static string Choices(params (string Key, string? Value)[] choices) =>
        "{\"settings\":{" + string.Join(',', choices.Select(choice => $"{JsonSerializer.Serialize(choice.Key)}:{JsonSerializer.Serialize(choice.Value)}")) + "}}";

    /// <summary>An object of text to text, as a dictionary.</summary>
    public static Dictionary<string, string> Map(JsonElement element) =>
        element.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString()!, StringComparer.Ordinal);

    /// <summary>The settings these tests changed, taken away for good (rows, not flags: the test database is long-lived). Each test passes the settings it used and no other.</summary>
    public static Task ForgetOrganizationDefaultsAsync(params string[] keys) =>
        AdminDb.ExecuteAsync("DELETE FROM administration.appearance_policies WHERE setting_key = ANY(@keys)", ("keys", keys));

    /// <summary>The sign-in page as nobody had said anything about it, and every image it ever had gone with it.</summary>
    public static async Task ForgetLoginPageAsync()
    {
        await AdminDb.ExecuteAsync("UPDATE administration.login_page_settings SET headline = NULL, message = NULL, accent_color = NULL, background_color = NULL, logo_asset_id = NULL, background_asset_id = NULL");
        await AdminDb.ExecuteAsync("DELETE FROM administration.media_assets");
    }

    /// <summary>The themes of one organization or person, taken away for good.</summary>
    public static Task ForgetThemesAsync(params long[] ids) =>
        AdminDb.ExecuteAsync("DELETE FROM administration.themes WHERE id = ANY(@ids)", ("ids", ids));

    /// <summary>The themes the organization has, whoever made them, taken away for good: the organization's themes are shared by every test of the database.</summary>
    public static Task ForgetOrganizationThemesAsync() => AdminDb.ExecuteAsync("DELETE FROM administration.themes WHERE scope = 'organization'");

    /// <summary>A request to the Administration service with the person's token and a body that is not JSON (a form with a file in it).</summary>
    public static async Task<HttpResponseMessage> SendAsync(PlatformFixture platform, AdminPerson person, HttpMethod method, string path, HttpContent content, bool throughTheGateway = false)
    {
        using var client = throughTheGateway ? platform.Gateway.CreateClient() : platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person.Token);
        return await client.SendAsync(request, Ct);
    }

    /// <summary>A form with a file part and a purpose part, the way a browser sends one. The type the part declares is whatever the test says: the server must not care.</summary>
    public static MultipartFormDataContent Upload(byte[] file, string? purpose = "login-logo", string fileName = "logo.png", string declaredType = "image/png", string partName = "file")
    {
        var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = MediaTypeHeaderValue.Parse(declaredType);
        form.Add(part, partName, fileName);
        if (purpose is not null)
        {
            form.Add(new StringContent(purpose), "purpose");
        }

        return form;
    }

    public static Task<HttpResponseMessage> UploadAsync(PlatformFixture platform, AdminPerson person, byte[] file, string? purpose = "login-logo", string fileName = "logo.png", string declaredType = "image/png", bool throughTheGateway = false) =>
        SendAsync(platform, person, HttpMethod.Post, MediaUrl, Upload(file, purpose, fileName, declaredType), throughTheGateway);

    /// <summary>The names of the files in the media folder of the run, in order.</summary>
    public static string[] FilesIn(PlatformFixture platform) =>
        Directory.Exists(platform.MediaFolder) ? [.. Directory.GetFiles(platform.MediaFolder).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)] : [];

    public static string[] ErrorFields(JsonElement problem) => problem.FieldsOf();
}
