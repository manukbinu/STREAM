using System.Net.Http.Headers;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Whatever a token looks like, Identity's key is the only thing that makes one valid. Every one of these is refused by a service
/// other than Identity, which has only the public key and the rules of what an access token is.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ForgedTokenTests(PlatformFixture platform)
{
    private const string Probe = "/api/v1/test-probe/signed-in";

    private async Task<(string RealToken, string KeyId, TestUser User, long SessionId)> RealSessionAsync()
    {
        var user = await TestAccounts.CreateUserAsync(platform.Identity.Services);
        var client = new AuthClient(platform.Identity.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false }));
        await client.SignInAsync(user);

        var token = client.AccessToken!;
        return (token, TokenForge.KeyIdOf(token), user, TokenForge.SessionIdOf(token));
    }

    private async Task<(HttpStatusCode Status, string? Code)> TryAsync(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Probe);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await platform.Administration.CreateClient().SendAsync(request, Ct);
        return (response.StatusCode, (await response.ReadJsonAsync()).StringProperty("code"));
    }

    [Fact]
    public async Task The_real_token_is_accepted_by_the_other_service()
    {
        var (token, _, _, _) = await RealSessionAsync();

        (await TryAsync(token)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_token_that_is_wrong_in_any_way_is_refused_as_invalid()
    {
        var (_, keyId, user, session) = await RealSessionAsync();

        var forgeries = new Dictionary<string, string>
        {
            ["signed by a stranger who claims the real key id"] = TokenForge.SignedByAStranger(keyId, user.Id, session),
            ["signed by a stranger with a key id nobody knows"] = TokenForge.SignedByAStranger("a-key-nobody-knows", user.Id, session),
            ["an HMAC token keyed with the public key"] = TokenForge.HmacKeyedWithThePublicKey(keyId, user.Id, session),
            ["a token that needs no signature"] = TokenForge.Unsigned(user.Id, session),
            ["right key, wrong issuer"] = TokenForge.WithTheRealKey(keyId, user.Id, session, issuer: "someone-else"),
            ["right key, wrong audience"] = TokenForge.WithTheRealKey(keyId, user.Id, session, audience: "another-api"),
            ["right key, but not typed as an access token"] = TokenForge.WithTheRealKey(keyId, user.Id, session, type: "JWT"),
            ["not a token at all"] = "this is not a token",
            ["two parts only"] = "abc.def",
        };

        foreach (var (name, token) in forgeries)
        {
            var (status, code) = await TryAsync(token);

            status.ShouldBe(HttpStatusCode.Unauthorized, name);
            code.ShouldBe("auth.invalid_token", name);
        }
    }

    [Fact]
    public async Task A_token_with_the_right_key_that_is_out_of_date_is_expired_not_invalid()
    {
        var (_, keyId, user, session) = await RealSessionAsync();

        var expired = TokenForge.WithTheRealKey(keyId, user.Id, session, issuedAgo: TimeSpan.FromMinutes(30));

        var (status, code) = await TryAsync(expired);
        status.ShouldBe(HttpStatusCode.Unauthorized);
        code.ShouldBe("auth.token_expired");
    }

    [Fact]
    public async Task A_good_token_for_a_person_who_does_not_exist_is_refused()
    {
        var (_, keyId, _, session) = await RealSessionAsync();

        var (status, code) = await TryAsync(TokenForge.WithTheRealKey(keyId, userId: 987_654_321_012, session));

        status.ShouldBe(HttpStatusCode.Unauthorized);
        code.ShouldBe("auth.account_inactive");
    }

    [Fact]
    public async Task A_token_for_someone_else_is_not_made_valid_by_a_good_session_number()
    {
        // Claims are the token's own; what makes it valid is the signature. A forged token that names a real user and a real session is
        // refused because it is not signed by Identity, whatever it names.
        var (_, keyId, user, session) = await RealSessionAsync();

        var (status, _) = await TryAsync(TokenForge.SignedByAStranger(keyId, user.Id, session));

        status.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
