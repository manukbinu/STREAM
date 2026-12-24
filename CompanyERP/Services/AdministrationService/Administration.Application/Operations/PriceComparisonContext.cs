using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>One item of a draft: the row it is saved as, what it is, and what is decided about it.</summary>
/// <param name="Saved">Null for an item that a supplier's revision asks for since the draft was last saved: it is there by itself, and saved with whatever is saved next.</param>
internal sealed record ComparisonRow(PriceComparisonLine? Saved, int Number, string Key, QuotationLineAsked Asked, ComparisonDecision Decision)
{
    public static ComparisonRow Of(PriceComparisonLine line) => new(line, line.Number, line.Key, line.Asked(), line.Decided());

    public ComparedLine Compared() => new(
        Number,
        Key,
        Asked.Description,
        Asked.Specification,
        Asked.ManufacturerName,
        Asked.PartNumber,
        Decision.Quantity,
        Decision.UnitId,
        Decision.UnitCode,
        Decision.Choice,
        Decision.ChosenSupplierId,
        Decision.Reason);
}

/// <summary>What people have decided in a draft: as it is saved, or as somebody is trying it out.</summary>
internal sealed record ComparisonState(string? Currency, IReadOnlyList<ComparisonRate> Rates, string? Remarks, IReadOnlyList<ComparisonRow> Rows);

/// <summary>
/// A draft with everything it is worked out from, read once: what is saved of it, what the suppliers quote now, and the day's exchange rates. The window, the list, a save and the completing all ask it, so
/// that they say the same.
/// </summary>
internal sealed record ComparisonBoard(
    PriceComparison Comparison,
    PriceComparisonRevision Revision,
    IReadOnlyList<ComparisonRow> Rows,
    QuotedPrices Prices,
    CurrencyRates Todays,
    DateOnly Today)
{
    /// <summary>The draft as it is saved. A currency that a supplier has started to quote in since has the day's rate.</summary>
    public ComparisonState Saved() => new(Revision.Currency, ComparisonRates.Of(Revision, Revision.Currency, new ComparisonInput(), Prices, Todays), Revision.Remarks, Rows);

    /// <summary>The draft with what a person has put in.</summary>
    /// <param name="units">The codes of the units of measure that can be chosen, by their ids: those the input names, at least.</param>
    public Result<ComparisonState> With(ComparisonInput input, IReadOnlyDictionary<long, string> units)
    {
        var rows = Rows.ToList();
        var places = rows.Select((row, place) => (row.Key, place)).ToDictionary(pair => pair.Key, pair => pair.place, StringComparer.Ordinal);
        foreach (var line in input.Lines ?? [])
        {
            if (!places.TryGetValue(line.Key ?? string.Empty, out var place))
            {
                return ComparisonErrorsOf.LineNotFound;
            }

            var before = rows[place].Decision;
            var choice = ComparisonWire.ChoiceOf(line.Choice) ?? ComparisonChoice.Lowest;
            var supplierId = choice == ComparisonChoice.Supplier ? line.SupplierId : null;
            if (supplierId is { } chosen && chosen != before.ChosenSupplierId && Prices.Quotations.All(quotation => quotation.SupplierId != chosen))
            {
                return ComparisonErrorsOf.SupplierUnavailable;
            }

            var unitCode = before.UnitCode;
            if (line.UnitId != before.UnitId && !Known(line.UnitId, units, out unitCode))
            {
                return ComparisonErrorsOf.UnitUnavailable;
            }

            rows[place] = rows[place] with
            {
                // Whoever leaves it to the lowest price has nothing to explain.
                Decision = new ComparisonDecision(line.Quantity ?? before.Quantity, line.UnitId, unitCode, choice, supplierId, choice == ComparisonChoice.Lowest ? null : line.Reason),
            };
        }

        var currency = Currencies.Clean(input.Currency);
        return new ComparisonState(currency, ComparisonRates.Of(Revision, currency, input, Prices, Todays), input.Remarks, rows);
    }

    public ComparisonResult Compare(ComparisonState state) => PriceComparing.Compare(
        new ComparisonTerms(state.Currency, state.Rates.ToDictionary(rate => rate.Currency, rate => rate.Rate, StringComparer.Ordinal), Today),
        [.. state.Rows.Select(row => row.Compared())],
        Prices.Quotations,
        Prices.SupplierToChoose);

    private static bool Known(long? unitId, IReadOnlyDictionary<long, string> units, out string? code)
    {
        code = null;
        return unitId is not { } id || units.TryGetValue(id, out code);
    }
}

/// <summary>A completed version: what was kept of it.</summary>
internal sealed record KeptComparison(PriceComparisonRevision Revision, IReadOnlyList<ComparisonRow> Rows, ComparisonResult Result);

/// <summary>What a comparison says now, for whoever goes on from it: a completed one what was kept of it, one that is being changed what it comes to as it is saved.</summary>
internal sealed record StandingComparison(PriceComparison Comparison, string? Currency, IReadOnlyList<ComparisonRow> Rows, ComparisonResult Result)
{
    public bool IsCompleted => Comparison.Status == PriceComparisonStatus.Completed;
}

/// <summary>The exchange rates a comparison, or a cost sheet, is made at.</summary>
internal static class ComparisonRates
{
    /// <summary>The currencies that need a rate to be compared in this one.</summary>
    public static IEnumerable<string> Foreign(QuotedPrices prices, string? currency) => currency is null ? [] : PriceComparing.CurrenciesOf(prices.Quotations).Where(other => other != currency);

    /// <summary>What one unit of a currency is worth in another today, if the source can say it.</summary>
    public static ComparisonRate? OfToday(CurrencyRates todays, string currency, string target) =>
        todays.Rates.TryGetValue(currency, out var one) && todays.Rates.TryGetValue(target, out var other) && PriceComparing.RateBetween(one, other) is { } rate
            ? new ComparisonRate(currency, rate, ByHand: false, todays.AsOf)
            : null;

    /// <summary>The rates to compare at in this currency. Another currency than the saved one starts with the day's.</summary>
    public static IReadOnlyList<ComparisonRate> Of(PriceComparisonRevision revision, string? currency, ComparisonInput input, QuotedPrices prices, CurrencyRates todays) =>
        currency is null ? [] : Of(currency == revision.Currency ? revision.Rates() : [], currency, Foreign(prices, currency), input.Rates, input.TodaysRates, todays);

    /// <summary>
    /// The rates to work with in a currency, for each of the others. What was saved stays, whatever the day's rate has become, until somebody asks for the day's rates; one that nothing was saved for starts with
    /// the day's. Whether a rate was typed is judged here, and not believed: one that is neither the saved nor the day's was. A currency nobody knows a rate for is not in the answer.
    /// </summary>
    /// <param name="saved">What was saved, for this same currency.</param>
    /// <param name="foreign">The currencies that need a rate.</param>
    /// <param name="typed">What a person sees and may have changed. One that is left out stays what it is; one without a rate takes the day's.</param>
    /// <param name="takeTodays">Take the day's rate for all of them, whatever was typed, as far as the source can say it.</param>
    public static IReadOnlyList<ComparisonRate> Of(
        IReadOnlyList<ComparisonRate> saved,
        string currency,
        IEnumerable<string> foreign,
        IReadOnlyList<ComparisonRateInput>? typed,
        bool takeTodays,
        CurrencyRates todays)
    {
        var held = saved.ToDictionary(rate => rate.Currency, StringComparer.Ordinal);
        var said = (typed ?? []).ToDictionary(rate => Currencies.Clean(rate.Currency) ?? string.Empty, rate => rate.Rate, StringComparer.Ordinal);
        var rates = new List<ComparisonRate>();
        foreach (var other in foreign)
        {
            var kept = held.GetValueOrDefault(other);
            var day = OfToday(todays, other, currency);
            var rate = !said.TryGetValue(other, out var value) ? kept ?? day
                : value is not { } number ? day
                : kept?.Rate == number ? kept
                : day?.Rate == number ? day
                : new ComparisonRate(other, number, ByHand: true, AsOf: null);
            if ((takeTodays ? day ?? rate : rate) is { } used)
            {
                rates.Add(used);
            }
        }

        return rates;
    }

    /// <summary>The rates of these currencies as a window shows them: what is used, and what the source says now.</summary>
    public static IReadOnlyList<ComparisonRateDetail> Shown(IEnumerable<string> foreign, string? currency, IReadOnlyList<ComparisonRate> rates, CurrencyRates todays)
    {
        var used = rates.ToDictionary(rate => rate.Currency, StringComparer.Ordinal);
        return
        [
            .. foreign.Select(other =>
            {
                var rate = used.GetValueOrDefault(other);
                return new ComparisonRateDetail(other, rate?.Rate, rate?.ByHand ?? false, rate?.AsOf, currency is null ? null : OfToday(todays, other, currency)?.Rate);
            }),
        ];
    }

    /// <summary>The rates that were kept with a record that is settled: the day's no longer matter.</summary>
    public static IReadOnlyList<ComparisonRateDetail> Kept(IReadOnlyList<ComparisonRate> rates) =>
        [.. rates.Select(rate => new ComparisonRateDetail(rate.Currency, rate.Rate, rate.ByHand, rate.AsOf, null))];
}

internal sealed class ComparisonLoader(IAdministrationDb db, QuotationLoader quotations, IExchangeRates exchangeRates, IOrgContext org, TimeProvider time)
{
    /// <summary>A draft with everything it is worked out from. The rows that are going to be changed are read with <paramref name="track"/>.</summary>
    public async Task<ComparisonBoard> DraftAsync(PriceComparison comparison, bool track, CancellationToken cancellationToken) =>
        (await DraftsAsync([comparison], track, cancellationToken))[comparison.Id];

    /// <summary>Several of them, read together.</summary>
    public async Task<IReadOnlyDictionary<long, ComparisonBoard>> DraftsAsync(IReadOnlyCollection<PriceComparison> comparisons, bool track, CancellationToken cancellationToken)
    {
        if (comparisons.Count == 0)
        {
            return new Dictionary<long, ComparisonBoard>();
        }

        var revisions = await LatestAsync(comparisons, track, cancellationToken);
        var lines = await LinesOfAsync([.. revisions.Values.Select(revision => revision.Id)], track, cancellationToken);
        var prices = await quotations.PricesAsync([.. comparisons.Select(comparison => comparison.RfqId)], cancellationToken);
        var todays = await exchangeRates.CurrentAsync(cancellationToken);
        var today = await TodayAsync(cancellationToken);

        return comparisons.ToDictionary(comparison => comparison.Id, comparison =>
        {
            var revision = revisions[comparison.Id];
            var quoted = prices.GetValueOrDefault(comparison.RfqId, QuotedPrices.None);
            var rows = lines[revision.Id].OrderBy(line => line.Number).Select(ComparisonRow.Of).ToList();
            var known = rows.Select(row => row.Key).ToHashSet(StringComparer.Ordinal);
            var number = rows.Count == 0 ? 0 : rows.Max(row => row.Number);

            // What only a revision asks for is there as soon as it is asked for, and after the items there are.
            rows.AddRange(PriceComparing.ItemsOf([], quoted.Quotations)
                .Where(item => !known.Contains(item.Key))
                .Select(item => new ComparisonRow(
                    null,
                    ++number,
                    item.Key,
                    item.Asked,
                    new ComparisonDecision(item.Asked.Quantity, item.Asked.UnitId, item.Asked.UnitCode, ComparisonChoice.Lowest, null, null)))
                .ToList());
            return new ComparisonBoard(comparison, revision, rows, quoted, todays, today);
        });
    }

    /// <summary>The draft with what a person has put in: the units it names are looked up, unless the item has that unit already.</summary>
    public async Task<Result<ComparisonState>> WithAsync(ComparisonBoard board, ComparisonInput input, CancellationToken cancellationToken)
    {
        var unitIds = (input.Lines ?? []).Select(line => line.UnitId).OfType<long>().Distinct().ToList();
        var units = unitIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.UnitsOfMeasure.AsNoTracking().Where(unit => unitIds.Contains(unit.Id) && unit.IsActive).ToDictionaryAsync(unit => unit.Id, unit => unit.Code, cancellationToken);
        return board.With(input, units);
    }

    /// <summary>A version that was completed, as it was kept: the latest of a completed comparison, or one before it.</summary>
    public async Task<KeptComparison> KeptAsync(PriceComparisonRevision revision, CancellationToken cancellationToken) => (await KeptAsync([revision], cancellationToken))[revision.ComparisonId];

    /// <summary>What these comparisons say now, by their ids; also one that is deleted, for whoever looks at a deleted record that was made from it.</summary>
    public async Task<IReadOnlyDictionary<long, StandingComparison>> StandingAsync(IReadOnlyCollection<long> comparisonIds, CancellationToken cancellationToken)
    {
        var found = await db.PriceComparisonsIncludingDeleted().AsNoTracking().Where(comparison => comparisonIds.Contains(comparison.Id)).ToListAsync(cancellationToken);
        var completed = found.FindAll(comparison => comparison.Status == PriceComparisonStatus.Completed);
        var kept = await KeptAsync([.. (await LatestAsync(completed, track: false, cancellationToken)).Values], cancellationToken);
        var open = await DraftsAsync(found.FindAll(comparison => comparison.Status != PriceComparisonStatus.Completed), track: false, cancellationToken);
        return found.ToDictionary(comparison => comparison.Id, comparison =>
        {
            if (kept.TryGetValue(comparison.Id, out var one))
            {
                return new StandingComparison(comparison, one.Revision.Currency, one.Rows, one.Result);
            }

            var board = open[comparison.Id];
            var state = board.Saved();
            return new StandingComparison(comparison, state.Currency, state.Rows, board.Compare(state));
        });
    }

    /// <summary>Versions of different comparisons, by the comparison.</summary>
    private async Task<IReadOnlyDictionary<long, KeptComparison>> KeptAsync(IReadOnlyCollection<PriceComparisonRevision> revisions, CancellationToken cancellationToken)
    {
        if (revisions.Count == 0)
        {
            return new Dictionary<long, KeptComparison>();
        }

        var lines = await LinesOfAsync([.. revisions.Select(revision => revision.Id)], track: false, cancellationToken);
        var lineIds = lines.SelectMany(group => group).Select(line => line.Id).ToList();
        var offers = (await db.PriceComparisonOffers.AsNoTracking().Where(offer => lineIds.Contains(offer.LineId)).ToListAsync(cancellationToken)).ToLookup(offer => offer.LineId);
        return revisions.ToDictionary(revision => revision.ComparisonId, revision => Kept(revision, [.. lines[revision.Id].OrderBy(line => line.Number)], offers));
    }

    private static KeptComparison Kept(PriceComparisonRevision revision, List<PriceComparisonLine> lines, ILookup<long, PriceComparisonOffer> offers)
    {
        var suppliers = revision.Suppliers();
        var places = suppliers.Select((supplier, place) => (supplier.SupplierId, place)).ToDictionary(pair => pair.SupplierId, pair => pair.place);
        var rows = lines.ConvertAll(ComparisonRow.Of);
        var items = lines.Zip(rows, (line, row) =>
        {
            var given = offers[line.Id].OrderBy(offer => places.GetValueOrDefault(offer.SupplierId, int.MaxValue)).ToList();
            var selected = given.Find(offer => offer.IsSelected);
            var lowest = given.Find(offer => offer.IsLowest);
            return new ComparedItem(
                row.Compared(),
                given.ConvertAll(offer => offer.Compared()),
                lowest?.SupplierId,
                selected?.SupplierId,
                line.Outcome,
                selected is not null && lowest is not null && selected.Price > lowest.Price);
        }).ToList();
        return new KeptComparison(revision, rows, new ComparisonResult(suppliers, items, revision.ItemCount ?? 0, revision.OfferedCount ?? 0, revision.SelectedTotal, [], revision.Notes(), string.Empty));
    }

    /// <summary>The latest version of each of these, by the comparison.</summary>
    public async Task<IReadOnlyDictionary<long, PriceComparisonRevision>> LatestAsync(IReadOnlyCollection<PriceComparison> comparisons, bool track, CancellationToken cancellationToken)
    {
        var latest = comparisons.ToDictionary(comparison => comparison.Id, comparison => comparison.LatestRevision);
        var ids = latest.Keys.ToList();
        var revisions = await db.PriceComparisonRevisions.AsTracking(Tracking(track)).Where(revision => ids.Contains(revision.ComparisonId)).ToListAsync(cancellationToken);
        return revisions.Where(revision => revision.Number == latest[revision.ComparisonId]).ToDictionary(revision => revision.ComparisonId);
    }

    private async Task<ILookup<long, PriceComparisonLine>> LinesOfAsync(List<long> revisionIds, bool track, CancellationToken cancellationToken) =>
        (await db.PriceComparisonLines.AsTracking(Tracking(track)).Where(line => revisionIds.Contains(line.RevisionId)).ToListAsync(cancellationToken)).ToLookup(line => line.RevisionId);

    private async Task<DateOnly> TodayAsync(CancellationToken cancellationToken) =>
        await WorkingContextSupport.TodayAsync(db, org.CompanyId ?? throw new OrgContextNotSetException("Prices are compared in a company."), time, cancellationToken);

    private static QueryTrackingBehavior Tracking(bool track) => track ? QueryTrackingBehavior.TrackAll : QueryTrackingBehavior.NoTracking;
}
