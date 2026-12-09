using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>What the tests of financial years and periods make, ask and say, written once.</summary>
internal static class FinancialKit
{
    public const string Years = "/api/v1/administration/financial-years";
    public const string Periods = "/api/v1/administration/financial-periods";

    public static string YearUrl(long id) => $"{Years}/{id.ToString(CultureInfo.InvariantCulture)}";

    public static string PeriodUrl(long id) => $"{Periods}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static readonly string[] Actions = ["view", "create", "edit", "delete", "restore", "open", "close", "lock", "reopen", "reopen-locked"];

    /// <summary>Every permission of the Financial Year page, and of the Financial Period page.</summary>
    public static readonly string[] YearPermissions = [.. Actions.Select(action => $"{PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page}.{action}")];

    public static readonly string[] PeriodPermissions = [.. Actions.Select(action => $"{PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Page}.{action}")];

    public static readonly string[] AllPermissions = [.. YearPermissions, .. PeriodPermissions];

    public static string YearPermission(string action) => $"{PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page}.{action}";

    public static string PeriodPermission(string action) => $"{PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Page}.{action}";

    /// <summary>A person who manages financial years and periods, and also companies and branches, and may use no company yet: what a company they make then comes to be in their scope.</summary>
    public static Task<AdminPerson> FinancialManagerAsync(PlatformFixture platform, params string[] more) => AdminPerson.ManagerAsync(platform, [.. AllPermissions, .. more]);

    /// <summary>A person who makes a company of their own and works in it, with every permission over years and periods.</summary>
    public static async Task<(AdminPerson Admin, JsonElement Company)> WorkingAsync(PlatformFixture platform)
    {
        var admin = await FinancialManagerAsync(platform);
        var company = await admin.MakeCompanyAsync();
        admin.UseCompany(company.Id());
        return (admin, company);
    }

    private static string Date(int year, int month, int day) => new DateOnly(year, month, day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The body of a year of the calendar (1 January to 31 December) with the pattern of its periods.</summary>
    public static Dictionary<string, object?> YearForm(int calendarYear = 2026, string? code = null, string? name = null, string? pattern = "monthly", bool active = true) => new()
    {
        ["code"] = code ?? AdminNames.Code("FY"),
        ["name"] = name ?? AdminNames.Name($"Year {calendarYear.ToString(CultureInfo.InvariantCulture)}"),
        ["startDate"] = Date(calendarYear, 1, 1),
        ["endDate"] = Date(calendarYear, 12, 31),
        ["isActive"] = active,
        ["periodPattern"] = pattern,
    };

    public static async Task<JsonElement> MakeYearAsync(this AdminPerson admin, long companyId, int calendarYear = 2026, string? pattern = "monthly", string? code = null, bool active = true)
    {
        using var response = await admin.PostAsync(Years, YearForm(calendarYear, code, pattern: pattern, active: active), companyId);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>A period form: the year it is of, its number, its days.</summary>
    public static Dictionary<string, object?> PeriodForm(long yearId, int? number, string start, string end, string? code = null, string? name = null, bool active = true) => new()
    {
        ["financialYearId"] = yearId,
        ["sequenceNumber"] = number,
        ["code"] = code ?? AdminNames.Code("P"),
        ["name"] = name ?? AdminNames.Name("Period"),
        ["startDate"] = start,
        ["endDate"] = end,
        ["isActive"] = active,
    };

    public static async Task<JsonElement> MakePeriodAsync(this AdminPerson admin, long companyId, long yearId, int? number, string start, string end, string? code = null, string? name = null)
    {
        using var response = await admin.PostAsync(Periods, PeriodForm(yearId, number, start, end, code, name), companyId);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static async Task<JsonElement> GetYearAsync(this AdminPerson admin, long companyId, long yearId)
    {
        using var response = await admin.GetAsync(YearUrl(yearId), companyId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static async Task<JsonElement> GetPeriodAsync(this AdminPerson admin, long companyId, long periodId)
    {
        using var response = await admin.GetAsync(PeriodUrl(periodId), companyId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>Does something to a year or a period (<c>open</c>, <c>close</c>, <c>lock</c>, <c>reopen</c>, <c>activate</c>...) and expects it to work.</summary>
    public static async Task<JsonElement> DoAsync(this AdminPerson admin, string url, string action, long companyId, object? body = null)
    {
        using var response = await admin.PostAsync($"{url}/{action}", body, companyId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{action} {url}: {await response.Content.ReadAsStringAsync(Ct)}");
        return await response.ReadJsonAsync();
    }

    public static long[] PeriodIds(this JsonElement year) => [.. year.GetProperty("periods").EnumerateArray().Select(period => period.Id())];

    public static string[] PeriodStatuses(this JsonElement year) => [.. year.GetProperty("periods").EnumerateArray().Select(period => period.Text("status")!)];

    /// <summary>Opens the year (unless it is open already) and then every one of its periods.</summary>
    public static async Task OpenEverythingAsync(this AdminPerson admin, long companyId, JsonElement year)
    {
        if (year.Text("status") == "Draft")
        {
            await admin.DoAsync(YearUrl(year.Id()), "open", companyId);
        }

        foreach (var id in year.PeriodIds())
        {
            await admin.DoAsync(PeriodUrl(id), "open", companyId);
        }
    }

    /// <summary>Opens everything and then closes every period.</summary>
    public static async Task CloseAllPeriodsAsync(this AdminPerson admin, long companyId, JsonElement year)
    {
        await admin.OpenEverythingAsync(companyId, year);
        foreach (var id in year.PeriodIds())
        {
            await admin.DoAsync(PeriodUrl(id), "close", companyId);
        }
    }

    /// <summary>The rows of a table about financial years or periods as the owner sees them, for a test that must see what the database holds.</summary>
    public static Task<List<string[]>> RowsAsync(string sql, params (string Name, object Value)[] parameters) => AdminDb.RowsAsync(sql, parameters);
}
