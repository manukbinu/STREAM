using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

// What the customer is asked for the items of an RFQ, as the API speaks of it (docs/adr/0070). It is for the company's own people: it shows costs and profit, and names the suppliers by ID and name; their e-mail
// addresses, telephone numbers and contacts are never in an answer. Every figure is worked out here: the window shows what it is told, also while a person is still trying things out (the preview).

/// <summary>One cost sheet in the list. The figures of one that can be changed are what the price comparison says now; those of a submitted or approved one are what was kept.</summary>
/// <param name="Status"><c>draft</c>, <c>submitted</c>, <c>returned</c>, <c>approved</c>, or how its proposal ended: <c>finalised</c> or <c>not_accepted</c>.</param>
/// <param name="Revision">The number of the latest version: 0 for the original.</param>
/// <param name="ItemCount">How many items there are, without the ones the comparison leaves out.</param>
/// <param name="OfferedCount">How many of them have a price.</param>
/// <param name="Charges">Null while it cannot be told, because an exchange rate is missing.</param>
/// <param name="Total">What the customer is asked; null, like <paramref name="Profit"/>, while nobody has entered the profit percentage.</param>
/// <param name="Decimals">How many decimals an amount of the currency is written with.</param>
public sealed record CostSheetSummary(
    long Id,
    string Number,
    int Revision,
    long RfqId,
    string RfqNumber,
    string? RfqTitle,
    long CustomerId,
    string CustomerCode,
    string CustomerName,
    string Status,
    int ItemCount,
    int OfferedCount,
    decimal? Cost,
    decimal? Charges,
    decimal? Profit,
    decimal? Total,
    string? Currency,
    int Decimals,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    DateTimeOffset? SubmittedAt,
    string? SubmittedByName,
    DateTimeOffset? ApprovedAt,
    string? ApprovedByName,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    uint Version);

/// <summary>One charge, with what it comes to.</summary>
/// <param name="ChargeTypeName">What the kind of charge is called now; in a submitted or approved sheet, what it was called then.</param>
/// <param name="Basis"><c>amount</c> or <c>percentage</c>.</param>
/// <param name="Value">The amount in <paramref name="Currency"/>, or the percentage of the cost.</param>
/// <param name="Currency">Null for a percentage.</param>
/// <param name="Decimals">How many decimals an amount of <paramref name="Currency"/> is written with.</param>
/// <param name="Amount">What it comes to in the currency of the sheet; null when no exchange rate is known for it, or when it is for an item that is not offered.</param>
public sealed record CostChargeDetail(long ChargeTypeId, string ChargeTypeName, string? Description, string Basis, decimal Value, string? Currency, int Decimals, decimal? Amount);

/// <summary>One item: what it costs, what comes on top, and what the customer is asked for it. Cost, charges and profit always add up to the amount.</summary>
/// <param name="Key">What an answer names it by. It does not change.</param>
/// <param name="Outcome"><c>offered</c> or <c>not_quoted</c>; null while the price comparison is being changed and has still to decide.</param>
/// <param name="UnitCost">The selected supplier's unit price in the currency of the sheet.</param>
/// <param name="NotLowest">Another supplier has a lower price and was not selected: <paramref name="Reason"/> says why.</param>
/// <param name="OwnProfitPercent">The profit percentage that was set for this item alone; null when it takes the one of the sheet.</param>
/// <param name="OwnCharges">The charges for this item alone, and what they come to together: <paramref name="OwnChargesTotal"/>.</param>
/// <param name="SharedCharges">Its share of the charges for the whole RFQ.</param>
/// <param name="Charges">The two together.</param>
/// <param name="ProfitPercent">The percentage that is reckoned with: its own, or the one of the sheet.</param>
/// <param name="PreviousUnitPrice">What the customer was asked for it in the version before; null when there is none, or it was in another currency.</param>
public sealed record CostItemDetail(
    string Key,
    int Number,
    string? CustomerLineReference,
    string? CustomerMaterialNumber,
    long? ItemId,
    string? ItemCode,
    string Description,
    string? Specification,
    string? ManufacturerName,
    string? PartNumber,
    DateOnly? RequiredDate,
    decimal Quantity,
    string? UnitCode,
    string? Outcome,
    long? SupplierId,
    string? SupplierCode,
    string? SupplierName,
    decimal? UnitCost,
    decimal? Cost,
    bool NotLowest,
    string? Reason,
    int? DeliveryDays,
    decimal? OwnProfitPercent,
    IReadOnlyList<CostChargeDetail> OwnCharges,
    decimal? OwnChargesTotal,
    decimal? SharedCharges,
    decimal? Charges,
    decimal? ProfitPercent,
    decimal? Profit,
    decimal? UnitPrice,
    decimal? Amount,
    decimal? PreviousUnitPrice);

/// <summary>Everything that is worked out: what the window draws, of what is saved or of what a person is trying out.</summary>
/// <param name="Currency">The currency of the price comparison.</param>
/// <param name="Rates">The exchange rates of the currencies the charges are in.</param>
/// <param name="ProfitPercent">The profit on cost and charges; null while nobody has entered it.</param>
/// <param name="Charges">The charges for the whole RFQ, which are shared over the items by what those cost.</param>
/// <param name="ChargesTotal">All charges, with those for single items; null while an exchange rate is missing.</param>
/// <param name="Total">What the customer is asked; null, like <paramref name="Profit"/>, while it cannot be told.</param>
/// <param name="Problems">What has to be put right before the sheet can be submitted.</param>
/// <param name="Notes">What whoever approves it should know; of a submitted or approved one, what they were told.</param>
/// <param name="Stamp">Another one as soon as the comparison says anything else. It is sent back when the sheet is submitted, so that nobody submits costs they have not seen.</param>
public sealed record CostSheetFigures(
    string? Currency,
    int Decimals,
    IReadOnlyList<ComparisonRateDetail> Rates,
    decimal? ProfitPercent,
    IReadOnlyList<CostChargeDetail> Charges,
    IReadOnlyList<CostItemDetail> Items,
    int ItemCount,
    int OfferedCount,
    decimal? Cost,
    decimal? ChargesTotal,
    decimal? Profit,
    decimal? Total,
    IReadOnlyList<CostNote> Problems,
    IReadOnlyList<CostNote> Notes,
    string Stamp);

/// <summary>One cost sheet as its window shows it, with one of its versions.</summary>
/// <param name="Revision">The number of the version that is shown.</param>
/// <param name="Status">Where the cost sheet stands; of a version before the latest, always <c>approved</c>.</param>
/// <param name="LatestRevision">The number of the latest version. One before it stays as it was approved.</param>
/// <param name="Versions">All of them, the latest first.</param>
/// <param name="IsChangeable">Whether what is shown can be changed as it is: the latest version of a draft, or of one that was sent back.</param>
/// <param name="ApproverRoleName">The role whose members approve it, as it was when it was submitted.</param>
/// <param name="CanApprove">Whether the person asking may approve or return it now: it is waiting, and they hold that role.</param>
/// <param name="ReturnReason">Why an approver sent it back; null unless it was returned.</param>
/// <param name="StatusChangedAt">When it was last submitted, approved, returned or taken back, and by whom.</param>
/// <param name="Chain">The records that belong together with it, as far as the person may see them.</param>
public sealed record CostSheetDetail(
    long Id,
    string Number,
    int Revision,
    string Status,
    int LatestRevision,
    IReadOnlyList<RecordVersion> Versions,
    bool IsChangeable,
    long RfqId,
    string RfqNumber,
    string? RfqTitle,
    long CustomerId,
    string CustomerCode,
    string CustomerName,
    string? CustomerRfqNumber,
    string ComparisonNumber,
    string? Remarks,
    CostSheetFigures Figures,
    string? ApproverRoleName,
    bool CanApprove,
    string? ReturnReason,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedByName,
    DateTimeOffset? SubmittedAt,
    string? SubmittedByName,
    DateTimeOffset? ApprovedAt,
    string? ApprovedByName,
    IReadOnlyList<RecordStep> Chain,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    uint Version);

/// <summary>An RFQ a cost sheet can be made for: its price comparison is completed.</summary>
/// <param name="CostSheetId">The cost sheet it already has: there is one for an RFQ.</param>
/// <param name="CostSheetStatus">Where that one stands.</param>
public sealed record CostSheetRfqOption(long Id, string Number, string? Title, string CustomerCode, string CustomerName, long? CostSheetId, string? CostSheetNumber, string? CostSheetStatus);

// ---- What a person puts in --------------------------------------------------------------------------------------------------------

public sealed record CreateCostSheetInput
{
    public long? RfqId { get; init; }
}

public sealed record CostChargeInput
{
    public long? ChargeTypeId { get; init; }

    public string? Description { get; init; }

    /// <summary><c>amount</c> or <c>percentage</c>.</summary>
    public string? Basis { get; init; }

    public decimal? Value { get; init; }

    /// <summary>The currency of an amount.</summary>
    public string? Currency { get; init; }
}

/// <summary>What a person sets for one item alone.</summary>
public sealed record CostItemInput
{
    public string? Key { get; init; }

    /// <summary>Its own profit percentage; null to take the one of the sheet.</summary>
    public decimal? ProfitPercent { get; init; }

    /// <summary>The charges for this item alone: the whole list. Left out, they stay; empty, there are none.</summary>
    public IReadOnlyList<CostChargeInput>? Charges { get; init; }
}

/// <summary>What a person has put in, whether to look what comes of it, to save it, or to submit the sheet with it. It is the same for all three.</summary>
public record CostSheetInput
{
    /// <summary>The profit on cost and charges, for every item without one of its own.</summary>
    public decimal? ProfitPercent { get; init; }

    /// <summary>The charges for the whole RFQ: the whole list. Left out, they stay; empty, there are none.</summary>
    public IReadOnlyList<CostChargeInput>? Charges { get; init; }

    /// <summary>The items the person has set something for. One that is left out stays as it is.</summary>
    public IReadOnlyList<CostItemInput>? Items { get; init; }

    /// <summary>The rates the person sees. One that is left out stays what it is; one for a new currency is the day's.</summary>
    public IReadOnlyList<ComparisonRateInput>? Rates { get; init; }

    /// <summary>Take the day's rate for every currency, whatever was typed. If the source cannot be reached, the rates stay.</summary>
    public bool TodaysRates { get; init; }

    public string? Remarks { get; init; }
}

public sealed record SaveCostSheetInput : CostSheetInput
{
    public uint? Version { get; init; }
}

public sealed record SubmitCostSheetInput : CostSheetInput
{
    public uint? Version { get; init; }

    /// <summary>The stamp of the figures the person was looking at.</summary>
    public string? Stamp { get; init; }
}

/// <summary>What somebody approves, or takes back: the version they were looking at.</summary>
public sealed record CostSheetVersionInput
{
    public uint? Version { get; init; }
}

public sealed record ReturnCostSheetInput
{
    public uint? Version { get; init; }

    public string? Reason { get; init; }
}

// ---- Requests ---------------------------------------------------------------------------------------------------------------------

public sealed record ListCostSheetsQuery(PageRequest Page, string? Status, long? RfqId, long? CustomerId) : IQuery<PagedResult<CostSheetSummary>>;

/// <param name="Revision">The version to show; the latest when it is left out.</param>
public sealed record GetCostSheetQuery(long Id, bool IncludeDeleted, int? Revision = null) : IQuery<CostSheetDetail>;

/// <param name="Costed">Search the RFQs that have a cost sheet, to filter the list by one, instead of those that can be given one.</param>
public sealed record ListCostSheetRfqOptionsQuery(string? Search, IReadOnlyList<long>? Ids, int? Take, bool Costed = false) : IQuery<IReadOnlyList<CostSheetRfqOption>>;

public sealed record CreateCostSheetCommand(CreateCostSheetInput Input) : ICommand<CostSheetDetail>;

/// <summary>What would come of this input. Nothing is saved.</summary>
public sealed record PreviewCostSheetQuery(long Id, CostSheetInput Input) : IQuery<CostSheetFigures>;

public sealed record SaveCostSheetCommand(long Id, SaveCostSheetInput Input) : ICommand<CostSheetDetail>;

/// <summary>Saves the input and hands the sheet to the people who approve cost sheets. It saves itself, and starts over when the comparison is changed at the same moment.</summary>
public sealed record SubmitCostSheetCommand(long Id, SubmitCostSheetInput Input) : IRequest<CostSheetDetail>;

public sealed record ApproveCostSheetCommand(long Id, uint? Version) : IRequest<CostSheetDetail>;

public sealed record ReturnCostSheetCommand(long Id, uint? Version, string? Reason) : IRequest<CostSheetDetail>;

/// <summary>Takes a submitted or approved cost sheet back, to change it.</summary>
public sealed record ReopenCostSheetCommand(long Id, uint? Version) : IRequest<CostSheetDetail>;

public sealed record DeleteCostSheetCommand(long Id) : IRequest<Unit>;

public sealed record RestoreCostSheetCommand(long Id) : IRequest<CostSheetDetail>;

/// <summary>The words the API speaks, in one place.</summary>
internal static class CostSheetWire
{
    public const string Approved = "approved";

    /// <param name="closedAs">How its proposal ended, if it has: that is what counts then.</param>
    public static string Of(CostSheetStatus status, ProposalOutcome? closedAs) => closedAs is { } outcome ? ProposalWire.Of(outcome) : status switch
    {
        CostSheetStatus.Submitted => "submitted",
        CostSheetStatus.Returned => "returned",
        CostSheetStatus.Approved => Approved,
        _ => "draft",
    };

    public static string Of(ChargeBasis basis) => basis == ChargeBasis.Percentage ? "percentage" : "amount";

    public static ChargeBasis? BasisOf(string? word) => word switch
    {
        "amount" => ChargeBasis.Amount,
        "percentage" => ChargeBasis.Percentage,
        _ => null,
    };
}

/// <summary>Which cost sheets a list shows. <c>All</c> is everything that is not deleted.</summary>
internal enum CostSheetStatusFilter
{
    All,
    Draft,
    Submitted,
    Returned,
    Approved,
    Finalised,
    NotAccepted,
    Deleted,
}

internal static class CostSheetStatusFilters
{
    /// <summary>Nothing, blank and "all" mean everything not deleted. The words are not case-sensitive. Anything else is not a status.</summary>
    public static bool TryParse(string? value, out CostSheetStatusFilter filter)
    {
        (var known, filter) = value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => (true, CostSheetStatusFilter.All),
            "draft" => (true, CostSheetStatusFilter.Draft),
            "submitted" => (true, CostSheetStatusFilter.Submitted),
            "returned" => (true, CostSheetStatusFilter.Returned),
            "approved" => (true, CostSheetStatusFilter.Approved),
            "finalised" => (true, CostSheetStatusFilter.Finalised),
            "not_accepted" => (true, CostSheetStatusFilter.NotAccepted),
            "deleted" => (true, CostSheetStatusFilter.Deleted),
            _ => (false, CostSheetStatusFilter.All),
        };
        return known;
    }

    public static CostSheetStatusFilter Of(string? value) => TryParse(value, out var filter) ? filter : CostSheetStatusFilter.All;
}

internal static class CostSheetErrorsOf
{
    public static readonly Error NotFound = Error.NotFound("cost_sheet.not_found", "The cost sheet was not found.");

    public static readonly Error VersionNotFound = Error.NotFound("cost_sheet.version_not_found", "This cost sheet has no such version.");

    public static readonly Error RfqUnavailable = OnField("cost_sheet.rfq_unavailable", "rfqId", "Choose an RFQ whose prices have been compared.");

    /// <summary>The costs are the prices of a completed comparison, and this one can still change.</summary>
    public static Error ComparisonOpen(string comparisonNumber) =>
        OnField("cost_sheet.comparison_open", "rfqId", $"Complete price comparison {comparisonNumber} first: its prices are the costs of the cost sheet.");

    /// <summary>An RFQ has one cost sheet: it is opened, not made again.</summary>
    public static Error AlreadyThere(string rfqNumber, string number) =>
        CommonErrors.ConflictOnField("cost_sheet.already_there", "rfqId", $"{rfqNumber} already has cost sheet {number}. Open that one.");

    public static Error AlreadyThere() =>
        CommonErrors.ConflictOnField("cost_sheet.already_there", "rfqId", "This RFQ already has a cost sheet. Open that one.");

    /// <summary>The comparison its costs are from was deleted after it: that one comes back first.</summary>
    public static Error ComparisonDeleted(string comparisonNumber) =>
        Error.Conflict("cost_sheet.comparison_deleted", $"Price comparison {comparisonNumber}, which its costs are from, is deleted. Restore that one first.");

    public static readonly Error ItemNotFound = OnField("cost_sheet.item_not_found", "items", "One of the items is no longer in the price comparison. Reload the cost sheet and try again.");

    public static Error ChargeTypeUnavailable(string field) => OnField("cost_sheet.charge_type_unavailable", field, "One of the charge types is no longer offered. Choose another.");

    /// <summary>What the person was looking at is not what the comparison says now: they look again before they submit it.</summary>
    public static readonly Error CostsChanged = Error.Conflict(
        "cost_sheet.costs_changed",
        "The price comparison has changed since you opened this cost sheet. The costs are shown as they are now: look at them, and submit it again.");

    /// <summary>The customer has these prices, or may have them: they stay what they were.</summary>
    public static Error ProposalSent(string number, string proposalNumber) =>
        Error.Conflict("cost_sheet.proposal_sent", $"Proposal {proposalNumber} has gone to the customer with the prices of {number}, so they stay. Start a new revision of the proposal to change them.");

    /// <summary>A proposal, even one that is only a draft, stands on its cost sheet.</summary>
    public static Error HasProposal(string number, string proposalNumber) =>
        Error.Conflict("cost_sheet.in_use", $"Proposal {proposalNumber} was made from {number}. Delete the proposal first.");

    public static Error NotReady(IReadOnlyList<CostNote> problems) => Error.BusinessRule("cost_sheet.not_ready", string.Join(' ', problems.Select(problem => problem.Message)));

    public static readonly Error NoApprover = Error.BusinessRule(
        "cost_sheet.no_approver",
        "No role has been chosen to approve cost sheets yet. Ask an administrator to choose one in Operations, RFQ Settings.");

    public static readonly Error NotAnApprover = Error.Forbidden("cost_sheet.not_an_approver", "Only people in the role that approves cost sheets can approve or return this one.");

    private static Error OnField(string code, string field, string message) => Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });
}
