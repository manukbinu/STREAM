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

/// <summary>Ways of looking at the JSON the services answer with.</summary>
internal static class TestJsonShapes
{
    /// <summary>The names of an object's properties, in the order they were written.</summary>
    public static string[] PropertyNames(this JsonElement element) => [.. element.EnumerateObject().Select(property => property.Name)];

    /// <summary>The headers of a response as one text, for a failure message.</summary>
    public static string Describe(this HttpResponseMessage response) =>
        $"{(int)response.StatusCode} {string.Join("; ", response.Headers.Concat(response.Content.Headers).Select(header => $"{header.Key}: {string.Join(",", header.Value)}"))}";
}
