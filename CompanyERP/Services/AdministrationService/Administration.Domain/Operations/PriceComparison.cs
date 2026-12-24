using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where a price comparison stands.</summary>
public enum PriceComparisonStatus
{
    /// <summary>Being worked on. It shows what the suppliers' quotations say now, and what a person decides can be changed.</summary>
    Draft = 0,

    /// <summary>It is decided what becomes of every item. The prices are kept as they stood, whatever becomes of the quotations.</summary>
    Completed = 1,
}

/// <summary>
/// The suppliers' prices for one RFQ side by side, and which supplier is selected for each item (docs/adr/0069): at most one for an RFQ, in versions. While it is a draft it holds only what people decide; the
/// prices are read from the quotations whenever it is looked at (<see cref="PriceComparing"/>). Completing it writes them down, and from then on they stay.
/// <para>
/// It is made in the RFQ's branch and stays that branch's, and like the RFQ it posts nothing and belongs to no financial period. It changes neither the RFQ nor a quotation. Its versions, items and offers are
/// rows of their own that name it; what changes in them is written in the log as a change of the comparison. The log names a supplier by its ID, and holds no price, no exchange rate and no reason: those are
/// read by whoever holds the right to price comparisons.
/// </para>
/// </summary>
[ActivityScope("Operations", "Activity")]
public sealed class PriceComparison : BranchEntity, IHasAuditLabel
{
    public const int MaxCreatedByName = 200;

    private PriceComparison()
    {
    }

    /// <summary>The company's own number for it (<c>PC-26-00001</c>), given when it is made. Unique in the company.</summary>
    public string Number { get; private set; } = string.Empty;

    public long RfqId { get; private set; }

    /// <summary>Where it stands. Changed only by the methods below, which record it.</summary>
    [RecordedByActivity]
    public PriceComparisonStatus Status { get; private set; } = PriceComparisonStatus.Draft;

    /// <summary>The number of the latest version: 0 for the original, then 1, 2 and so on.</summary>
    [OperationalData]
    public int LatestRevision { get; private set; }

    /// <summary>How the proposal that came of it ended (docs/adr/0071); null while it has not. With that the comparison is locked, until the proposal is reopened.</summary>
    [RecordedByActivity]
    public ProposalOutcome? ClosedAs { get; private set; }

    /// <summary>The person who made it, by name, as they were called then.</summary>
    [OperationalData]
    public string CreatedByName { get; private set; } = string.Empty;

    /// <summary>Goes up when only the rows that belong to it change, so that its version moves with them.</summary>
    [OperationalData]
    public int Changes { get; private set; }

    public string AuditLabel => Number;

    /// <summary>A new one, a draft. Its company and branch are not named here: the platform stamps them from the working context when it is saved.</summary>
    /// <exception cref="DomainException">It has no number.</exception>
    public static PriceComparison Create(string number, Rfq rfq, StatusChange by)
    {
        ArgumentNullException.ThrowIfNull(rfq);
        if (string.IsNullOrWhiteSpace(number) || number.Length > DocumentNumbers.MaxPriceComparisonNumberLength)
        {
            throw new DomainException("price_comparison.invalid_number", "A price comparison needs a number.");
        }

        var name = OrgText.CleanRequired(by.ByName);
        return new PriceComparison { Number = number, RfqId = rfq.Id, CreatedByName = name.Length <= MaxCreatedByName ? name : name[..MaxCreatedByName] };
    }

    /// <summary>What a person changed was saved. The log says what kind of thing it was and for which items, and whose IDs were selected; nothing else.</summary>
    /// <param name="changed">What was changed, in words: "the currency", "the choice for items 2 and 3".</param>
    /// <param name="choices">What was chosen for the items whose choice changed: a supplier's ID, or the words for it.</param>
    public void RecordSaved(IReadOnlyList<string> changed, IReadOnlyDictionary<string, string> choices)
    {
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(choices);
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Changed {(changed.Count == 1 ? changed[0] : $"{string.Join(", ", changed.Take(changed.Count - 1))} and {changed[^1]}")} in price comparison '{Number}'",
            newValues: choices.Count == 0 ? new { changed } : new { changed, choices });
    }

    /// <summary>Every item is settled, and the prices are kept as they stand.</summary>
    /// <param name="selected">The items of each selected supplier, by its ID.</param>
    /// <param name="notQuoted">The items the customer gets no price for.</param>
    /// <param name="leftOut">The items that are no part of it.</param>
    public Result Complete(string rfqNumber, IReadOnlyDictionary<string, string> selected, string? notQuoted, string? leftOut)
    {
        if (Status != PriceComparisonStatus.Draft)
        {
            return Result.Failure(PriceComparisonErrors.AlreadyCompleted(Number));
        }

        Status = PriceComparisonStatus.Completed;
        Changes++;
        Raise(
            ActivityNames.CompletePriceComparison,
            $"Completed price comparison '{Number}' of RFQ '{rfqNumber}'",
            oldValues: new { status = nameof(PriceComparisonStatus.Draft) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision), selected, notQuoted, leftOut },
            details: new { rfq = rfqNumber });
        return Result.Success();
    }

    /// <summary>
    /// A cost sheet was made from it, or submitted with its prices (docs/adr/0070). Nothing about it changes but its version: whoever takes it back or deletes it at the same moment then starts over, and sees
    /// the cost sheet.
    /// </summary>
    public void RecordCosted() => Changes++;

    /// <summary>It is taken back, to be changed: from now on it follows the quotations again.</summary>
    public Result Reopen()
    {
        if (ClosedAs is { } outcome)
        {
            return Result.Failure(PriceComparisonErrors.Closed(Number, outcome));
        }

        if (Status != PriceComparisonStatus.Completed)
        {
            return Result.Failure(PriceComparisonErrors.NotCompleted(Number));
        }

        Status = PriceComparisonStatus.Draft;
        Changes++;
        Raise(
            ActivityNames.ReopenPriceComparison,
            $"Took back price comparison '{Number}' to change it",
            oldValues: new { status = nameof(PriceComparisonStatus.Completed) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    // ---- Together with its proposal (docs/adr/0071) ----------------------------------------------------------------------------

    /// <summary>
    /// The customer asked for something else, so there is a new version: a copy of the one before, completed like it. Whoever wants other prices, quantities or suppliers takes it back first; whoever only changes
    /// the profit, a charge or a term does not have to touch it.
    /// </summary>
    /// <exception cref="DomainException">It is not completed, or it is locked. A proposal that was sent stands on a completed comparison.</exception>
    public void AddRevision(string proposalNumber)
    {
        if (Status != PriceComparisonStatus.Completed || ClosedAs is not null || LatestRevision >= PriceComparisonRevision.MaxRevisions)
        {
            throw new DomainException("price_comparison.no_next_revision", "Only a completed comparison that is not locked gets a next version.");
        }

        LatestRevision++;
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Started {SupplierQuotationRevision.NameOf(LatestRevision)} of price comparison '{Number}' for proposal '{proposalNumber}', as a copy",
            oldValues: new { version = SupplierQuotationRevision.NameOf(LatestRevision - 1) },
            newValues: new { version = SupplierQuotationRevision.NameOf(LatestRevision) });
    }

    /// <summary>The latest version is taken away with the one of the proposal, which was not sent. The one before it was completed, and is what counts again.</summary>
    /// <exception cref="DomainException">There is only the original, or it is locked.</exception>
    public void RemoveLatestRevision(string proposalNumber)
    {
        if (LatestRevision == PriceComparisonRevision.Original || ClosedAs is not null)
        {
            throw new DomainException("price_comparison.revision_stays", "Only a revision of a comparison that is not locked can be removed.");
        }

        var before = Status;
        LatestRevision--;
        Status = PriceComparisonStatus.Completed;
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Removed {SupplierQuotationRevision.NameOf(LatestRevision + 1)} of price comparison '{Number}' with the one of proposal '{proposalNumber}'",
            oldValues: new { status = before.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision + 1) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
    }

    /// <summary>The proposal ended, so this is what was decided, and it is locked.</summary>
    public void Close(ProposalOutcome outcome, string proposalNumber)
    {
        ClosedAs = outcome;
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Locked price comparison '{Number}': proposal '{proposalNumber}' {(outcome == ProposalOutcome.Finalised ? "is finalised" : "was not accepted")}",
            newValues: new { closedAs = outcome.ToString() });
    }

    /// <summary>The proposal was reopened.</summary>
    public void Unlock(string proposalNumber)
    {
        var before = ClosedAs;
        ClosedAs = null;
        Changes++;
        Raise(ActivityNames.Update, $"Unlocked price comparison '{Number}': proposal '{proposalNumber}' was reopened", oldValues: new { closedAs = before?.ToString() });
    }
}

/// <summary>The failures of a price comparison that are decided by where it stands, not by what was typed.</summary>
public static class PriceComparisonErrors
{
    public static Error AlreadyCompleted(string number) =>
        Error.Conflict("price_comparison.completed", $"Price comparison {number} is completed. Choose Change again before you change it.");

    public static Error NotCompleted(string number) =>
        Error.Conflict("price_comparison.not_completed", $"Price comparison {number} is not completed, so it can be changed as it is.");

    public static Error Closed(string number, ProposalOutcome outcome) => ProposalLocks.Closed("price_comparison.closed", "Price comparison", number, outcome);
}
