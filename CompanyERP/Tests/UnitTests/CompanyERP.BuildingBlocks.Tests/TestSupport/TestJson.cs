using System.Text.Json;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.TestSupport;

internal static class TestJson
{
    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    public static string? StringProperty(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : null;
}
