using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace CompanyERP.Administration.Domain.Operations;

// ---- What a cost sheet is worked out from ------------------------------------------------------------------------------------------

/// <summary>One item as the price comparison leaves it: what it is, and what the selected supplier's price comes to.</summary>
/// <param name="Key">What the item is told by in the comparison (<see cref="ComparisonKeys"/>), and what a person sets for it here is kept by.</param>
/// <param name="What">What it is, with how many of it and per what unit are compared. Its number is the one it has in the comparison.</param>
/// <param name="Outcome">What becomes of it there; null while that is still to be decided.</param>
/// <param name="UnitCost">The supplier's unit price in the comparison's currency.</param>
/// <param name="Cost">What the whole quantity costs at that price, in the decimals the currency has. Null when no supplier is selected.</param>
/// <param name="NotLowest">Another supplier has a lower price, and is not selected.</param>
/// <param name="Reason">Why not.</param>
public sealed record CostBasisItem(
    string Key,
    QuotationLineAsked What,
    ComparisonOutcome? Outcome,
    long? SupplierId = null,
    decimal? UnitCost = null,
    decimal? Cost = null,
    bool NotLowest = false,
    string? Reason = null,
    int? DeliveryDays = null)
{
    public bool IsOffered => Outcome == ComparisonOutcome.Offered && Cost is not null;
}

/// <summary>The price comparison a cost sheet goes on from.</summary>
/// <param name="IsCompleted">Its prices are kept. While it is being changed they can still move, so nothing can be submitted on them.</param>
/// <param name="Currency">The currency of the comparison, which is the one of the cost sheet too; null while nobody has chosen it.</param>
public sealed record CostBasis(string ComparisonNumber, bool IsCompleted, string? Currency, IReadOnlyList<CostBasisItem> Items);

/// <summary>How a charge is given.</summary>
public enum ChargeBasis
{
    /// <summary>An amount of money, in a currency of its own.</summary>
    Amount = 0,

    /// <summary>A percentage of what the suppliers' prices come to: those of all items, or that of the one item it is for. Never of other charges.</summary>
    Percentage = 1,
}

/// <summary>One charge that comes on top of the suppliers' prices, such as shipping or customs duty.</summary>
/// <param name="Description">What it is for, in a person's own words, if the kind of charge does not say enough.</param>
/// <param name="Currency">The currency of an amount; null for a percentage.</param>
public sealed record CostCharge(long ChargeTypeId, string? Description, ChargeBasis Basis, decimal Value, string? Currency);

/// <summary>What a person has set for one item alone.</summary>
/// <param name="ProfitPercent">Its own profit percentage; null to take the one of the whole sheet.</param>
/// <param name="Charges">The charges that are for this item only. It also has its share of those for the whole RFQ.</param>
public sealed record CostItemTerms(decimal? ProfitPercent, IReadOnlyList<CostCharge> Charges)
{
    public static readonly CostItemTerms None = new(null, []);

    public bool IsEmpty => ProfitPercent is null && Charges.Count == 0;
}

/// <summary>What people decide in a cost sheet.</summary>
/// <param name="ProfitPercent">The profit on cost and charges together, for every item that has none of its own; null while nobody has entered it.</param>
/// <param name="Charges">The charges for the whole RFQ.</param>
/// <param name="Items">What is set for single items, by their keys.</param>
/// <param name="Rates">What one unit of each other currency a charge is in is worth in the currency of the sheet.</param>
public sealed record CostTerms(
    decimal? ProfitPercent,
    IReadOnlyList<CostCharge> Charges,
    IReadOnlyDictionary<string, CostItemTerms> Items,
    IReadOnlyDictionary<string, decimal> Rates)
{
    public CostItemTerms Of(string key) => Items.TryGetValue(key, out var own) ? own : CostItemTerms.None;
}

// ---- What comes of it -------------------------------------------------------------------------------------------------------------

/// <summary>Something a person is told in a cost sheet: a stable code, and words they can act on.</summary>
public sealed record CostNote(string Code, string Message);

/// <summary>A charge, and what it comes to in the currency of the sheet.</summary>
/// <param name="Rate">What one unit of its currency is worth in the sheet's; null for a percentage, and when nobody knows it.</param>
/// <param name="Amount">Null when it cannot be told, or when it is for an item that is not offered.</param>
public sealed record CostedCharge(CostCharge Charge, decimal? Rate, decimal? Amount);

/// <summary>What one item is offered at. Its parts always add up: cost, charges and profit are the amount.</summary>
/// <param name="OwnCharges">What the charges for this item alone come to.</param>
/// <param name="SharedCharges">Its share of the charges for the whole RFQ.</param>
/// <param name="ProfitPercent">The percentage that was reckoned with: its own, or the one of the sheet.</param>
/// <param name="Profit">What is left of the amount after cost and charges. It is a little off the percentage, because a unit price has only so many decimals.</param>
public sealed record CostedPrice(decimal Cost, decimal OwnCharges, decimal SharedCharges, decimal ProfitPercent, decimal Profit, decimal UnitPrice, decimal Amount)
{
    public decimal Charges => OwnCharges + SharedCharges;
}

/// <summary>One item with what it is offered at.</summary>
/// <param name="Charges">The charges that are for it alone.</param>
/// <param name="Price">Null for an item that no supplier is selected for.</param>
public sealed record CostedItem(CostBasisItem Item, CostItemTerms Own, IReadOnlyList<CostedCharge> Charges, CostedPrice? Price);

/// <summary>A cost sheet worked out. Every total is the sum of its rows.</summary>
/// <param name="Charges">The charges for the whole RFQ.</param>
/// <param name="Items">The items, without the ones the comparison leaves out.</param>
/// <param name="OfferedCount">How many of them have a price.</param>
/// <param name="Problems">What has to be put right before it can be submitted.</param>
/// <param name="Notes">What whoever approves it should know.</param>
/// <param name="Stamp">Another one as soon as the comparison says anything else about an item, and the same whatever a person sets here: who sends it back has seen these costs.</param>
public sealed record CostingResult(
    IReadOnlyList<CostedCharge> Charges,
    IReadOnlyList<CostedItem> Items,
    int OfferedCount,
    decimal Cost,
    decimal ChargesTotal,
    decimal Profit,
    decimal Total,
    IReadOnlyList<CostNote> Problems,
    IReadOnlyList<CostNote> Notes,
    string Stamp)
{
    /// <summary>Whether it can be said what the charges come to. While an exchange rate is missing they are only a part, and a part is never shown as if it were all.</summary>
    public bool ChargesAreKnown => OfferedCount > 0 && Problems.All(problem => problem.Code is not (Costing.RateMissing or Costing.TooLarge));

    /// <summary>Whether it can be said what the customer is asked: what the charges come to is known, and somebody has entered the profit.</summary>
    public bool PricesAreKnown => ChargesAreKnown && Problems.All(problem => problem.Code != Costing.ProfitMissing);
}

/// <summary>
/// Works out what the customer is offered from what the suppliers ask (docs/adr/0070): the charges, shared over the items to the last cent, the profit, the unit price and the amount. It works on what it is
/// given and reads nothing, so the window, the list, the printed page and the submitting of a cost sheet say the same.
/// </summary>
public static class Costing
{
    /// <summary>How many decimals a percentage can have.</summary>
    public const int PercentDecimals = 3;

    /// <summary>The highest percentage, for a charge and for a profit.</summary>
    public const decimal MaxPercent = 1000m;

    /// <summary>How many decimals a unit price below 1 has, so that 0.0135 is not sold as 0.01.</summary>
    public const int SmallPriceDecimals = 4;

    /// <summary>The most an amount can be, here as in a price comparison.</summary>
    public const decimal MaxAmount = PriceComparing.MaxAmount;

    public const decimal MaxUnitPrice = 99_999_999_999_999.9999m;

    // What has to be put right, as the codes a window can tell apart.
    public const string ComparisonOpen = "comparison_open";
    public const string NothingOffered = "nothing_offered";
    public const string ProfitMissing = "profit";
    public const string RateMissing = "rate";
    public const string TooLarge = "too_large";

    /// <summary>The currencies the charges are in, in alphabetical order: each of them needs a rate, but the one of the sheet.</summary>
    public static IReadOnlyList<string> CurrenciesOf(IEnumerable<CostCharge> charges) =>
        [.. charges.Select(charge => charge.Currency).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    public static CostingResult Work(CostBasis basis, CostTerms terms)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(terms);

        var decimals = Currencies.DecimalsOf(basis.Currency);
        var items = basis.Items.Where(item => item.Outcome != ComparisonOutcome.LeftOut).OrderBy(item => item.What.Number).ToList();
        var offered = basis.Currency is null ? [] : items.FindAll(item => item.IsOffered);
        var costs = offered.ConvertAll(item => item.Cost ?? 0);

        // Every charge for the whole RFQ is shared by itself, so that the shares of each add up to it.
        var charges = terms.Charges.Select(charge => Charge(charge, costs.Sum(), offered.Count > 0, basis, terms, decimals)).ToList();
        var shared = new decimal[offered.Count];
        foreach (var amount in charges.Select(charge => charge.Amount).OfType<decimal>())
        {
            foreach (var (place, share) in Share(amount, costs, decimals).Index())
            {
                shared[place] += share;
            }
        }

        var places = offered.Index().ToDictionary(pair => pair.Item.Key, pair => pair.Index, StringComparer.Ordinal);
        var worked = items.ConvertAll(item =>
        {
            var own = terms.Of(item.Key);
            var place = places.GetValueOrDefault(item.Key, -1);
            var ownCharges = own.Charges.Select(charge => Charge(charge, item.Cost ?? 0, place >= 0, basis, terms, decimals)).ToList();
            var price = place < 0 ? null : Price(costs[place], ownCharges.Sum(charge => charge.Amount ?? 0), shared[place], own.ProfitPercent ?? terms.ProfitPercent ?? 0, item.What.Quantity, decimals);
            return new CostedItem(item, own, ownCharges, price);
        });

        var prices = worked.Select(item => item.Price).OfType<CostedPrice>().ToList();
        return new CostingResult(
            charges,
            worked,
            prices.Count,
            prices.Sum(price => price.Cost),
            prices.Sum(price => price.Charges),
            prices.Sum(price => price.Profit),
            prices.Sum(price => price.Amount),
            Problems(basis, terms, charges, worked, offered.Count),
            Notes(basis, terms, worked),
            Stamp(basis));
    }

    // ---- The charges -----------------------------------------------------------------------------------------------------------

    /// <param name="cost">What a percentage is reckoned from: the cost of all items, or of the one.</param>
    /// <param name="counts">Whether it counts at all: a charge for an item that nobody is selected for does not.</param>
    private static CostedCharge Charge(CostCharge charge, decimal cost, bool counts, CostBasis basis, CostTerms terms, int decimals)
    {
        if (charge.Basis == ChargeBasis.Percentage)
        {
            return new CostedCharge(charge, null, counts ? Kept(cost * charge.Value / 100m, decimals) : null);
        }

        decimal? rate = charge.Currency is { } currency && basis.Currency is not null
            ? currency == basis.Currency ? 1m : terms.Rates.TryGetValue(currency, out var known) ? known : null
            : null;
        return new CostedCharge(charge, rate, counts && rate is { } worth ? Kept(charge.Value * worth, decimals) : null);
    }

    /// <summary>The amount in the decimals of the currency; null when it is more than can be kept.</summary>
    private static decimal? Kept(decimal exact, int decimals) => decimal.Round(exact, decimals, MidpointRounding.AwayFromZero) is var amount && amount <= MaxAmount ? amount : null;

    /// <summary>
    /// Shares an amount over items by what each costs, or equally when none costs anything. The cents that are left over go to the items that cost most, one each, so the shares always add up to the amount.
    /// It is reckoned in whole cents: no digit is lost on the way.
    /// </summary>
    public static IReadOnlyList<decimal> Share(decimal amount, IReadOnlyList<decimal> costs, int decimals)
    {
        ArgumentNullException.ThrowIfNull(costs);
        if (costs.Count == 0)
        {
            return [];
        }

        var cents = PowerOfTen(decimals);
        var whole = new BigInteger(amount * cents);
        var weights = costs.Select(cost => new BigInteger(cost * PowerOfTen(3))).ToList();
        if (weights.TrueForAll(weight => weight.IsZero))
        {
            weights = weights.ConvertAll(_ => BigInteger.One);
        }

        var all = weights.Aggregate(BigInteger.Zero, (sum, weight) => sum + weight);
        var shares = weights.ConvertAll(weight => whole * weight / all);
        var left = (int)(whole - shares.Aggregate(BigInteger.Zero, (sum, share) => sum + share));
        foreach (var place in weights.Index().OrderByDescending(pair => pair.Item).ThenBy(pair => pair.Index).Take(left).Select(pair => pair.Index))
        {
            shares[place]++;
        }

        return shares.ConvertAll(share => (decimal)share / cents);
    }

    private static decimal PowerOfTen(int decimals)
    {
        var power = 1m;
        for (var place = 0; place < decimals; place++)
        {
            power *= 10;
        }

        return power;
    }

    // ---- The price -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What the item is offered at. The unit price is rounded, the amount follows from it, and the profit is what is left, so the row adds up. Rounding never eats into cost and charges: a unit price that
    /// would leave less than those is rounded up instead. Null when it is more than can be kept.
    /// </summary>
    private static CostedPrice? Price(decimal cost, decimal ownCharges, decimal sharedCharges, decimal profitPercent, decimal quantity, int decimals)
    {
        var spent = cost + ownCharges + sharedCharges;
        var exact = spent * (100m + profitPercent) / 100m / quantity;
        var unitPrice = Rounded(exact, decimals, MidpointRounding.AwayFromZero);
        if (unitPrice > MaxUnitPrice)
        {
            return null;
        }

        var amount = decimal.Round(unitPrice * quantity, decimals, MidpointRounding.AwayFromZero);
        if (amount < spent)
        {
            unitPrice = Rounded(exact, decimals, MidpointRounding.ToPositiveInfinity);
            amount = decimal.Round(unitPrice * quantity, decimals, MidpointRounding.AwayFromZero);
        }

        return amount > MaxAmount || unitPrice > MaxUnitPrice ? null : new CostedPrice(cost, ownCharges, sharedCharges, profitPercent, amount - spent, unitPrice, amount);
    }

    /// <summary>A unit price has the decimals of its currency, and four when it is below 1.</summary>
    /// <summary>How many decimals a unit price is kept and written with: those of its currency, or four when it is below 1.</summary>
    /// <param name="decimals">How many decimals the currency has.</param>
    public static int DecimalsOf(decimal price, int decimals) => price is > 0 and < 1m ? Math.Max(decimals, SmallPriceDecimals) : decimals;

    private static decimal Rounded(decimal price, int decimals, MidpointRounding how) => decimal.Round(price, DecimalsOf(price, decimals), how);

    // ---- What a person has to do or to know ------------------------------------------------------------------------------------

    private static List<CostNote> Problems(CostBasis basis, CostTerms terms, List<CostedCharge> charges, List<CostedItem> items, int offered)
    {
        var problems = new List<CostNote>();
        if (!basis.IsCompleted)
        {
            problems.Add(new CostNote(ComparisonOpen, $"Price comparison {basis.ComparisonNumber} is being changed. Complete it first: its prices are the costs here."));
        }

        if (offered == 0)
        {
            problems.Add(new CostNote(NothingOffered, "No item has a supplier yet. Select one in the price comparison."));
            return problems;
        }

        if (terms.ProfitPercent is null)
        {
            problems.Add(new CostNote(ProfitMissing, "Enter the profit percentage, or 0 for none."));
        }

        // Only what counts needs a rate: a charge for an item that is not offered is not reckoned.
        var counted = charges.Concat(items.Where(item => item.Item.IsOffered).SelectMany(item => item.Charges)).ToList();
        var unknown = CurrenciesOf(counted.Where(charge => charge is { Charge.Basis: ChargeBasis.Amount, Rate: null }).Select(charge => charge.Charge));
        if (unknown.Count > 0)
        {
            problems.Add(new CostNote(RateMissing, $"Enter the exchange {(unknown.Count == 1 ? "rate" : "rates")} for {Listed(unknown)}."));
        }

        var tooLarge = counted.Exists(charge => charge.Amount is null && (charge.Rate is not null || charge.Charge.Basis == ChargeBasis.Percentage)) || items.Exists(item => item.Item.IsOffered && item.Price is null);
        if (tooLarge)
        {
            problems.Add(new CostNote(TooLarge, "An amount is too large to be kept. Look at the charges, the percentages and the exchange rates."));
        }

        return problems;
    }

    private static List<CostNote> Notes(CostBasis basis, CostTerms terms, List<CostedItem> items)
    {
        var notes = new List<CostNote>();
        void Add(string code, IEnumerable<CostBasisItem> which, Func<string, bool, string> words)
        {
            var numbers = which.Select(item => item.What.Number).ToList();
            if (numbers.Count > 0)
            {
                notes.Add(new CostNote(code, words(PriceComparing.Items(numbers), numbers.Count == 1)));
            }
        }

        Add("not_lowest", items.Select(item => item.Item).Where(item => item is { IsOffered: true, NotLowest: true }), (which, one) => $"The lowest price is not selected for {which}. The {(one ? "reason stands" : "reasons stand")} there.");
        Add("not_quoted", items.Select(item => item.Item).Where(item => item.Outcome == ComparisonOutcome.NotQuoted), (which, one) => $"There is no price for {which}: {(one ? "it is" : "they are")} shown to the customer as Not quoted.");
        Add("left_out", basis.Items.Where(item => item.Outcome == ComparisonOutcome.LeftOut), (which, one) => $"The comparison leaves out {which}, so {(one ? "it is" : "they are")} not offered.");
        Add("zero_price", items.Where(item => item.Price is { Amount: 0 }).Select(item => item.Item), (which, _) => $"The price of {which} is 0.");
        Add(
            "not_counted",
            basis.Items.Where(item => !item.IsOffered && !terms.Of(item.Key).IsEmpty),
            (which, one) => $"The charges and profit set for {which} are not counted, because no supplier is selected for {(one ? "it" : "them")}.");
        return notes;
    }

    private static string Listed(IReadOnlyList<string> parts) => parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";

    /// <summary>A short text that is another one as soon as the comparison says anything else that the figures here stand on.</summary>
    private static string Stamp(CostBasis basis)
    {
        var text = new StringBuilder();
        void Say(params object?[] parts) =>
            text.AppendJoin('\u001f', parts.Select(part => part is decimal number ? number.ToString("0.############", CultureInfo.InvariantCulture) : Convert.ToString(part, CultureInfo.InvariantCulture))).Append('\n');

        Say(basis.ComparisonNumber, basis.Currency);
        foreach (var item in basis.Items.OrderBy(item => item.What.Number))
        {
            Say(item.Key, item.What.Number, item.What.Quantity, item.What.UnitId, item.Outcome, item.SupplierId, item.UnitCost, item.Cost, item.NotLowest, item.Reason);
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..32];
    }
}
