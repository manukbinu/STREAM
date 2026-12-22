using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Identity.Application.Abstractions;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>What sending and reading through Microsoft 365 have in common: the application signs in as itself, with no mailbox password, and Microsoft says in its own words what it refuses.</summary>
internal static class MicrosoftGraph
{
    public const string HttpClientName = "microsoft-graph";

    /// <summary>The only place a token is ever sent to.</summary>
    public const string Root = "https://graph.microsoft.com/v1.0/";

    /// <summary>The address of something that belongs to a mailbox. What comes from outside in <paramref name="path"/> has to be escaped already.</summary>
    public static Uri Of(string mailbox, string path) => new($"{Root}users/{Uri.EscapeDataString(mailbox)}/{path}");

    /// <summary>The token of the application's sign-in, or why it was refused, in words an administrator can act on.</summary>
    public static async Task<(string? Token, string? Refusal)> SignInAsync(HttpClient http, MailRoute route, CancellationToken cancellationToken)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = route.ClientId ?? string.Empty,
            ["client_secret"] = route.ClientSecret ?? string.Empty,
            ["scope"] = "https://graph.microsoft.com/.default",
        });
        using var answer = await http.PostAsync(
            new Uri($"https://login.microsoftonline.com/{Uri.EscapeDataString(route.TenantId ?? string.Empty)}/oauth2/v2.0/token"),
            form,
            cancellationToken);
        return answer.IsSuccessStatusCode
            ? ((await answer.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("access_token").GetString(), null)
            : (null, $"Microsoft refused the sign-in. Check the tenant ID, client ID and client secret. {await ReasonAsync(answer, cancellationToken)}");
    }

    /// <summary>Microsoft's own words, shortened. No answer repeats the secret that was sent.</summary>
    public static async Task<string> ReasonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.TryGetProperty("error_description", out var description))
            {
                text = description.GetString() ?? string.Empty;
            }
            else if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var detail))
            {
                text = detail.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
            // Not JSON: say the status only.
            text = string.Empty;
        }

        var line = text.Split('\n')[0].Trim();
        return $"({(int)response.StatusCode}) {(line.Length > 300 ? line[..300] : line)}";
    }
}
