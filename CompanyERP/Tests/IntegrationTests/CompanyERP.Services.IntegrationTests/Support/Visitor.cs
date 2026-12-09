using System.Net.Http.Headers;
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

    private Visitor(PlatformFixture platform, AuthClient identity, TestUser user)
    {
        _platform = platform;
        Identity = identity;
        User = user;
        _administration = platform.Administration.CreateClient();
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
