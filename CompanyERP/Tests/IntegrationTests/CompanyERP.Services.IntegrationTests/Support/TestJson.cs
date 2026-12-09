using System.Text.Json;

namespace CompanyERP.Services.IntegrationTests.Support;

internal static class TestJson
{
    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(TestCancellation.Ct);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    public static string? StringProperty(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : null;
}
