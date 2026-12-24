using System.Text.Json;
using CompanyERP.Contracts.Authorization;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>A charge as a person enters it: an amount in a currency, or a percentage when there is none.</summary>
internal sealed record Charge(long Type, decimal Value, string? Currency = "USD", string? Description = null)
{
    public object Body() => new { chargeTypeId = Type, description = Description, basis = Currency is null ? "percentage" : "amount", value = Value, currency = Currency };
}

/// <summary>What the window of a cost sheet sends: everything it shows, with what the test's person has changed in it.</summary>
internal sealed class CostSheetForm
{
    private readonly JsonElement _from;
    private readonly Dictionary<int, (string Key, decimal? Profit, List<object> Charges)> _items;
    private readonly Dictionary<string, decimal?> _rates;
    private List<object> _charges;

    private CostSheetForm(JsonElement sheet, JsonElement figures)
    {
        _from = sheet;
        Profit = ComparisonKit.Number(figures, "profitPercent");
        Remarks = sheet.Text("remarks");
        Stamp = figures.Text("stamp") is { Length: > 0 } stamp ? stamp : "one that is kept has none";
        _charges = Charges(figures.GetProperty("charges"));
        _rates = figures.GetProperty("rates").EnumerateArray().ToDictionary(rate => rate.Text("currency")!, rate => ComparisonKit.Number(rate, "rate"));
        _items = figures.GetProperty("items").EnumerateArray().ToDictionary(
            item => item.GetProperty("number").GetInt32(),
            item => (item.Text("key")!, ComparisonKit.Number(item, "ownProfitPercent"), Charges(item.GetProperty("ownCharges"))));
    }

    public decimal? Profit { get; set; }

    public string? Remarks { get; set; }

    public bool TodaysRates { get; set; }

    public string? Stamp { get; set; }

    public uint? Version { get; set; }

    public static CostSheetForm Of(JsonElement sheet) => new(sheet, sheet.GetProperty("figures"));

    public CostSheetForm At(decimal? profit)
    {
        Profit = profit;
        return this;
    }

    public CostSheetForm With(params Charge[] charges)
    {
        _charges = [.. charges.Select(charge => charge.Body())];
        return this;
    }

    /// <summary>What is set for one item alone: its own profit percentage (null for the one of the sheet) and its own charges.</summary>
    public CostSheetForm For(int item, decimal? profit, params Charge[] charges)
    {
        _items[item] = (_items[item].Key, profit, [.. charges.Select(charge => charge.Body())]);
        return this;
    }

    public CostSheetForm Rate(string currency, decimal? rate)
    {
        _rates[currency] = rate;
        return this;
    }

    public object Body() => new
    {
        profitPercent = Profit,
        charges = _charges,
        items = _items.Values.Select(item => new { key = item.Key, profitPercent = item.Profit, charges = item.Charges }).ToArray(),
        rates = _rates.Select(rate => new { currency = rate.Key, rate = rate.Value }).ToArray(),
        todaysRates = TodaysRates,
        remarks = Remarks,
        version = Version ?? _from.Version(),
        stamp = Stamp,
    };

    private static List<object> Charges(JsonElement charges) =>
    [
        .. charges.EnumerateArray().Select(charge => new Charge(charge.GetProperty("chargeTypeId").GetInt64(), charge.GetProperty("value").GetDecimal(), charge.Text("currency"), charge.Text("description")).Body()),
    ];
}

/// <summary>The company of <see cref="QuotationKit"/>, with the kinds of charges it starts with and a role that approves cost sheets.</summary>
/// <param name="Manager">Holds that role, may view cost sheets, and may do nothing else.</param>
/// <param name="Types">The company's charge types by their codes.</param>
internal sealed record CostWorld(QuotationWorld Quoted, AdminPerson Manager, long Role, string RoleName, IReadOnlyDictionary<string, long> Types)
{
    public AdminPerson Buyer => Quoted.Buyer;

    public long Company => Quoted.Company;

    public long Branch => Quoted.Branch;

    public QuotationSupplier One => Quoted.One;

    public QuotationSupplier Two => Quoted.Two;

    public long Shipping => Types["SHIP"];

    public long Duty => Types["DUTY"];
}

/// <summary>Cost sheets, on the company of <see cref="ComparisonKit"/> (docs/adr/0070).</summary>
internal static class CostSheetKit
{
    public const string Sheets = "/api/v1/operations/cost-sheets";
    public const string ChargeTypes = "/api/v1/operations/charge-types";

    public static string Page => PermissionCodes.Operations.Activity.CostSheets.CostSheet.Page;

    /// <summary>Everything that can be done with cost sheets, and nothing else.</summary>
    public static string[] Costing() => [.. QuotationKit.Records(Page), $"{Page}.export", $"{Page}.print"];

    /// <param name="approver">Whether the company has said who approves cost sheets.</param>
    public static async Task<CostWorld> SetUpAsync(PlatformFixture platform, bool approver = true)
    {
        var quoted = await ComparisonKit.SetUpAsync(platform);
        quoted.Buyer.Allow(Costing());
        var (role, roleName) = await QuotationKit.RoleAsync(platform);
        var manager = await QuotationKit.PersonAsync(quoted, $"{Page}.view");
        manager.HoldRole(role);
        var types = (await QuotationKit.ReadAsync(quoted.Buyer, quoted, $"{ChargeTypes}/options")).EnumerateArray().ToDictionary(type => type.Text("code")!, type => type.Id(), StringComparer.Ordinal);
        var world = new CostWorld(quoted, manager, role, roleName, types);
        if (approver)
        {
            await ChooseApproverAsync(world, role);
        }

        return world;
    }

    /// <summary>Says who approves cost sheets, in the RFQ settings; 0 for nobody.</summary>
    public static async Task<JsonElement> ChooseApproverAsync(CostWorld world, long role)
    {
        var settings = await QuotationKit.ReadAsync(world.Quoted.Creator, world.Quoted, QuotationKit.RfqSettings);
        return await ComparisonKit.OkAsync(world.Quoted.Creator.PutAsync(
            QuotationKit.RfqSettings,
            new { approverRoleId = settings.GetProperty("approverRoleId").GetInt64(), costSheetApproverRoleId = role, version = settings.Version() },
            world.Company,
            world.Branch));
    }

    /// <summary>
    /// The example of the plan: ten gaskets, two valves and fifty bolts, for which the first supplier asks 13.00, 1,180.00 and 2.10 and the second 14.20, 1,100.00 and 2.00. The comparison takes the lowest of
    /// each: 130.00, 2,200.00 and 100.00.
    /// </summary>
    public static async Task<(JsonElement Rfq, JsonElement Comparison)> ComparedAsync(CostWorld world, string? title = null, CustomerSide? side = null)
    {
        var rfq = await QuotationKit.ApprovedRfqAsync(world.Quoted, title, side: side);
        await ComparisonKit.QuoteAsync(world.Quoted, rfq, world.One, [new Answer(13m, DeliveryDays: 14), new Answer(1180m), new Answer(2.10m)]);
        await ComparisonKit.QuoteAsync(world.Quoted, rfq, world.Two, [new Answer(14.20m), new Answer(1100m), new Answer(2m)]);
        var made = await ComparisonKit.CompareAsync(world.Quoted, rfq);
        return (rfq, await ComparisonKit.CompleteAsync(world.Quoted, made, ComparisonForm.Of(made).Quantity(2, 2).Quantity(3, 50).Restamped(await ComparisonKit.PreviewAsync(world.Quoted, made, ComparisonForm.Of(made).Quantity(2, 2).Quantity(3, 50)))));
    }

    public static string At(JsonElement sheet) => QuotationKit.At(Sheets, sheet.Id());

    /// <summary>Makes the cost sheet of an RFQ whose prices have been compared.</summary>
    public static async Task<JsonElement> CostAsync(CostWorld world, JsonElement rfq)
    {
        using var response = await world.Buyer.PostAsync(Sheets, new { rfqId = rfq.Id() }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>The cost sheet of the plan's example as it is made, with nothing in it yet.</summary>
    public static async Task<(CostWorld World, JsonElement Rfq, JsonElement Comparison, JsonElement Sheet)> CostedAsync(PlatformFixture platform)
    {
        var world = await SetUpAsync(platform);
        var (rfq, comparison) = await ComparedAsync(world);
        return (world, rfq, comparison, await CostAsync(world, rfq));
    }

    public static Task<JsonElement> SheetAsync(CostWorld world, JsonElement sheet, AdminPerson? by = null) => QuotationKit.ReadAsync(by ?? world.Buyer, world.Quoted, At(sheet));

    public static Task<HttpResponseMessage> PreviewingAsync(CostWorld world, JsonElement sheet, CostSheetForm form) =>
        world.Buyer.PostAsync($"{At(sheet)}/preview", form.Body(), world.Company, world.Branch);

    public static Task<HttpResponseMessage> SavingAsync(CostWorld world, JsonElement sheet, CostSheetForm form) => world.Buyer.PutAsync(At(sheet), form.Body(), world.Company, world.Branch);

    public static Task<HttpResponseMessage> SubmittingAsync(CostWorld world, JsonElement sheet, CostSheetForm form) =>
        world.Buyer.PostAsync($"{At(sheet)}/submit", form.Body(), world.Company, world.Branch);

    /// <summary>Submits it with 243.00 of shipping for the whole RFQ and ten per cent profit, which is the plan's example.</summary>
    public static Task<JsonElement> SubmitAsync(CostWorld world, JsonElement sheet, CostSheetForm? form = null) =>
        ComparisonKit.OkAsync(SubmittingAsync(world, sheet, form ?? CostSheetForm.Of(sheet).At(10).With(new Charge(world.Shipping, 243m))));

    public static Task<HttpResponseMessage> ApprovingAsync(CostWorld world, JsonElement sheet, AdminPerson? by = null) =>
        (by ?? world.Manager).PostAsync($"{At(sheet)}/approve", new { version = sheet.Version() }, world.Company, world.Branch);

    public static Task<HttpResponseMessage> ReturningAsync(CostWorld world, JsonElement sheet, string? reason, AdminPerson? by = null) =>
        (by ?? world.Manager).PostAsync($"{At(sheet)}/return", new { reason, version = sheet.Version() }, world.Company, world.Branch);

    public static Task<HttpResponseMessage> TakingBackAsync(CostWorld world, JsonElement sheet) =>
        world.Buyer.PostAsync($"{At(sheet)}/change-again", new { version = sheet.Version() }, world.Company, world.Branch);

    /// <summary>What a person's bell says, the newest first.</summary>
    public static async Task<JsonElement[]> BellAsync(AdminPerson person)
    {
        using var response = await person.GetAsync(QuotationKit.Notifications);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray()];
    }

    /// <summary>The totals: cost, charges, profit and what the customer is asked.</summary>
    public static (decimal? Cost, decimal? Charges, decimal? Profit, decimal? Total) Totals(JsonElement answer)
    {
        var figures = ComparisonKit.Figures(answer);
        return (ComparisonKit.Number(figures, "cost"), ComparisonKit.Number(figures, "chargesTotal"), ComparisonKit.Number(figures, "profit"), ComparisonKit.Number(figures, "total"));
    }

    /// <summary>One row for each item: cost, charges, profit, unit price and amount.</summary>
    public static (decimal? Cost, decimal? Charges, decimal? Profit, decimal? UnitPrice, decimal? Amount)[] Rows(JsonElement answer) =>
    [
        .. ComparisonKit.Items(answer).Select(item => (
            ComparisonKit.Number(item, "cost"), ComparisonKit.Number(item, "charges"), ComparisonKit.Number(item, "profit"), ComparisonKit.Number(item, "unitPrice"), ComparisonKit.Number(item, "amount"))),
    ];
}
