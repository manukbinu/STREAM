using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Countries;

/// <summary>The current value in AED of every currency, for the countries screen.</summary>
public sealed record GetCurrencyRatesQuery : IQuery<CurrencyRates>;

internal sealed class GetCurrencyRatesHandler(IExchangeRates rates) : IHandler<GetCurrencyRatesQuery, CurrencyRates>
{
    public async Task<Result<CurrencyRates>> HandleAsync(GetCurrencyRatesQuery query, CancellationToken cancellationToken) =>
        await rates.CurrentAsync(cancellationToken);
}
