using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Administration.Infrastructure.ExchangeRates;

/// <summary>The <c>ExchangeRates</c> settings.</summary>
public sealed class ExchangeRateOptions
{
    public const string SectionName = "ExchangeRates";

    /// <summary>Where the rates against the dirham are read from. Empty switches the feature off.</summary>
    public string Url { get; set; } = "https://open.er-api.com/v6/latest/AED";
}

/// <summary>
/// The rates of a public service (ExchangeRate-API's open endpoint, which changes once a day), kept in memory for some hours. The request
/// carries nothing of ours. When the service cannot be reached the last rates are answered, and it is asked again a little later.
/// </summary>
internal sealed partial class OnlineExchangeRates(
    IHttpClientFactory clients,
    IOptions<ExchangeRateOptions> options,
    TimeProvider time,
    ILogger<OnlineExchangeRates> logger) : IExchangeRates, IDisposable
{
    public const string ClientName = "exchange-rates";

    /// <summary>Enough for a currency of which one unit is worth almost nothing: prices are compared at these rates, and four digits of it have to be left.</summary>
    private const int Decimals = 12;
    private static readonly TimeSpan KeptFor = TimeSpan.FromHours(6);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim gate = new(1, 1);
    private CurrencyRates last = CurrencyRates.None;
    private DateTimeOffset askAgainAt = DateTimeOffset.MinValue;

    public async Task<CurrencyRates> CurrentAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.Url))
        {
            return CurrencyRates.None;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            if (time.GetUtcNow() < askAgainAt)
            {
                return last;
            }

            var fetched = await FetchAsync(options.Value.Url, cancellationToken);
            last = fetched ?? last;
            askAgainAt = time.GetUtcNow() + (fetched is null ? RetryAfter : KeptFor);
            return last;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();

    private async Task<CurrencyRates?> FetchAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var client = clients.CreateClient(ClientName);
            var answer = await client.GetFromJsonAsync<Answer>(url, cancellationToken);
            if (answer is not { Result: "success", Rates.Count: > 0 })
            {
                LogUnusable(logger, null);
                return null;
            }

            // The source says how much of each currency one dirham buys; the screen shows what one unit of it is worth in dirhams.
            var values = answer.Rates
                .Where(rate => rate.Value > 0)
                .ToDictionary(rate => rate.Key, rate => Math.Round(1m / rate.Value, Decimals), StringComparer.Ordinal);

            return new CurrencyRates(DateTimeOffset.FromUnixTimeSeconds(answer.UpdatedAt), values);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or OverflowException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnusable(logger, exception);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The exchange rates could not be read; the last ones are kept.")]
    private static partial void LogUnusable(ILogger logger, Exception? exception);

    private sealed record Answer(
        [property: System.Text.Json.Serialization.JsonPropertyName("result")] string? Result,
        [property: System.Text.Json.Serialization.JsonPropertyName("time_last_update_unix")] long UpdatedAt,
        [property: System.Text.Json.Serialization.JsonPropertyName("rates")] Dictionary<string, decimal>? Rates);
}
