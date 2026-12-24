using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where a proposal stands. It speaks of the latest version: while a revision is being prepared, the proposal is a draft again.</summary>
public enum ProposalStatus
{
    /// <summary>Being prepared. Its prices are what the approved cost sheet says now, and everything else can be changed.</summary>
    Draft = 0,

    /// <summary>The customer has it. What it says stays, and only a revision changes anything.</summary>
    Sent = 1,

    /// <summary>The customer accepted it. It is locked, and so are the price comparison and the cost sheet it was made from.</summary>
    Finalised = 2,

    /// <summary>The customer did not accept it. It is locked the same way.</summary>
    NotAccepted = 3,
}

/// <summary>How the work on an RFQ ended. The price comparison and the cost sheet keep it too: with it they are locked.</summary>
public enum ProposalOutcome
{
    Finalised = 0,
    NotAccepted = 1,
}

/// <summary>
/// What the customer is offered for one RFQ: the prices of its approved cost sheet, unchanged, with how long they hold and on which terms (docs/adr/0071). At most one for an RFQ, in versions; the versions of
/// the price comparison, the cost sheet and the proposal go together and have the same numbers. While a version is a draft its prices are read from the cost sheet whenever it is looked at. Sending it writes
/// everything down, and from then on it stays.
/// <para>
/// It is made in the RFQ's branch and stays that branch's, and like the RFQ it posts nothing and belongs to no financial period. It knows nothing of a supplier, a cost, a charge or a profit: whoever may read
/// proposals reads what the customer reads. Its versions, items, terms, mails and files are rows of their own that name it; what changes in them is written in the log as a change of the proposal. The log
/// holds no price, no text of a mail, no address, no file name and none of the words in which somebody explains a decision.
/// </para>
/// </summary>
[ActivityScope("Operations", "Activity")]
public sealed class Proposal : BranchEntity, IHasAuditLabel
{
    public const int MaxName = 200;

    /// <summary>The longest reason, for not being accepted as for being reopened.</summary>
    public const int MaxReason = 500;

    public const int MaxCustomerOrderNumber = 100;

    private Proposal()
    {
    }

    /// <summary>The company's own number for it (<c>PRP-26-00001</c>), given when it is made. Unique in the company, and what the customer knows it by.</summary>
    public string Number { get; private set; } = string.Empty;

    public long RfqId { get; private set; }

    /// <summary>The cost sheet its prices are from.</summary>
    public long CostSheetId { get; private set; }

    /// <summary>Where it stands. Changed only by the methods below, which record it.</summary>
    [RecordedByActivity]
    public ProposalStatus Status { get; private set; } = ProposalStatus.Draft;

    /// <summary>The number of the latest version: 0 for the original, then 1, 2 and so on.</summary>
    [OperationalData]
    public int LatestRevision { get; private set; }

    /// <summary>When a version of it last went to the customer; null while none has. One that was ever sent is never deleted.</summary>
    [OperationalData]
    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>When the customer last wrote about it, by the mailbox's clock; null while no reply has been filed.</summary>
    [OperationalData]
    public DateTimeOffset? RepliedAt { get; private set; }

    /// <summary>The number of the customer's order, if it was given when the proposal was finalised.</summary>
    [OperationalData]
    public string? CustomerOrderNumber { get; private set; }

    [OperationalData]
    public DateOnly? CustomerOrderDate { get; private set; }

    /// <summary>Why it was not accepted; null unless it was not.</summary>
    [OperationalData]
    public string? NotAcceptedReason { get; private set; }

    /// <summary>Why it was last reopened, after it had been finalised or not accepted.</summary>
    [OperationalData]
    public string? ReopenReason { get; private set; }

    /// <summary>When it was last finalised, not accepted or reopened, and by whom.</summary>
    [OperationalData]
    public DateTimeOffset? DecidedAt { get; private set; }

    [OperationalData]
    public long? DecidedBy { get; private set; }

    [OperationalData]
    public string? DecidedByName { get; private set; }

    /// <summary>The person who made it, by name, as they were called then.</summary>
    [OperationalData]
    public string CreatedByName { get; private set; } = string.Empty;

    /// <summary>Goes up when only the rows that belong to it change, so that its version moves with them.</summary>
    [OperationalData]
    public int Changes { get; private set; }

    /// <summary>Whether the work on it has ended: nothing about it can be changed until somebody with the right to it reopens it.</summary>
    public bool IsClosed => Status is ProposalStatus.Finalised or ProposalStatus.NotAccepted;

    public string AuditLabel => Number;

    /// <summary>A new one, a draft. Its company and branch are not named here: the platform stamps them from the working context when it is saved.</summary>
    /// <exception cref="DomainException">It has no number.</exception>
    public static Proposal Create(string number, CostSheet sheet, StatusChange by)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (string.IsNullOrWhiteSpace(number) || number.Length > DocumentNumbers.MaxProposalNumberLength)
        {
            throw new DomainException("proposal.invalid_number", "A proposal needs a number.");
        }

        return new Proposal { Number = number, RfqId = sheet.RfqId, CostSheetId = sheet.Id, LatestRevision = sheet.LatestRevision, CreatedByName = Cut(by.ByName) };
    }

    /// <summary>What a person changed was saved. The log says what kind of thing it was and for which items; nothing else.</summary>
    /// <param name="changed">What was changed, in words: "the validity", "the wording of items 2 and 3".</param>
    public void RecordSaved(IReadOnlyList<string> changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Changed {(changed.Count == 1 ? changed[0] : $"{string.Join(", ", changed.Take(changed.Count - 1))} and {changed[^1]}")} in proposal '{Number}'",
            newValues: new { changed });
    }

    /// <summary>Says in the log what changed among the rows that belong to it, and moves its version.</summary>
    public void RecordRelatedChange(string description, object? oldValues = null, object? newValues = null)
    {
        Changes++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }

    /// <summary>A version is about to be sent. Nothing is said in the log yet; only its version moves, so that whoever changes it at the same moment starts over.</summary>
    public void RecordSending() => Changes++;

    // ---- Its way to the customer and back --------------------------------------------------------------------------------------

    /// <summary>The latest version went to the customer: by mail, or some other way that a person says.</summary>
    public void RecordSent(string rfqNumber, StatusChange by, bool byMail)
    {
        var before = Status;

        // Somebody may have said how it ended while a mail that had come back was on its way again: that stays.
        if (Status == ProposalStatus.Draft)
        {
            Status = ProposalStatus.Sent;
        }

        SentAt = by.At;
        Changes++;
        Raise(
            ActivityNames.SendProposal,
            byMail
                ? $"Sent proposal '{Number}' ({SupplierQuotationRevision.NameOf(LatestRevision)}) of RFQ '{rfqNumber}' to the customer"
                : $"Marked proposal '{Number}' ({SupplierQuotationRevision.NameOf(LatestRevision)}) of RFQ '{rfqNumber}' as sent to the customer another way",
            oldValues: new { status = before.ToString() },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision), byMail },
            details: new { rfq = rfqNumber });
    }

    /// <summary>The customer wrote about it. That is kept and told; what it means for the proposal, a person says.</summary>
    public void RecordReply(DateTimeOffset at, string rfqNumber, int revision)
    {
        if (RepliedAt is null || at > RepliedAt)
        {
            RepliedAt = at;
        }

        Changes++;
        Raise(
            ActivityNames.ReceiveProposalReply,
            $"Received a reply of the customer to proposal '{Number}' ({SupplierQuotationRevision.NameOf(revision)})",
            newValues: new { version = SupplierQuotationRevision.NameOf(revision) },
            details: new { rfq = rfqNumber });
    }

    // ---- The next round, and the end -------------------------------------------------------------------------------------------

    /// <summary>The customer asked for something else: a new version, the latest from now on, and a draft. The comparison and the cost sheet get one of the same number.</summary>
    public Result AddRevision()
    {
        if (Status == ProposalStatus.Draft)
        {
            return Result.Failure(ProposalErrors.NotSentYet(Number, LatestRevision));
        }

        if (IsClosed)
        {
            return Result.Failure(ProposalErrors.Closed(Number, Status));
        }

        if (LatestRevision >= SupplierQuotationRevision.MaxRevisions)
        {
            return Result.Failure(ProposalErrors.TooManyRevisions(Number));
        }

        LatestRevision++;
        Status = ProposalStatus.Draft;
        Changes++;
        Raise(
            ActivityNames.ReviseProposal,
            $"Started {SupplierQuotationRevision.NameOf(LatestRevision)} of proposal '{Number}'",
            oldValues: new { status = nameof(ProposalStatus.Sent), version = SupplierQuotationRevision.NameOf(LatestRevision - 1) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    /// <summary>The latest version, which never went to the customer, is taken away. The one before it is the latest again, and that one was sent.</summary>
    public Result RemoveLatestRevision()
    {
        if (Status != ProposalStatus.Draft || LatestRevision == SupplierQuotationRevision.Original)
        {
            return Result.Failure(ProposalErrors.RevisionStays);
        }

        LatestRevision--;
        Status = ProposalStatus.Sent;
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Removed {SupplierQuotationRevision.NameOf(LatestRevision + 1)} of proposal '{Number}', which had not been sent",
            oldValues: new { status = nameof(ProposalStatus.Draft), version = SupplierQuotationRevision.NameOf(LatestRevision + 1) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    /// <summary>The customer accepted the version it was sent last. Its order may be named.</summary>
    public Result Finalise(string? customerOrderNumber, DateOnly? customerOrderDate, StatusChange by)
    {
        if (CannotEnd() is { } why)
        {
            return Result.Failure(why);
        }

        CustomerOrderNumber = OrgText.Clean(customerOrderNumber);
        CustomerOrderDate = customerOrderDate;
        Decide(ProposalStatus.Finalised, by);
        Raise(
            ActivityNames.FinaliseProposal,
            $"Finalised proposal '{Number}' ({SupplierQuotationRevision.NameOf(LatestRevision)})",
            oldValues: new { status = nameof(ProposalStatus.Sent) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision), withOrder = CustomerOrderNumber is not null || CustomerOrderDate is not null });
        return Result.Success();
    }

    /// <summary>The customer did not accept it, for a reason that is kept.</summary>
    public Result NotAccept(string? reason, StatusChange by)
    {
        if (CannotEnd() is { } problem)
        {
            return Result.Failure(problem);
        }

        if (Reason(reason) is not { } why)
        {
            return Result.Failure(ProposalErrors.ReasonRequired("Say why the proposal was not accepted"));
        }

        NotAcceptedReason = why;
        Decide(ProposalStatus.NotAccepted, by);
        Raise(
            ActivityNames.NotAcceptProposal,
            $"Marked proposal '{Number}' ({SupplierQuotationRevision.NameOf(LatestRevision)}) as not accepted, with a reason",
            oldValues: new { status = nameof(ProposalStatus.Sent) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    /// <summary>It was ended too soon. It is with the customer again, and the work goes on with the next revision.</summary>
    public Result Reopen(string? reason, StatusChange by)
    {
        if (!IsClosed)
        {
            return Result.Failure(ProposalErrors.NotClosed(Number));
        }

        if (Reason(reason) is not { } why)
        {
            return Result.Failure(ProposalErrors.ReasonRequired("Say why the proposal is reopened"));
        }

        var before = Status;
        ReopenReason = why;
        CustomerOrderNumber = null;
        CustomerOrderDate = null;
        NotAcceptedReason = null;
        Decide(ProposalStatus.Sent, by);
        Raise(
            ActivityNames.ReopenProposal,
            $"Reopened proposal '{Number}', with a reason",
            oldValues: new { status = before.ToString() },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    /// <summary>Whether it may be deleted: only while no version of it ever went to the customer.</summary>
    public Result CanBeDeleted() => Status == ProposalStatus.Draft && SentAt is null ? Result.Success() : Result.Failure(ProposalErrors.WasSent(Number));

    private Error? CannotEnd() => Status switch
    {
        ProposalStatus.Sent => null,
        ProposalStatus.Draft => ProposalErrors.NotSentYet(Number, LatestRevision),
        _ => ProposalErrors.Closed(Number, Status),
    };

    private void Decide(ProposalStatus to, StatusChange by)
    {
        Status = to;
        DecidedAt = by.At;
        DecidedBy = by.By;
        DecidedByName = Cut(by.ByName);
        Changes++;
    }

    /// <summary>The words of a reason, tidied; null when there are none, or too many.</summary>
    private static string? Reason(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? null : reason.ReplaceLineEndings("\n").Trim() is { Length: <= MaxReason } why ? why : null;

    private static string Cut(string? name)
    {
        var clean = OrgText.CleanRequired(name);
        return clean.Length <= MaxName ? clean : clean[..MaxName];
    }
}

/// <summary>The failures of a proposal that are decided by where it stands, not by what was typed.</summary>
public static class ProposalErrors
{
    public static readonly Error RevisionStays = Error.Conflict(
        "proposal.revision_stays",
        "Only a revision that has not been sent to the customer can be removed.");

    /// <summary>It is with the customer, or on its way there: what it says stays as it was sent.</summary>
    public static Error NotChangeable(string number) =>
        Error.Conflict("proposal.not_changeable", $"Proposal {number} has gone to the customer, so it stays as it was sent. Start a new revision to change it.");

    public static Error Closed(string number, ProposalStatus status) =>
        Error.Conflict("proposal.closed", $"Proposal {number} is {Describe(status)}, so nothing about it can be changed. Somebody with the right to reopen proposals can open it again.");

    public static Error NotClosed(string number) =>
        Error.Conflict("proposal.not_closed", $"Proposal {number} is neither finalised nor marked as not accepted, so there is nothing to reopen.");

    public static Error NotSentYet(string number, int revision) =>
        Error.Conflict(
            "proposal.not_sent",
            revision == SupplierQuotationRevision.Original
                ? $"Proposal {number} has not been sent to the customer yet."
                : $"{SupplierQuotationRevision.NameOf(revision)} of proposal {number} has not been sent yet. Send it first, or remove it.");

    public static Error WasSent(string number) =>
        Error.Conflict("proposal.was_sent", $"Proposal {number} has been sent to the customer, so it cannot be deleted. It can be marked as not accepted.");

    public static Error TooManyRevisions(string number) =>
        Error.Conflict("proposal.too_many_revisions", $"Proposal {number} already has {SupplierQuotationRevision.MaxRevisions} revisions, which is the most it can have.");

    public static Error ReasonRequired(string ask)
    {
        var message = $"{ask}, in at most {Proposal.MaxReason} characters.";
        return Error.Validation("proposal.reason_required", message, new Dictionary<string, string[]> { ["reason"] = [message] });
    }

    private static string Describe(ProposalStatus status) => status == ProposalStatus.Finalised ? "finalised" : "marked as not accepted";
}

/// <summary>What is said when somebody would change a price comparison or a cost sheet whose proposal has ended.</summary>
public static class ProposalLocks
{
    public static Error Closed(string code, string record, string number, ProposalOutcome outcome) =>
        Error.Conflict(code, $"{record} {number} is locked, because its proposal is {(outcome == ProposalOutcome.Finalised ? "finalised" : "marked as not accepted")}. Reopen the proposal first.");
}
