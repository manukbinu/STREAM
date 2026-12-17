using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Manufacturers for the tests (docs/adr/0063): a manufacturer is a supplier of the company's Manufacturer category, so it is made as a supplier, in a branch, by someone who may add suppliers.
/// A company made through the API has the Manufacturer category from the first day, so a test needs nothing but a person, a company and a branch.
/// </summary>
internal static class MakerKit
{
    private const string Suppliers = "/api/v1/operations/suppliers";
    private const string Categories = "/api/v1/operations/supplier-categories";
    private const string Since = "2026-03-01";

    private static long _made;

    /// <summary>
    /// A new ID for a manufacturer, in the order the manufacturers are made: a manufacturer is listed by its ID and its name ("MFR-000007 · COMEM"), so manufacturers made in the order of their names
    /// are listed in that order, which is how a test can say what it reads.
    /// </summary>
    public static string NextCode() => $"MFR-{Interlocked.Increment(ref _made):D6}";

    /// <summary>What a person needs to add and change manufacturers: the supplier page's records.</summary>
    public static string[] Rights()
    {
        var page = PermissionCodes.Operations.Basic.Suppliers.Supplier.Page;
        return [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];
    }

    /// <summary>The id of the company's Manufacturer category, as the dropdown of categories offers it.</summary>
    public static async Task<long> CategoryAsync(AdminPerson person, long company, long? branch = null)
    {
        using var response = await person.GetAsync($"{Categories}/options", company, branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.ReadJsonAsync()).EnumerateArray().Single(option => option.GetProperty("isManufacturer").GetBoolean()).Id();
    }

    /// <summary>The body of a manufacturer as a supplier: a code (the manufacturer's ID, new unless given), a name, the category and what else is said.</summary>
    public static async Task<Dictionary<string, object?>> BodyAsync(
        AdminPerson person,
        long company,
        long branch,
        string name,
        string? code = null,
        string? countryCode = null,
        string? email = null,
        IEnumerable<string>? aliases = null,
        bool active = true,
        object? more = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["code"] = code ?? NextCode(),
            ["name"] = name,
            ["activeFrom"] = Since,
            ["supplierCategoryId"] = await CategoryAsync(person, company, branch),
            ["countryCode"] = countryCode,
            ["email"] = email,
            ["isActive"] = active,
        };

        if (!active)
        {
            body["inactiveReason"] = "Not used any more";
        }

        if (aliases is not null)
        {
            body["aliases"] = aliases.ToArray();
        }

        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(more);
        }

        return body;
    }

    /// <summary>Makes a manufacturer (a supplier of the Manufacturer category) as this person, in this branch.</summary>
    public static async Task<JsonElement> MakeAsync(
        AdminPerson person,
        long company,
        long branch,
        string name,
        string? code = null,
        string? countryCode = null,
        string? email = null,
        IEnumerable<string>? aliases = null,
        bool active = true,
        object? more = null)
    {
        var body = await BodyAsync(person, company, branch, name, code, countryCode, email, aliases, active, more);
        using var response = await person.PostAsync(Suppliers, body, company, branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>How a manufacturer is named wherever a name alone would not tell two apart: its ID, a dot, its name.</summary>
    public static string Label(JsonElement manufacturer) => $"{manufacturer.GetProperty("code").GetString()} · {manufacturer.GetProperty("name").GetString()}";

    public static string Label(string code, string name) => $"{code} · {name}";

    /// <summary>The name in a label ("MFR-000007 · COMEM" is "COMEM").</summary>
    public static string NameOf(string? label)
    {
        var at = label?.IndexOf(" · ", StringComparison.Ordinal) ?? -1;
        return label is null ? string.Empty : at < 0 ? label : label[(at + 3)..];
    }

    /// <summary>Switches a supplier off, for a reason, as this person.</summary>
    public static async Task<JsonElement> DeactivateAsync(AdminPerson person, long company, long branch, long supplierId)
    {
        using var response = await person.PostAsync($"{Suppliers}/{supplierId.ToString(CultureInfo.InvariantCulture)}/deactivate", new { reason = "No longer trading" }, company, branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }
}
