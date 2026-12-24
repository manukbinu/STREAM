using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>What a supplier answers for one item.</summary>
internal sealed record Answer(decimal Price, string Currency = "USD", int? DeliveryDays = null);

/// <summary>What the window of a price comparison sends: everything it shows, with what the test's person has changed in it.</summary>
internal sealed class ComparisonForm
{
    private readonly Dictionary<int, Dictionary<string, object?>> _lines;
    private readonly Dictionary<string, decimal?> _rates;
    private readonly JsonElement _from;

    private ComparisonForm(JsonElement comparison, JsonElement figures)
    {
        _from = comparison;
        Currency = figures.Text("currency");
        Remarks = comparison.Text("remarks");
        Stamp = figures.Text("stamp");
        _rates = figures.GetProperty("rates").EnumerateArray().ToDictionary(rate => rate.Text("currency")!, rate => rate.IsNull("rate") ? (decimal?)null : rate.GetProperty("rate").GetDecimal());
        _lines = figures.GetProperty("items").EnumerateArray().ToDictionary(
            item => item.GetProperty("number").GetInt32(),
            item => new Dictionary<string, object?>
            {
                ["key"] = item.Text("key"),
                ["quantity"] = item.GetProperty("quantity").GetDecimal(),
                ["unitId"] = item.IsNull("unitId") ? null : item.GetProperty("unitId").GetInt64(),
                ["choice"] = item.Text("choice"),
                ["supplierId"] = item.IsNull("chosenSupplierId") ? null : item.GetProperty("chosenSupplierId").GetInt64(),
                ["reason"] = item.Text("reason"),
            });
    }

    public string? Currency { get; set; }

    public string? Remarks { get; set; }

    public bool TodaysRates { get; set; }

    public string? Stamp { get; set; }

    public static ComparisonForm Of(JsonElement comparison) => new(comparison, comparison.GetProperty("figures"));

    /// <summary>The same with the figures a preview answered, as the window holds them then.</summary>
    public static ComparisonForm Of(JsonElement comparison, JsonElement figures) => new(comparison, figures);

    public ComparisonForm Select(int item, QuotationSupplier supplier, string? reason = null) => Set(item, "supplier", supplier.Id, reason);

    public ComparisonForm Say(int item, string choice, string? reason = null) => Set(item, choice, null, reason);

    public ComparisonForm Quantity(int item, decimal quantity)
    {
        _lines[item]["quantity"] = quantity;
        return this;
    }

    public ComparisonForm Unit(int item, long? unit)
    {
        _lines[item]["unitId"] = unit;
        return this;
    }

    public ComparisonForm Rate(string currency, decimal? rate)
    {
        _rates[currency] = rate;
        return this;
    }

    /// <summary>The window has shown what a preview answered, so what it sends is judged against those prices.</summary>
    public ComparisonForm Restamped(JsonElement preview)
    {
        Stamp = ComparisonKit.Figures(preview).Text("stamp");
        return this;
    }

    /// <summary>Another currency to compare in: the window sends no rates with it, so the day's are taken.</summary>
    public ComparisonForm In(string? currency)
    {
        Currency = currency;
        _rates.Clear();
        return this;
    }

    public object Body(bool acknowledged = false) => new
    {
        currency = Currency,
        rates = _rates.Select(rate => new { currency = rate.Key, rate = rate.Value }).ToArray(),
        todaysRates = TodaysRates,
        remarks = Remarks,
        lines = _lines.Values.ToArray(),
        version = _from.Version(),
        stamp = Stamp,
        acknowledged,
    };

    private ComparisonForm Set(int item, string choice, long? supplier, string? reason)
    {
        (_lines[item]["choice"], _lines[item]["supplierId"], _lines[item]["reason"]) = (choice, supplier, reason);
        return this;
    }
}

/// <summary>Price comparisons, on the company of <see cref="QuotationKit"/> (docs/adr/0069).</summary>
internal static class ComparisonKit
{
    public const string Comparisons = "/api/v1/operations/price-comparisons";

    public static string Page => PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Page;

    /// <summary>Everything that can be done with price comparisons, and nothing else.</summary>
    public static string[] Comparing() => [.. QuotationKit.Records(Page), $"{Page}.export", $"{Page}.print"];

    /// <summary>The company of the tests of quotations, whose buyer may compare prices as well.</summary>
    public static async Task<QuotationWorld> SetUpAsync(PlatformFixture platform)
    {
        var world = await QuotationKit.SetUpAsync(platform);
        world.Buyer.Allow(Comparing());
        return world;
    }

    /// <summary>Puts a supplier's quotation in by hand, with these answers for the RFQ's lines in their order (null for no price), and says that somebody has looked at it.</summary>
    public static async Task<JsonElement> QuoteAsync(QuotationWorld world, JsonElement rfq, QuotationSupplier supplier, Answer?[] answers, string? validUntil = null, bool check = true, string? remarks = null)
    {
        var draft = await QuotationKit.ReadAsync(world.Buyer, world, $"{QuotationKit.Quotations}/draft?rfqId={rfq.Id()}&supplierId={supplier.Id}");
        var lines = QuotationKit.LinesOf(draft).Select((line, at) => (Line: line, Answer: at < answers.Length ? answers[at] : null))
            .Select(pair => new { rfqLineId = pair.Line.GetProperty("rfqLineId").GetInt64(), unitPrice = pair.Answer?.Price, currency = pair.Answer?.Currency, deliveryDays = pair.Answer?.DeliveryDays })
            .ToArray();
        using var response = await world.Buyer.PostAsync(QuotationKit.Quotations, new { rfqId = rfq.Id(), supplierId = supplier.Id, validUntil, remarks, lines }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var quotation = await response.ReadJsonAsync();
        return check ? await CheckAsync(world, quotation.Id()) : quotation;
    }

    /// <summary>Changes what a supplier answered in one version of its quotation, by the numbers of the items: null takes the answer away, and what is not named stays.</summary>
    public static async Task<HttpResponseMessage> AnswerAsync(QuotationWorld world, JsonElement quotation, int version, params (int Number, Answer? Answer)[] answers) =>
        await world.Buyer.PutAsync(
            QuotationKit.At(QuotationKit.Quotations, quotation.Id()),
            new
            {
                versionNumber = version,
                rowVersion = QuotationKit.VersionOf(quotation, version).GetProperty("rowVersion").GetUInt32(),
                lines = answers.Select(answer => new { number = answer.Number, unitPrice = answer.Answer?.Price, currency = answer.Answer?.Currency, deliveryDays = answer.Answer?.DeliveryDays }).ToArray(),
            },
            world.Company,
            world.Branch);

    public static async Task<JsonElement> AnsweredAsync(QuotationWorld world, JsonElement quotation, int version, params (int Number, Answer? Answer)[] answers)
    {
        using var response = await AnswerAsync(world, quotation, version, answers);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await CheckAsync(world, quotation.Id());
    }

    private static async Task<JsonElement> CheckAsync(QuotationWorld world, long quotation)
    {
        using var response = await world.Buyer.PostAsync($"{QuotationKit.At(QuotationKit.Quotations, quotation)}/check", null, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static string At(JsonElement comparison) => QuotationKit.At(Comparisons, comparison.Id());

    public static async Task<JsonElement> CompareAsync(QuotationWorld world, JsonElement rfq)
    {
        using var response = await world.Buyer.PostAsync(Comparisons, new { rfqId = rfq.Id() }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static Task<JsonElement> ReadAsync(QuotationWorld world, JsonElement comparison) => QuotationKit.ReadAsync(world.Buyer, world, At(comparison));

    public static async Task<JsonElement> PreviewAsync(QuotationWorld world, JsonElement comparison, ComparisonForm form) =>
        await OkAsync(world.Buyer.PostAsync($"{At(comparison)}/preview", form.Body(), world.Company, world.Branch));

    public static async Task<JsonElement> SaveAsync(QuotationWorld world, JsonElement comparison, ComparisonForm form) =>
        await OkAsync(world.Buyer.PutAsync(At(comparison), form.Body(), world.Company, world.Branch));

    public static Task<HttpResponseMessage> CompletingAsync(QuotationWorld world, JsonElement comparison, ComparisonForm form, bool acknowledged = false) =>
        world.Buyer.PostAsync($"{At(comparison)}/complete", form.Body(acknowledged), world.Company, world.Branch);

    /// <summary>Completes a comparison as it is read, whatever is pointed out.</summary>
    public static async Task<JsonElement> CompleteAsync(QuotationWorld world, JsonElement comparison, ComparisonForm? form = null) =>
        await OkAsync(CompletingAsync(world, comparison, form ?? ComparisonForm.Of(comparison), acknowledged: true));

    public static async Task<JsonElement> ChangeAgainAsync(QuotationWorld world, JsonElement comparison) =>
        await OkAsync(world.Buyer.PostAsync($"{At(comparison)}/change-again", null, world.Company, world.Branch));

    public static async Task<JsonElement> OkAsync(Task<HttpResponseMessage> asking)
    {
        using var response = await asking;
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    // ---- Looking at one ----------------------------------------------------------------------------------------------------------------------

    /// <summary>The figures of a comparison, or the answer of a preview, which is nothing but figures.</summary>
    public static JsonElement Figures(JsonElement answer) => answer.TryGetProperty("figures", out var figures) ? figures : answer;

    public static JsonElement[] Items(JsonElement answer) => [.. Figures(answer).GetProperty("items").EnumerateArray()];

    public static JsonElement Item(JsonElement answer, int number) => Items(answer).Single(item => item.GetProperty("number").GetInt32() == number);

    public static JsonElement Offer(JsonElement answer, int item, QuotationSupplier supplier) =>
        Item(answer, item).GetProperty("offers").EnumerateArray().Single(offer => offer.GetProperty("supplierId").GetInt64() == supplier.Id);

    public static JsonElement Supplier(JsonElement answer, QuotationSupplier supplier) =>
        Figures(answer).GetProperty("suppliers").EnumerateArray().Single(column => column.GetProperty("supplierId").GetInt64() == supplier.Id);

    /// <summary>Whose price is selected for each item, by their IDs; what becomes of an item without one.</summary>
    public static string[] Selected(JsonElement answer) =>
    [
        .. Items(answer).Select(item => item.IsNull("selectedSupplierId")
            ? item.Text("outcome") ?? "to decide"
            : Figures(answer).GetProperty("suppliers").EnumerateArray().Single(column => column.GetProperty("supplierId").GetInt64() == item.GetProperty("selectedSupplierId").GetInt64()).Text("code")!),
    ];

    public static string[] Codes(JsonElement notes) => [.. notes.EnumerateArray().Select(note => note.Text("code")!)];

    public static decimal? Number(JsonElement element, string name) => element.IsNull(name) ? null : element.GetProperty(name).GetDecimal();

    public static string Logged(IEnumerable<Seen> entries) => JsonSerializer.Serialize(entries.Select(entry => new { entry.Description, entry.Old, entry.New, entry.Metadata }));

    public static string Year => TimeProvider.System.GetUtcNow().ToString("yy", CultureInfo.InvariantCulture);
}
