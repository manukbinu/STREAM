using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What people have set in a cost sheet that can be changed: as it is saved, or as somebody is trying it out.</summary>
/// <param name="Items">What is set for single items, by their keys. An item without anything of its own is not here.</param>
internal sealed record CostSheetState(
    decimal? ProfitPercent,
    IReadOnlyList<CostCharge> Charges,
    IReadOnlyDictionary<string, CostItemTerms> Items,
    IReadOnlyList<ComparisonRate> Rates,
    string? Remarks)
{
    public CostTerms Terms() => new(ProfitPercent, Charges, Items, Rates.ToDictionary(rate => rate.Currency, rate => rate.Rate, StringComparer.Ordinal));
}

/// <summary>
/// A cost sheet that can be changed, with everything it is worked out from, read once: what is saved of it, what the price comparison says now, and the day's exchange rates. The window, the list, a save and
/// the submitting all ask it, so that they say the same.
/// </summary>
internal sealed record CostSheetBoard(CostSheet Sheet, CostSheetRevision Revision, IReadOnlyList<CostSheetCharge> Charges, CostBasis Basis, CurrencyRates Todays)
{
    /// <summary>The sheet as it is saved. While the comparison is being changed it may be in another currency than the saved rates are for: then they are the day's.</summary>
    public CostSheetState Saved()
    {
        var profits = Revision.ItemProfits().ToDictionary(profit => profit.Key, profit => profit.Percent, StringComparer.Ordinal);
        var charges = Charges.OrderBy(charge => charge.Position).ToLookup(charge => charge.ItemKey ?? string.Empty, charge => charge.Charge(), StringComparer.Ordinal);
        var items = profits.Keys.Concat(charges.Select(group => group.Key).Where(key => key.Length > 0))
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(key => key, key => new CostItemTerms(profits.TryGetValue(key, out var own) ? own : null, [.. charges[key]]), StringComparer.Ordinal);
        return State(Revision.ProfitPercent, [.. charges[string.Empty]], items, new CostSheetInput { Remarks = Revision.Remarks });
    }

    /// <summary>The sheet with what a person has put in.</summary>
    /// <param name="offered">The charge types that can be chosen: those the input names, at least. One the sheet has already may stay, whether or not it is still offered.</param>
    public Result<CostSheetState> With(CostSheetInput input, IReadOnlySet<long> offered)
    {
        var saved = Saved();
        var held = Charges.Select(charge => charge.ChargeTypeId).ToHashSet();
        bool CanBeUsed(IReadOnlyList<CostCharge> charges) => charges.All(charge => held.Contains(charge.ChargeTypeId) || offered.Contains(charge.ChargeTypeId));

        var charges = input.Charges is null ? saved.Charges : Read(input.Charges);
        if (!CanBeUsed(charges))
        {
            return CostSheetErrorsOf.ChargeTypeUnavailable("charges");
        }

        var known = Basis.Items.Select(item => item.Key).ToHashSet(StringComparer.Ordinal);
        var items = new Dictionary<string, CostItemTerms>(saved.Items, StringComparer.Ordinal);
        foreach (var item in input.Items ?? [])
        {
            if (item.Key is not { } key || !known.Contains(key))
            {
                return CostSheetErrorsOf.ItemNotFound;
            }

            var own = new CostItemTerms(item.ProfitPercent, item.Charges is null ? saved.Items.GetValueOrDefault(key, CostItemTerms.None).Charges : Read(item.Charges));
            if (!CanBeUsed(own.Charges))
            {
                return CostSheetErrorsOf.ChargeTypeUnavailable("items");
            }

            if (own.IsEmpty)
            {
                items.Remove(key);
            }
            else
            {
                items[key] = own;
            }
        }

        return State(input.ProfitPercent, charges, items, input);
    }

    public CostingResult Work(CostSheetState state) => Costing.Work(Basis, state.Terms());

    /// <summary>The currencies that need a rate: those a charge is in, but the one of the sheet.</summary>
    public IReadOnlyList<string> Foreign(CostSheetState state) => Foreign(state.Charges, state.Items);

    private IReadOnlyList<string> Foreign(IReadOnlyList<CostCharge> charges, IReadOnlyDictionary<string, CostItemTerms> items) =>
        Basis.Currency is { } currency ? [.. Costing.CurrenciesOf(charges.Concat(items.Values.SelectMany(own => own.Charges))).Where(other => other != currency)] : [];

    private CostSheetState State(decimal? profitPercent, IReadOnlyList<CostCharge> charges, IReadOnlyDictionary<string, CostItemTerms> items, CostSheetInput input)
    {
        var rates = Basis.Currency is { } currency
            ? ComparisonRates.Of(currency == Revision.Currency ? Revision.Rates() : [], currency, Foreign(charges, items), input.Rates, input.TodaysRates, Todays)
            : [];
        return new CostSheetState(profitPercent, charges, items, rates, input.Remarks);
    }

    /// <summary>What a person put in, which the validators have judged.</summary>
    private static List<CostCharge> Read(IReadOnlyList<CostChargeInput> charges) => [.. charges.Select(charge =>
    {
        var basis = CostSheetWire.BasisOf(charge.Basis) ?? ChargeBasis.Amount;
        return new CostCharge(charge.ChargeTypeId ?? 0, OrgText.Clean(charge.Description), basis, charge.Value ?? 0, basis == ChargeBasis.Amount ? Currencies.Clean(charge.Currency) : null);
    })];
}

/// <summary>A version that was submitted, or approved: what was kept of it.</summary>
/// <param name="TypeNames">What the kinds of charge were called then.</param>
internal sealed record KeptCostSheet(CostingResult Result, IReadOnlyDictionary<long, string> TypeNames);

internal sealed class CostSheetLoader(IAdministrationDb db, ComparisonLoader comparisons, IExchangeRates exchangeRates)
{
    /// <summary>A cost sheet that can be changed, with everything it is worked out from. The rows that are going to be changed are read with <paramref name="track"/>.</summary>
    public async Task<CostSheetBoard> DraftAsync(CostSheet sheet, bool track, CancellationToken cancellationToken) =>
        (await DraftsAsync([sheet], track, cancellationToken))[sheet.Id];

    /// <summary>Several of them, read together.</summary>
    public async Task<IReadOnlyDictionary<long, CostSheetBoard>> DraftsAsync(IReadOnlyCollection<CostSheet> sheets, bool track, CancellationToken cancellationToken)
    {
        if (sheets.Count == 0)
        {
            return new Dictionary<long, CostSheetBoard>();
        }

        var revisions = await LatestAsync(sheets, track, cancellationToken);
        var charges = await ChargesOfAsync([.. revisions.Values.Select(revision => revision.Id)], track, cancellationToken);
        var bases = await BasesAsync([.. sheets.Select(sheet => sheet.ComparisonId)], cancellationToken);
        var todays = await exchangeRates.CurrentAsync(cancellationToken);
        return sheets.ToDictionary(sheet => sheet.Id, sheet =>
        {
            var revision = revisions[sheet.Id];
            return new CostSheetBoard(sheet, revision, [.. charges[revision.Id]], bases[sheet.ComparisonId], todays);
        });
    }

    /// <summary>The sheet with what a person has put in: the charge types it names are looked up.</summary>
    public async Task<Result<CostSheetState>> WithAsync(CostSheetBoard board, CostSheetInput input, CancellationToken cancellationToken)
    {
        var typeIds = (input.Charges ?? []).Concat((input.Items ?? []).SelectMany(item => item.Charges ?? [])).Select(charge => charge.ChargeTypeId).OfType<long>().Distinct().ToList();
        var offered = typeIds.Count == 0
            ? []
            : await db.ChargeTypes.AsNoTracking().Where(type => typeIds.Contains(type.Id) && type.IsActive).Select(type => type.Id).ToListAsync(cancellationToken);
        return board.With(input, offered.ToHashSet());
    }

    /// <summary>A version that was submitted or approved, as it was kept: the latest one, or one before it.</summary>
    public async Task<KeptCostSheet> KeptAsync(CostSheetRevision revision, CancellationToken cancellationToken)
    {
        var lines = await db.CostSheetLines.AsNoTracking().Where(line => line.RevisionId == revision.Id).OrderBy(line => line.Number).ToListAsync(cancellationToken);
        var rows = (await ChargesOfAsync([revision.Id], track: false, cancellationToken))[revision.Id].OrderBy(charge => charge.Position).ToList();
        var charges = rows.ToLookup(charge => charge.ItemKey ?? string.Empty, charge => new CostedCharge(charge.Charge(), charge.Rate, charge.Amount), StringComparer.Ordinal);
        var profits = revision.ItemProfits().ToDictionary(profit => profit.Key, profit => profit.Percent, StringComparer.Ordinal);
        var result = new CostingResult(
            [.. charges[string.Empty]],
            lines.ConvertAll(line => new CostedItem(
                line.Basis(),
                new CostItemTerms(profits.TryGetValue(line.Key, out var own) ? own : null, [.. charges[line.Key].Select(charge => charge.Charge)]),
                [.. charges[line.Key]],
                line.Price())),
            revision.OfferedCount ?? 0,
            revision.CostTotal ?? 0,
            revision.ChargesTotal ?? 0,
            revision.ProfitTotal ?? 0,
            revision.Total ?? 0,
            [],
            revision.Notes(),
            string.Empty);
        return new KeptCostSheet(result, rows.Where(charge => charge.TypeName is not null).DistinctBy(charge => charge.ChargeTypeId).ToDictionary(charge => charge.ChargeTypeId, charge => charge.TypeName!));
    }

    /// <summary>The latest version of each of these, by the cost sheet.</summary>
    public async Task<IReadOnlyDictionary<long, CostSheetRevision>> LatestAsync(IReadOnlyCollection<CostSheet> sheets, bool track, CancellationToken cancellationToken)
    {
        var latest = sheets.ToDictionary(sheet => sheet.Id, sheet => sheet.LatestRevision);
        var ids = latest.Keys.ToList();
        var revisions = await db.CostSheetRevisions.AsTracking(Tracking(track)).Where(revision => ids.Contains(revision.CostSheetId)).ToListAsync(cancellationToken);
        return revisions.Where(revision => revision.Number == latest[revision.CostSheetId]).ToDictionary(revision => revision.CostSheetId);
    }

    /// <summary>What the comparisons say: a completed one what was kept of it, one that is being changed what it comes to now. A deleted cost sheet can still be looked at, and so may its comparison be deleted.</summary>
    private async Task<IReadOnlyDictionary<long, CostBasis>> BasesAsync(List<long> comparisonIds, CancellationToken cancellationToken) =>
        (await comparisons.StandingAsync(comparisonIds, cancellationToken)).ToDictionary(pair => pair.Key, pair => Basis(pair.Value));

    private static CostBasis Basis(StandingComparison standing) => new(
        standing.Comparison.Number,
        standing.IsCompleted,
        standing.Currency,
        [.. standing.Rows.Zip(standing.Result.Items, (row, item) => new CostBasisItem(
            row.Key,
            row.Asked with { Number = row.Number, Quantity = row.Decision.Quantity, UnitId = row.Decision.UnitId, UnitCode = row.Decision.UnitCode },
            item.Outcome,
            item.Selected?.SupplierId,
            item.Selected?.Price,
            item.Selected?.Amount,
            item.NeedsReason,
            item.NeedsReason ? row.Decision.Reason : null,
            item.Selected?.DeliveryDays))]);

    private async Task<ILookup<long, CostSheetCharge>> ChargesOfAsync(List<long> revisionIds, bool track, CancellationToken cancellationToken) =>
        (await db.CostSheetCharges.AsTracking(Tracking(track)).Where(charge => revisionIds.Contains(charge.RevisionId)).ToListAsync(cancellationToken)).ToLookup(charge => charge.RevisionId);

    private static QueryTrackingBehavior Tracking(bool track) => track ? QueryTrackingBehavior.TrackAll : QueryTrackingBehavior.NoTracking;
}
