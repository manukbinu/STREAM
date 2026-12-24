using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where a cost sheet stands.</summary>
public enum CostSheetStatus
{
    /// <summary>Being worked on. Its costs are what the price comparison says now, and what a person sets can be changed.</summary>
    Draft = 0,

    /// <summary>Handed to the people who approve cost sheets, and waiting for one of them. Its figures are kept as they were.</summary>
    Submitted = 1,

    /// <summary>An approver sent it back with a reason. It can be changed again.</summary>
    Returned = 2,

    /// <summary>One of the approvers accepted it: these are the prices the customer is offered.</summary>
    Approved = 3,
}

/// <summary>
/// What the customer is asked for the items of one RFQ: the selected suppliers' prices from its price comparison, the charges that come on top, and the profit (docs/adr/0070). At most one for an RFQ, in
/// versions. While it can be changed it holds only what people set, and its costs are read from the comparison whenever it is looked at; everything is worked out by <see cref="Costing"/>. Submitting it writes
/// the figures down, and from then on they stay until somebody takes it back.
/// <para>
/// It is made in the RFQ's branch and stays that branch's, and like the RFQ it posts nothing and belongs to no financial period. It changes neither the RFQ, nor a quotation, nor what the comparison says. Its
/// versions, items and charges are rows of their own that name it; what changes in them is written in the log as a change of the cost sheet. The log holds no amount, no percentage, no rate and none of the
/// words in which somebody explains one: those are read by whoever holds the right to cost sheets.
/// </para>
/// </summary>
[ActivityScope("Operations", "Activity")]
public sealed class CostSheet : BranchEntity, IHasAuditLabel
{
    public const int MaxCreatedByName = 200;
    public const int MaxReturnReason = 500;

    private CostSheet()
    {
    }

    /// <summary>The company's own number for it (<c>CS-26-00001</c>), given when it is made. Unique in the company.</summary>
    public string Number { get; private set; } = string.Empty;

    public long RfqId { get; private set; }

    /// <summary>The price comparison its costs are from.</summary>
    public long ComparisonId { get; private set; }

    /// <summary>Where it stands. Changed only by the methods below, which record it.</summary>
    [RecordedByActivity]
    public CostSheetStatus Status { get; private set; } = CostSheetStatus.Draft;

    /// <summary>The number of the latest version: 0 for the original, then 1, 2 and so on.</summary>
    [OperationalData]
    public int LatestRevision { get; private set; }

    /// <summary>The role that approves it, kept when it is submitted: whoever holds this one decides, whatever the company chooses for the next.</summary>
    [RecordedByActivity]
    public long? ApproverRoleId { get; private set; }

    [RecordedByActivity]
    public string? ApproverRoleName { get; private set; }

    /// <summary>Why an approver sent it back; null unless it is Returned. It can speak of prices and of the profit, so the log says only that there is one.</summary>
    [OperationalData]
    public string? ReturnReason { get; private set; }

    /// <summary>When it was last submitted, approved, returned or taken back.</summary>
    [OperationalData]
    public DateTimeOffset? StatusChangedAt { get; private set; }

    [OperationalData]
    public long? StatusChangedBy { get; private set; }

    [OperationalData]
    public string? StatusChangedByName { get; private set; }

    /// <summary>How the proposal that was made from it ended (docs/adr/0071); null while it has not. With that the cost sheet is locked, until the proposal is reopened.</summary>
    [RecordedByActivity]
    public ProposalOutcome? ClosedAs { get; private set; }

    /// <summary>The person who made it, by name, as they were called then.</summary>
    [OperationalData]
    public string CreatedByName { get; private set; } = string.Empty;

    /// <summary>Goes up when only the rows that belong to it change, so that its version moves with them.</summary>
    [OperationalData]
    public int Changes { get; private set; }

    /// <summary>Whether it can be changed: while it is a draft, and after it was sent back. Its costs then follow the price comparison.</summary>
    public bool IsChangeable => Status is CostSheetStatus.Draft or CostSheetStatus.Returned;

    public string AuditLabel => Number;

    /// <summary>A new one, a draft. Its company and branch are not named here: the platform stamps them from the working context when it is saved.</summary>
    /// <exception cref="DomainException">It has no number, or the comparison is of another RFQ.</exception>
    public static CostSheet Create(string number, PriceComparison comparison, StatusChange by)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        if (string.IsNullOrWhiteSpace(number) || number.Length > DocumentNumbers.MaxCostSheetNumberLength)
        {
            throw new DomainException("cost_sheet.invalid_number", "A cost sheet needs a number.");
        }

        return new CostSheet { Number = number, RfqId = comparison.RfqId, ComparisonId = comparison.Id, LatestRevision = comparison.LatestRevision, CreatedByName = Cut(by.ByName) };
    }

    /// <summary>What a person changed was saved. The log says what kind of thing it was and for which items; nothing else.</summary>
    /// <param name="changed">What was changed, in words: "the profit percentage", "the charges of items 2 and 3".</param>
    public void RecordSaved(IReadOnlyList<string> changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Changed {(changed.Count == 1 ? changed[0] : $"{string.Join(", ", changed.Take(changed.Count - 1))} and {changed[^1]}")} in cost sheet '{Number}'",
            newValues: new { changed });
    }

    // ---- Where it stands -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Hands it to the people who approve cost sheets, keeping the role that does. From now on it cannot be changed, and neither can the comparison its costs are from. The caller has judged that nothing is
    /// missing and that somebody is there to approve it.
    /// </summary>
    public Result Submit(long approverRoleId, string approverRoleName, string rfqNumber, StatusChange by)
    {
        if (!IsChangeable)
        {
            return Result.Failure(CostSheetErrors.NotChangeable(Number, Status));
        }

        var before = Status;
        ApproverRoleId = approverRoleId;
        ApproverRoleName = OrgText.CleanRequired(approverRoleName);
        ReturnReason = null;
        Move(CostSheetStatus.Submitted, by);
        Raise(
            ActivityNames.SubmitCostSheet,
            $"Submitted cost sheet '{Number}' of RFQ '{rfqNumber}' for approval",
            oldValues: new { status = before.ToString() },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision), approverRole = ApproverRoleName },
            details: new { rfq = rfqNumber });
        return Result.Success();
    }

    /// <summary>One of the approvers accepts it. Only one that is waiting can be approved.</summary>
    public Result Approve(StatusChange by)
    {
        if (Status != CostSheetStatus.Submitted)
        {
            return Result.Failure(CostSheetErrors.NotWaiting(Number, Status));
        }

        Move(CostSheetStatus.Approved, by);
        Raise(
            ActivityNames.ApproveCostSheet,
            $"Approved cost sheet '{Number}'",
            oldValues: new { status = nameof(CostSheetStatus.Submitted) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    /// <summary>One of the approvers sends it back, saying why. Only one that is waiting can be returned.</summary>
    public Result Return(string? reason, StatusChange by)
    {
        if (Status != CostSheetStatus.Submitted)
        {
            return Result.Failure(CostSheetErrors.NotWaiting(Number, Status));
        }

        var why = string.IsNullOrWhiteSpace(reason) ? string.Empty : reason.ReplaceLineEndings("\n").Trim();
        if (why.Length is 0 or > MaxReturnReason)
        {
            return Result.Failure(CostSheetErrors.ReasonRequired());
        }

        ReturnReason = why;
        Move(CostSheetStatus.Returned, by);
        Raise(
            ActivityNames.ReturnCostSheet,
            $"Returned cost sheet '{Number}' with a reason",
            oldValues: new { status = nameof(CostSheetStatus.Submitted) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    /// <summary>It is taken back, to be changed: it follows the comparison again, and has to be approved again.</summary>
    public Result Reopen(StatusChange by)
    {
        if (ClosedAs is { } outcome)
        {
            return Result.Failure(CostSheetErrors.Closed(Number, outcome));
        }

        if (IsChangeable)
        {
            return Result.Failure(CostSheetErrors.NotSubmitted(Number));
        }

        var before = Status;
        Move(CostSheetStatus.Draft, by);
        Raise(
            ActivityNames.ReopenCostSheet,
            $"Took back cost sheet '{Number}' to change it",
            oldValues: new { status = before.ToString() },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    // ---- Together with its proposal (docs/adr/0071) ----------------------------------------------------------------------------

    /// <summary>
    /// A proposal was made from it, or is being sent with its prices. Nothing about it changes but its version: whoever takes it back or deletes it at the same moment then starts over, and sees the proposal.
    /// </summary>
    public void RecordOffered() => Changes++;

    /// <summary>The customer asked for something else, so there is a new version: a draft that starts with everything people had set in the one before. It has to be approved again.</summary>
    /// <exception cref="DomainException">It is not approved, or it is locked. A proposal that was sent stands on an approved cost sheet.</exception>
    public void AddRevision(string proposalNumber, StatusChange by)
    {
        if (Status != CostSheetStatus.Approved || ClosedAs is not null || LatestRevision >= CostSheetRevision.MaxRevisions)
        {
            throw new DomainException("cost_sheet.no_next_revision", "Only an approved cost sheet that is not locked gets a next version.");
        }

        LatestRevision++;
        Move(CostSheetStatus.Draft, by);
        Raise(
            ActivityNames.Update,
            $"Started {SupplierQuotationRevision.NameOf(LatestRevision)} of cost sheet '{Number}' for proposal '{proposalNumber}'",
            oldValues: new { status = nameof(CostSheetStatus.Approved), version = SupplierQuotationRevision.NameOf(LatestRevision - 1) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
    }

    /// <summary>The latest version is taken away with the one of the proposal, which was not sent. The one before it was approved, and is what counts again.</summary>
    /// <param name="approved">The version before it.</param>
    /// <exception cref="DomainException">There is only the original, or it is locked.</exception>
    public void RemoveLatestRevision(string proposalNumber, CostSheetRevision approved)
    {
        ArgumentNullException.ThrowIfNull(approved);
        if (LatestRevision == SupplierQuotationRevision.Original || ClosedAs is not null || approved.ApprovedAt is null || approved.Number != LatestRevision - 1)
        {
            throw new DomainException("cost_sheet.revision_stays", "Only a revision of a cost sheet that is not locked can be removed.");
        }

        var before = Status;
        LatestRevision--;
        ReturnReason = null;
        Move(CostSheetStatus.Approved, new StatusChange(approved.ApprovedAt.Value, approved.ApprovedBy ?? 0, approved.ApprovedByName ?? string.Empty));
        Raise(
            ActivityNames.Update,
            $"Removed {SupplierQuotationRevision.NameOf(LatestRevision + 1)} of cost sheet '{Number}' with the one of proposal '{proposalNumber}'",
            oldValues: new { status = before.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision + 1) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
    }

    /// <summary>The proposal ended, so these are the prices that were offered last, and the sheet is locked.</summary>
    public void Close(ProposalOutcome outcome, string proposalNumber)
    {
        ClosedAs = outcome;
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Locked cost sheet '{Number}': proposal '{proposalNumber}' {(outcome == ProposalOutcome.Finalised ? "is finalised" : "was not accepted")}",
            newValues: new { closedAs = outcome.ToString() });
    }

    /// <summary>The proposal was reopened.</summary>
    public void Unlock(string proposalNumber)
    {
        var before = ClosedAs;
        ClosedAs = null;
        Changes++;
        Raise(ActivityNames.Update, $"Unlocked cost sheet '{Number}': proposal '{proposalNumber}' was reopened", oldValues: new { closedAs = before?.ToString() });
    }

    /// <summary>Whether it may be deleted: only while it can be changed. Nobody relies on a draft.</summary>
    public Result CanBeDeleted() => IsChangeable ? Result.Success() : Result.Failure(CostSheetErrors.NotDeletable(Number, Status));

    private void Move(CostSheetStatus to, StatusChange by)
    {
        Status = to;
        StatusChangedAt = by.At;
        StatusChangedBy = by.By;
        StatusChangedByName = Cut(by.ByName);
        Changes++;
    }

    private static string Cut(string? name)
    {
        var clean = OrgText.CleanRequired(name);
        return clean.Length <= MaxCreatedByName ? clean : clean[..MaxCreatedByName];
    }
}

/// <summary>The failures of a cost sheet that are decided by where it stands, not by what was typed.</summary>
public static class CostSheetErrors
{
    public static Error NotChangeable(string number, CostSheetStatus status) =>
        Error.Conflict("cost_sheet.not_changeable", $"Cost sheet {number} is {Describe(status)}. Choose Change again before you change it.");

    public static Error NotDeletable(string number, CostSheetStatus status) =>
        Error.Conflict("cost_sheet.not_changeable", $"Cost sheet {number} is {Describe(status)}. Choose Change again before you delete it.");

    /// <summary>It is not waiting for approval, so it cannot be approved or returned (somebody else may just have done it, or taken it back).</summary>
    public static Error NotWaiting(string number, CostSheetStatus status) =>
        Error.Conflict("cost_sheet.not_waiting_for_approval", $"Cost sheet {number} is not waiting for approval: it is {Describe(status)}.");

    public static Error NotSubmitted(string number) =>
        Error.Conflict("cost_sheet.not_submitted", $"Cost sheet {number} has not been submitted, so it can be changed as it is.");

    public static Error Closed(string number, ProposalOutcome outcome) => ProposalLocks.Closed("cost_sheet.closed", "Cost sheet", number, outcome);

    public static Error ReasonRequired()
    {
        var message = $"Say why the cost sheet is sent back, in at most {CostSheet.MaxReturnReason} characters.";
        return Error.Validation("cost_sheet.return_reason_required", message, new Dictionary<string, string[]> { ["reason"] = [message] });
    }

    private static string Describe(CostSheetStatus status) => status switch
    {
        CostSheetStatus.Submitted => "waiting for approval",
        CostSheetStatus.Approved => "approved",
        CostSheetStatus.Returned => "returned",
        _ => "a draft",
    };
}
