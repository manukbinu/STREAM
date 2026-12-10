namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>What one unit of each currency is worth in dirhams (AED), and when the source last said so.</summary>
/// <param name="AsOf">Null when no rate has been had from the source.</param>
/// <param name="Rates">By ISO 4217 code. Empty when no rate has been had from the source.</param>
public sealed record CurrencyRates(DateTimeOffset? AsOf, IReadOnlyDictionary<string, decimal> Rates)
{
    public static readonly CurrencyRates None = new(null, new Dictionary<string, decimal>());
}

/// <summary>The current exchange rates. A source that cannot be reached is not an error: the answer is the last one had, or none.</summary>
public interface IExchangeRates
{
    Task<CurrencyRates> CurrentAsync(CancellationToken cancellationToken);
}
