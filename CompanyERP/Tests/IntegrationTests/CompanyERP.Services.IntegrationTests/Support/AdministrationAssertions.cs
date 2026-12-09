using System.Text.Json;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>What the tests of the Administration endpoints ask of an answer, said once.</summary>
internal static class AdminAssert
{
    /// <summary>The answer is this status with a problem document of the platform's contract, carrying this stable code. Returns the problem.</summary>
    public static async Task<JsonElement> ProblemAsync(this HttpResponseMessage response, HttpStatusCode status, string? code = null)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(status, text);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json", text);

        var problem = JsonDocument.Parse(text).RootElement.Clone();
        if (code is not null)
        {
            problem.StringProperty("code").ShouldBe(code, text);
        }

        // Whatever went wrong, the answer never shows how the service is made.
        foreach (var leak in new[] { "Npgsql", "System.", "   at ", "StackTrace", "Microsoft.", "SELECT ", "INSERT ", "xmin" })
        {
            text.ShouldNotContain(leak, Case.Sensitive);
        }

        return problem;
    }

    /// <summary>The messages the problem reports for one field of the form (empty when there are none).</summary>
    public static string[] FieldErrors(this JsonElement problem, string field) =>
        problem.TryGetProperty("errors", out var errors) && errors.TryGetProperty(field, out var messages)
            ? [.. messages.EnumerateArray().Select(message => message.GetString()!)]
            : [];

    /// <summary>The names of the fields a problem reports, in order.</summary>
    public static string[] FieldsOf(this JsonElement problem) =>
        problem.TryGetProperty("errors", out var errors) ? [.. errors.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)] : [];

    /// <summary>
    /// The two answers describe the same record: the same fields with the same values. A time is compared to the millisecond, because a time the service has
    /// just made is held with more digits than the database keeps, and what is read back later has only those.
    /// </summary>
    public static void ShouldBeTheSameRecordAs(this JsonElement actual, JsonElement expected)
    {
        actual.PropertyNames().ShouldBe(expected.PropertyNames(), ignoreOrder: true);

        foreach (var property in expected.EnumerateObject())
        {
            var value = actual.GetProperty(property.Name);
            if (property.Name.EndsWith("At", StringComparison.Ordinal) && property.Value.ValueKind == JsonValueKind.String)
            {
                DateTimeOffset.Parse(value.GetString()!, System.Globalization.CultureInfo.InvariantCulture)
                    .ShouldBe(DateTimeOffset.Parse(property.Value.GetString()!, System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromMilliseconds(1), property.Name);
            }
            else
            {
                value.GetRawText().ShouldBe(property.Value.GetRawText(), property.Name);
            }
        }
    }

    public static long Id(this JsonElement record) => record.GetProperty("id").GetInt64();

    public static uint Version(this JsonElement record) => record.GetProperty("version").GetUInt32();

    public static string? Text(this JsonElement record, string name) =>
        record.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;

    public static bool Flag(this JsonElement record, string name) => record.GetProperty(name).GetBoolean();

    public static bool IsNull(this JsonElement record, string name) => record.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Null;
}
