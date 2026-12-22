using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Infrastructure;

/// <summary>What Identity said when it would not do something with mail: its stable code and its own words, with every email address taken out again.</summary>
internal static class IdentityMailAnswers
{
    public static async Task<Error> FailureAsync(HttpResponseMessage response, string otherwise, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            return Error.BusinessRule(TextOf(body, "code") ?? MailErrorCodes.DeliveryFailed, WithoutAddresses(TextOf(body, "detail") ?? otherwise));
        }
        catch (JsonException)
        {
            return Error.BusinessRule(MailErrorCodes.DeliveryFailed, otherwise);
        }
    }

    private static string? TextOf(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.String && found.GetString() is { Length: > 0 } text ? text : null;

    private static string WithoutAddresses(string text) =>
        Regex.Replace(text, @"<?[^\s<>""']+@[^\s<>""']+>?", "(address)", RegexOptions.None, TimeSpan.FromSeconds(1));
}
