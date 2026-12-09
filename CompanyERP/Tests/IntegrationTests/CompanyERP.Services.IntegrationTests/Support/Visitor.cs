using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// A person who has really signed in through Identity (a real password check, a real session, a real access token) and who then uses the
/// services with that token, as the application does. Made straight in the database the way the administration screens eventually will.
/// </summary>
internal sealed class Visitor
{
    private readonly PlatformFixture _platform;
    private readonly HttpClient _administration;
    private readonly HttpClient _identityApi;

    private Visitor(PlatformFixture platform, AuthClient identity, TestUser user)
    {
        _platform = platform;
        Identity = identity;
        User = user;
        _administration = platform.Administration.CreateClient();
        _identityApi = platform.Identity.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
    }

    public TestUser User { get; }

    /// <summary>The "browser" at Identity: it holds the access token and the refresh cookie.</summary>
    public AuthClient Identity { get; }

    public string AccessToken => Identity.AccessToken!;

    public static async Task<Visitor> SignInAsync(PlatformFixture platform, bool mustChangePassword = false, params string[] roleCodes)
    {
        var user = await TestAccounts.CreateUserAsync(platform.Identity.Services, null, mustChangePassword, true, roleCodes);
        return await SignInAsync(platform, user);
    }

    public static async Task<Visitor> SignInAsync(PlatformFixture platform, TestUser user)
    {
        var client = new AuthClient(platform.Identity.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false }));
        await client.SignInAsync(user);
        return new Visitor(platform, client, user);
    }

    /// <summary>A request to Identity with this person's token.</summary>
    public Task<HttpResponseMessage> AtIdentityAsync(string path) => Identity.GetAsync(path);

    /// <summary>
    /// Any request to Identity's public API with this person's token (or, with <paramref name="bearer"/> given, with another's; with <paramref name="anonymous"/>,
    /// with none), a JSON body if one is given, and the extra headers (the working-context headers, say).
    /// </summary>
    public async Task<HttpResponseMessage> IdentityAsync(
        HttpMethod method,
        string path,
        object? body = null,
        string? bearer = null,
        bool anonymous = false,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (!anonymous)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer ?? AccessToken);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.Add(name, value);
        }

        return await _identityApi.SendAsync(request, Ct);
    }

    public Task<HttpResponseMessage> IdentityGetAsync(string path) => IdentityAsync(HttpMethod.Get, path);

    public Task<HttpResponseMessage> IdentityPostAsync(string path, object? body = null) => IdentityAsync(HttpMethod.Post, path, body);

    public Task<HttpResponseMessage> IdentityPutAsync(string path, object body) => IdentityAsync(HttpMethod.Put, path, body);

    public Task<HttpResponseMessage> IdentityDeleteAsync(string path) => IdentityAsync(HttpMethod.Delete, path);

    /// <summary>A request to Administration with this person's token (or, with <paramref name="bearer"/> given, with another's).</summary>
    public Task<HttpResponseMessage> AtAdministrationAsync(HttpMethod method, string path, string? json = null, string? bearer = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer ?? AccessToken);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return SendAsync(_administration, request);
    }

    /// <summary>The same request through the gateway, which is how the application reaches the services.</summary>
    public async Task<HttpResponseMessage> ThroughTheGatewayAsync(HttpMethod method, string path, string? json = null)
    {
        using var client = _platform.Gateway.CreateClient();
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await SendAsync(client, request);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpRequestMessage request)
    {
        using (request)
        {
            return await client.SendAsync(request, Ct);
        }
    }
}
