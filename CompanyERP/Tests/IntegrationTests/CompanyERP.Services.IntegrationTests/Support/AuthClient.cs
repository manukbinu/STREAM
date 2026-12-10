using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// A stand-in for the browser and the Angular application in front of the real authentication endpoints: it keeps the refresh cookie by hand
/// (so a test can read it, replay an old one, or lose it), sends the headers the application sends, and remembers the access token.
/// </summary>
internal sealed class AuthClient(HttpClient http)
{
    public const string RefreshCookieName = "erp_refresh";

    /// <summary>What the "browser" would send as the refresh cookie. Null: it has none.</summary>
    public string? RefreshCookie { get; set; }

    public string? AccessToken { get; set; }

    /// <summary>The raw <c>Set-Cookie</c> header of the last response that set or cleared the refresh cookie.</summary>
    public string? LastSetCookie { get; private set; }

    public bool SendClientHeader { get; set; } = true;

    public string? Origin { get; set; } = "http://localhost:4200";

    public Task<HttpResponseMessage> LoginAsync(string usernameOrEmail, string password, bool rememberMe = false) =>
        SendAsync(HttpMethod.Post, "/api/v1/auth/login", JsonContent.Create(new { usernameOrEmail, password, rememberMe }), cookie: false, bearer: null);

    public Task<HttpResponseMessage> RefreshAsync() => SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", null, cookie: true, bearer: null);

    public Task<HttpResponseMessage> LogoutAsync() => SendAsync(HttpMethod.Post, "/api/v1/auth/logout", null, cookie: true, bearer: null);

    public Task<HttpResponseMessage> GetAsync(string path, string? bearer = null) =>
        SendAsync(HttpMethod.Get, path, null, cookie: false, bearer: bearer ?? AccessToken, withClientHeader: false);

    public Task<HttpResponseMessage> PostAsync(string path, object body, string? bearer = null) =>
        SendAsync(HttpMethod.Post, path, JsonContent.Create(body), cookie: false, bearer: bearer ?? AccessToken, withClientHeader: false);

    /// <summary>A call the application makes with nobody signed in (the forgotten-password ones), with the headers that go with it.</summary>
    public Task<HttpResponseMessage> PublicPostAsync(string path, object body) => SendAsync(HttpMethod.Post, path, JsonContent.Create(body), cookie: false, bearer: null);

    /// <summary>Signs in and expects it to work; leaves the access token and cookie in place.</summary>
    public async Task SignInAsync(TestUser user, bool rememberMe = false)
    {
        using var response = await LoginAsync(user.Username, user.Password, rememberMe);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content, bool cookie, string? bearer, bool withClientHeader = true)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };

        if (withClientHeader && SendClientHeader)
        {
            request.Headers.Add("X-Erp-Client", "web");
        }

        if (Origin is not null && withClientHeader)
        {
            request.Headers.Add("Origin", Origin);
        }

        if (cookie && RefreshCookie is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshCookieName}={RefreshCookie}");
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        var response = await http.SendAsync(request, Ct);
        await RememberAsync(response);
        return response;
    }

    private async Task RememberAsync(HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("Set-Cookie", out var headers))
        {
            foreach (var header in headers.Where(h => h.StartsWith(RefreshCookieName + "=", StringComparison.Ordinal)))
            {
                LastSetCookie = header;
                var value = header[(RefreshCookieName.Length + 1)..].Split(';')[0];
                var cleared = value.Length == 0 || header.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase);
                RefreshCookie = cleared ? null : value;
            }
        }

        if (response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            var text = await response.Content.ReadAsStringAsync(Ct);
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("accessToken", out var token))
            {
                AccessToken = token.GetString();
            }
        }
    }
}
