using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>Keeps what would have been emailed.</summary>
public sealed class CapturedEmail : IEmailTransport
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> To(string address) => [.. _sent.Where(message => message.To == address)];

    /// <summary>The token in the newest link sent to an address, once <paramref name="count"/> messages have arrived there.</summary>
    public async Task<string> TokenAsync(string address, int count = 1)
    {
        for (var attempt = 0; To(address).Count < count && attempt < 200; attempt++)
        {
            await Task.Delay(25, Ct);
        }

        To(address).Count.ShouldBe(count);
        var match = Regex.Match(To(address)[^1].Body, @"/reset-password#token=([A-Za-z0-9_-]+)");
        match.Success.ShouldBeTrue("the email holds the link");
        return match.Groups[1].Value;
    }
}

/// <summary>Forgetting a password: asking for a link by email, and choosing a new password with it, through the real endpoints.</summary>
[Collection(SharedPlatform.Name)]
public sealed class PasswordResetTests : IDisposable
{
    private const string NewPassword = "a-password-chosen-from-the-link-7";

    private readonly FakeTimeProvider _clock = new(TimeProvider.System.GetUtcNow());
    private readonly CapturedEmail _email = new();
    private readonly ServiceFactory<IdentityApi> _identity;

    public PasswordResetTests() => _identity = new ServiceFactory<IdentityApi>
    {
        Time = _clock,
        ConfigureTestHost = services => services.AddSingleton<IEmailTransport>(_email),
    };

    public void Dispose()
    {
        _identity.Dispose();
        OutboxResidue.ClearFutureDatedAsync().GetAwaiter().GetResult();
    }

    private AuthClient NewClient() => new(_identity.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false }));

    private Task<TestUser> NewUserAsync(bool active = true) => TestAccounts.CreateUserAsync(_identity.Services, active: active);

    private async Task<HttpResponseMessage> ForgotAsync(string usernameOrEmail) =>
        await NewClient().PublicPostAsync("/api/v1/auth/forgot-password", new { usernameOrEmail });

    private async Task<HttpResponseMessage> ResetAsync(string token, string newPassword = NewPassword) =>
        await NewClient().PublicPostAsync("/api/v1/auth/reset-password", new { token, newPassword });

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, string code = "auth.reset_link_invalid")
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe(code);
    }

    [Fact]
    public async Task The_emailed_link_sets_a_new_password_ends_every_session_and_works_only_once()
    {
        var user = await NewUserAsync();
        var signedIn = NewClient();
        await signedIn.SignInAsync(user);

        (await ForgotAsync(user.Email)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var token = await _email.TokenAsync(user.Email);

        (await ResetAsync(token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await signedIn.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized, "a reset signs the person out everywhere");
        (await NewClient().LoginAsync(user.Username, user.Password)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await NewClient().LoginAsync(user.Username, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeRefusedAsync(await ResetAsync(token, "yet-another-password-8"));
    }

    [Fact]
    public async Task Asking_by_username_sends_to_the_accounts_address()
    {
        var user = await NewUserAsync();

        (await ForgotAsync(user.Username)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await _email.TokenAsync(user.Email);
    }

    [Fact]
    public async Task Nothing_tells_whether_an_account_exists_and_nothing_is_sent_to_one_that_cannot_sign_in()
    {
        var inactive = await NewUserAsync(active: false);
        var real = await NewUserAsync();

        (await ForgotAsync("nobody@example.test")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ForgotAsync(inactive.Email)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Email goes out in order, so once this one has arrived the others would have too.
        (await ForgotAsync(real.Email)).Dispose();
        await _email.TokenAsync(real.Email);
        _email.To(inactive.Email).ShouldBeEmpty();
        _email.To("nobody@example.test").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_link_stops_working_after_half_an_hour()
    {
        var user = await NewUserAsync();
        (await ForgotAsync(user.Email)).Dispose();
        var token = await _email.TokenAsync(user.Email);

        _clock.Advance(TimeSpan.FromMinutes(31));

        await ShouldBeRefusedAsync(await ResetAsync(token));
    }

    [Fact]
    public async Task Asking_again_at_once_sends_nothing_and_asking_later_replaces_the_earlier_link()
    {
        var user = await NewUserAsync();
        (await ForgotAsync(user.Email)).Dispose();
        var first = await _email.TokenAsync(user.Email);
        (await ForgotAsync(user.Email)).Dispose();

        _clock.Advance(TimeSpan.FromMinutes(3));
        (await ForgotAsync(user.Email)).Dispose();
        var second = await _email.TokenAsync(user.Email, count: 2);

        await ShouldBeRefusedAsync(await ResetAsync(first));
        (await ResetAsync(second)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_link_is_useless_once_the_password_has_been_changed_another_way()
    {
        var user = await NewUserAsync();
        (await ForgotAsync(user.Email)).Dispose();
        var token = await _email.TokenAsync(user.Email);
        var client = NewClient();
        await client.SignInAsync(user);
        (await client.PostAsync("/api/v1/auth/change-password", new { currentPassword = user.Password, newPassword = "changed-while-signed-in-9" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await ShouldBeRefusedAsync(await ResetAsync(token));
    }

    [Fact]
    public async Task A_password_that_will_not_do_leaves_the_link_usable()
    {
        var user = await NewUserAsync();
        (await ForgotAsync(user.Email)).Dispose();
        var token = await _email.TokenAsync(user.Email);

        await ShouldBeRefusedAsync(await ResetAsync(token, "short"), "validation_failed");
        await ShouldBeRefusedAsync(await ResetAsync(token, user.Password), "auth.password_unacceptable");

        (await ResetAsync(token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_made_up_token_is_refused_and_so_is_a_request_that_is_not_from_the_application()
    {
        await ShouldBeRefusedAsync(await ResetAsync("not-a-token-anybody-was-given"));

        var other = NewClient();
        other.Origin = "https://evil.example";
        (await other.PublicPostAsync("/api/v1/auth/forgot-password", new { usernameOrEmail = "someone" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
