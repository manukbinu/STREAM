using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// One item of one version of a cost sheet, as it stood when the sheet was submitted: a copy of what the price comparison said about it, and of everything that was worked out from that. A sheet that can be
/// changed has none: its items are read from the comparison. Changes are logged as changes of the cost sheet.
/// </summary>
[NotAudited]
public sealed class CostSheetLine : CompanyEntity
{
    private CostSheetLine()
    {
    }

    public long RevisionId { get; private set; }

    /// <summary>The number it has in the comparison.</summary>
    public int Number { get; private set; }

    /// <summary>What it is told by there (<see cref="ComparisonKeys"/>). Unique in a version.</summary>
    public string Key { get; private set; } = string.Empty;

    public long? RfqLineId { get; private set; }

    public long? ItemId { get; private set; }

    public string? ItemCode { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string? Specification { get; private set; }

    public string? ManufacturerName { get; private set; }

    public string? PartNumber { get; private set; }

    public DateOnly? RequiredDate { get; private set; }

    public decimal Quantity { get; private set; }

    public long? UnitId { get; private set; }

    public string? UnitCode { get; private set; }

    /// <summary>Whether it is offered, or shown as Not quoted. One that the comparison leaves out has no row.</summary>
    public ComparisonOutcome Outcome { get; private set; }

    public long? SupplierId { get; private set; }

    /// <summary>The supplier's unit price in the currency of the sheet.</summary>
    public decimal? UnitCost { get; private set; }

    /// <summary>Another supplier had a lower price and was not selected.</summary>
    public bool NotLowest { get; private set; }

    /// <summary>Why not.</summary>
    public string? Reason { get; private set; }

    public int? DeliveryDays { get; private set; }

    // ---- What it is offered at: all of it, or nothing for an item without a price ----------------------------------------------

    public decimal? Cost { get; private set; }

    public decimal? OwnCharges { get; private set; }

    public decimal? SharedCharges { get; private set; }

    public decimal? ProfitPercent { get; private set; }

    public decimal? Profit { get; private set; }

    public decimal? UnitPrice { get; private set; }

    public decimal? Amount { get; private set; }

    /// <exception cref="DomainException">It is offered and has no price, or the other way round.</exception>
    public static CostSheetLine Create(CostSheetRevision revision, CostedItem item)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(item);
        var (basis, price) = (item.Item, item.Price);
        if (basis.Outcome is not (ComparisonOutcome.Offered or ComparisonOutcome.NotQuoted) || basis.Outcome == ComparisonOutcome.Offered != price is not null)
        {
            throw new DomainException("cost_sheet_line.invalid", "An item is kept with its price, or as not quoted.");
        }

        var what = basis.What;
        return new CostSheetLine
        {
            RevisionId = revision.Id,
            Number = what.Number,
            Key = basis.Key,
            RfqLineId = what.RfqLineId,
            ItemId = what.ItemId,
            ItemCode = what.ItemCode,
            Description = what.Description,
            Specification = what.Specification,
            ManufacturerName = what.ManufacturerName,
            PartNumber = what.PartNumber,
            RequiredDate = what.RequiredDate,
            Quantity = what.Quantity,
            UnitId = what.UnitId,
            UnitCode = what.UnitCode,
            Outcome = basis.Outcome.Value,
            SupplierId = price is null ? null : basis.SupplierId,
            UnitCost = price is null ? null : basis.UnitCost,
            NotLowest = basis.NotLowest,
            Reason = basis.Reason,
            DeliveryDays = price is null ? null : basis.DeliveryDays,
            Cost = price?.Cost,
            OwnCharges = price?.OwnCharges,
            SharedCharges = price?.SharedCharges,
            ProfitPercent = price?.ProfitPercent,
            Profit = price?.Profit,
            UnitPrice = price?.UnitPrice,
            Amount = price?.Amount,
        };
    }

    /// <summary>What the comparison said about it.</summary>
    public CostBasisItem Basis() => new(
        Key,
        new QuotationLineAsked(Number, RfqLineId, ItemId, ItemCode, Description, Specification, ManufacturerName, PartNumber, Quantity, UnitId, UnitCode, RequiredDate),
        Outcome,
        SupplierId,
        UnitCost,
        Cost,
        NotLowest,
        Reason,
        DeliveryDays);

    /// <summary>What it is offered at.</summary>
    public CostedPrice? Price() => Amount is { } amount
        ? new CostedPrice(Cost ?? 0, OwnCharges ?? 0, SharedCharges ?? 0, ProfitPercent ?? 0, Profit ?? 0, UnitPrice ?? 0, amount)
        : null;
}

/// <summary>
/// One charge of one version of a cost sheet: for the whole RFQ, or for one item. It is what a person puts in, whatever the state of the sheet; what it came to, at which rate and under which name is written
/// beside it when the sheet is submitted. Changes are logged as changes of the cost sheet.
/// </summary>
[NotAudited]
public sealed class CostSheetCharge : CompanyEntity
{
    /// <summary>The most charges there can be for the whole RFQ, and for one item.</summary>
    public const int MaxCharges = 50;

    public const int MaxDescription = 200;

    /// <summary>How many decimals an amount can have, whatever its currency.</summary>
    public const int MaxValueDecimals = 4;

    private CostSheetCharge()
    {
    }

    public long RevisionId { get; private set; }

    /// <summary>The item it is for, as the comparison tells it; null for the whole RFQ.</summary>
    public string? ItemKey { get; private set; }

    /// <summary>Its place among the charges of the RFQ, or of the item, from 1.</summary>
    public int Position { get; private set; }

    public long ChargeTypeId { get; private set; }

    public string? Description { get; private set; }

    public ChargeBasis Basis { get; private set; }

    /// <summary>The amount, or the percentage.</summary>
    public decimal Value { get; private set; }

    /// <summary>The currency of an amount; null for a percentage.</summary>
    public string? Currency { get; private set; }

    // ---- As it stood when the sheet was submitted ------------------------------------------------------------------------------

    /// <summary>What the kind of charge was called.</summary>
    public string? TypeName { get; private set; }

    public decimal? Rate { get; private set; }

    /// <summary>What it came to in the currency of the sheet; null for one that did not count.</summary>
    public decimal? Amount { get; private set; }

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static CostSheetCharge Create(CostSheetRevision revision, string? itemKey, int position, CostCharge charge)
    {
        ArgumentNullException.ThrowIfNull(revision);
        if (position < 1 || itemKey is { Length: 0 or > ComparisonKeys.MaxLength })
        {
            throw new DomainException("cost_sheet_charge.invalid", "A charge needs a place, and the item it is for if it is for one.");
        }

        var row = new CostSheetCharge { RevisionId = revision.Id, ItemKey = itemKey, Position = position };
        row.Change(charge);
        return row;
    }

    /// <summary>The same charge in the next version, as a person put it in. What it comes to is worked out there.</summary>
    public CostSheetCharge CopyTo(CostSheetRevision next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return Create(next, ItemKey, Position, Charge());
    }

    /// <summary>What a person put in.</summary>
    public CostCharge Charge() => new(ChargeTypeId, Description, Basis, Value, Currency);

    /// <returns>Whether that changed anything.</returns>
    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public bool Change(CostCharge charge)
    {
        ArgumentNullException.ThrowIfNull(charge);
        var tidy = charge with { Description = OrgText.Clean(charge.Description), Currency = charge.Basis == ChargeBasis.Amount ? Currencies.Clean(charge.Currency) : null };
        if (tidy.ChargeTypeId <= 0
            || tidy.Value is < 0 or > Costing.MaxAmount
            || (tidy.Basis == ChargeBasis.Percentage && tidy.Value > Costing.MaxPercent)
            || (tidy.Basis == ChargeBasis.Amount && tidy.Currency is null)
            || tidy.Description is { Length: > MaxDescription })
        {
            throw new DomainException("cost_sheet_charge.invalid", "A charge needs its kind, and an amount in a currency or a percentage, not below 0.");
        }

        if (tidy == Charge())
        {
            return false;
        }

        ChargeTypeId = tidy.ChargeTypeId;
        Description = tidy.Description;
        Basis = tidy.Basis;
        Value = tidy.Value;
        Currency = tidy.Currency;
        return true;
    }

    /// <summary>The sheet is submitted, and this is what the charge comes to.</summary>
    public void Settle(string typeName, decimal? rate, decimal? amount)
    {
        TypeName = typeName;
        Rate = rate;
        Amount = amount;
    }

    /// <summary>The sheet is worked on again.</summary>
    public void Unsettle()
    {
        TypeName = null;
        Rate = null;
        Amount = null;
    }
}
