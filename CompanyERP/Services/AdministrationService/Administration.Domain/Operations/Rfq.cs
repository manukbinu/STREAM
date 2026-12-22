using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// Where an RFQ stands. A new one is a Draft, which a person edits; the steps after it (waiting for approval, returned, approved, sent to the suppliers) are the next stages of
/// the work and are only named here, so that what is kept and what the lists show do not change when they are built.
/// </summary>
public enum RfqStatus
{
    /// <summary>Being written. Everything can be changed.</summary>
    Draft = 0,

    /// <summary>Handed to the people who approve RFQs, and waiting for one of them. It cannot be changed meanwhile.</summary>
    Submitted = 1,

    /// <summary>An approver sent it back with a reason. It can be changed again.</summary>
    Returned = 2,

    /// <summary>One of the approvers accepted it. It can now go to the suppliers.</summary>
    Approved = 3,

    /// <summary>At least one supplier has been sent its enquiry.</summary>
    Sent = 4,
}

/// <summary>What a person types about the head of an RFQ, as typed. The entity tidies it.</summary>
public sealed record RfqProfile(
    long CustomerId,
    string? CustomerRfqNumber = null,
    DateOnly? RfqDate = null,
    string? Title = null,
    string? BuyerName = null,
    string? BuyerEmail = null,
    string? Currency = null,
    string? Incoterm = null,
    string? IncotermPlace = null,
    string? ShipTo = null,
    string? Remarks = null,
    long? RfqTypeId = null);

/// <summary>
/// A request for quotation that a customer sent the company, and what the company makes of it: the items asked for (its lines), the customer's own documents (its files) and,
/// later, who approves it and which suppliers it goes to. It is made in a branch and stays that branch's; it posts nothing and belongs to no financial period, because an RFQ
/// outlives a month. Its number is the company's own (<see cref="DocumentNumbers.Rfq"/>); the number the customer gave it is only kept beside it.
/// <para>
/// While it is a Draft or Returned it can be changed and deleted; once it is waiting, approved or sent, it cannot, because other people have been asked to rely on what it says.
/// Its lines and files are rows of their own that name it; a change to them is written in the log as a change of the RFQ, and moves its version.
/// </para>
/// </summary>
[ActivityScope("Operations", "Activity")]
public sealed class Rfq : BranchEntity, IHasAuditLabel
{
    public const int MaxCustomerRfqNumber = 50;
    public const int MaxTitle = 200;
    public const int MaxBuyerName = 200;
    public const int MaxBuyerEmail = 254;
    public const int CurrencyLength = 3;
    public const int MaxIncoterm = 20;
    public const int MaxIncotermPlace = 100;
    public const int MaxShipTo = 500;
    public const int MaxRemarks = 2000;
    public const int MaxCreatedByName = 200;
    public const int MaxReturnReason = 500;
    public const int MaxEnquirySubject = 300;
    public const int MaxEnquiryBody = 10_000;

    private Rfq()
    {
    }

    /// <summary>The company's own number for the RFQ (<c>RFQ-26-00001</c>), given when it is made. Unique in the company, and the one the suppliers see.</summary>
    public string Number { get; private set; } = string.Empty;

    /// <summary>Where the RFQ stands. Changed only by the life-cycle methods, which record it.</summary>
    [RecordedByActivity]
    public RfqStatus Status { get; private set; } = RfqStatus.Draft;

    public long CustomerId { get; private set; }

    /// <summary>The number the customer gave the RFQ (6000158172). Not unique: a customer sends a revised RFQ under the same number.</summary>
    public string? CustomerRfqNumber { get; private set; }

    /// <summary>The date on the customer's RFQ.</summary>
    public DateOnly? RfqDate { get; private set; }

    public string? Title { get; private set; }

    /// <summary>The kind of RFQ it is, from the company's list of RFQ types; none for one that was never given a type.</summary>
    public long? RfqTypeId { get; private set; }

    /// <summary>The person at the customer who sent it.</summary>
    public string? BuyerName { get; private set; }

    public string? BuyerEmail { get; private set; }

    /// <summary>The currency the customer wants prices in, three letters (USD).</summary>
    public string? Currency { get; private set; }

    /// <summary>The delivery terms the customer asked for (DDU).</summary>
    public string? Incoterm { get; private set; }

    public string? IncotermPlace { get; private set; }

    public string? ShipTo { get; private set; }

    public string? Remarks { get; private set; }

    /// <summary>
    /// Who made the RFQ, by name, as they were called then. The person is another service's, so their name is kept here for the list to show: it is bookkeeping that the log of the
    /// creation already says.
    /// </summary>
    [OperationalData]
    public string CreatedByName { get; private set; } = string.Empty;

    /// <summary>Goes up when only the lines or files change, so that the row's version moves with them.</summary>
    [OperationalData]
    public int Revision { get; private set; }

    /// <summary>
    /// The role whose members approve this RFQ, kept when it is submitted: a change of the company's choice later affects the RFQs submitted after it, never the one that is waiting.
    /// </summary>
    public long? ApproverRoleId { get; private set; }

    /// <summary>The name of that role as it was then.</summary>
    public string? ApproverRoleName { get; private set; }

    /// <summary>Why the approver sent the RFQ back. Set by <see cref="Return"/>, cleared when it is submitted again.</summary>
    [RecordedByActivity]
    public string? ReturnReason { get; private set; }

    /// <summary>When the status last changed, and by whom: bookkeeping that the named activity already says, so it is not news of its own.</summary>
    [OperationalData]
    public DateTimeOffset? StatusChangedAt { get; private set; }

    [OperationalData]
    public long? StatusChangedBy { get; private set; }

    [OperationalData]
    public string? StatusChangedByName { get; private set; }

    /// <summary>
    /// The subject of the email that goes to every supplier. Null until a person has written or kept the one the company's default makes; it always contains the RFQ's number, which is how a
    /// supplier's reply is found again.
    /// </summary>
    public string? EnquirySubject { get; private set; }

    /// <summary>The message of the email that goes to every supplier, unless a supplier is given its own.</summary>
    public string? EnquiryBody { get; private set; }

    /// <summary>The day the suppliers are asked to reply by.</summary>
    public DateOnly? ReplyBy { get; private set; }

    public string AuditLabel => Number;

    /// <summary>Whether the RFQ can be changed: only while it is a Draft or has been returned.</summary>
    public bool IsChangeable => Status is RfqStatus.Draft or RfqStatus.Returned;

    /// <summary>A new RFQ, a Draft, with the number the company gave it. Its company and branch are not named here: the platform stamps them from the working context when it is saved.</summary>
    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static Rfq Create(string number, RfqProfile profile, string createdByName)
    {
        if (string.IsNullOrWhiteSpace(number) || number.Length > DocumentNumbers.MaxRfqNumberLength)
        {
            throw new DomainException("rfq.invalid_number", "An RFQ needs a number.");
        }

        var name = OrgText.CleanRequired(createdByName);
        var rfq = new Rfq
        {
            Number = number,
            CreatedByName = name.Length <= MaxCreatedByName ? name : name[..MaxCreatedByName],
        };
        rfq.Apply(profile);
        return rfq;
    }

    /// <summary>Replaces what the RFQ says about itself, while it can be changed.</summary>
    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public Result Update(RfqProfile profile)
    {
        if (!IsChangeable)
        {
            return Result.Failure(RfqErrors.NotChangeable(Number, Status));
        }

        Apply(profile);
        return Result.Success();
    }

    // ---- Where it stands -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Hands the RFQ to the people who approve RFQs: a Draft, or one that was returned, becomes Submitted, keeping the role that approves it. From now on it cannot be changed. The caller has
    /// judged that it is complete and that somebody is there to approve it.
    /// </summary>
    public Result Submit(long approverRoleId, string approverRoleName, StatusChange by)
    {
        if (!IsChangeable)
        {
            return Result.Failure(RfqErrors.NotChangeable(Number, Status));
        }

        var before = Status;
        var reason = ReturnReason;
        Status = RfqStatus.Submitted;
        ApproverRoleId = approverRoleId;
        ApproverRoleName = OrgText.CleanRequired(approverRoleName);
        ReturnReason = null;
        Stamp(by);

        Raise(
            ActivityNames.SubmitRfq,
            $"Submitted RFQ '{Number}' for approval",
            oldValues: new { status = before.ToString(), returnReason = reason },
            newValues: new { status = Status.ToString(), approverRole = ApproverRoleName });
        return Result.Success();
    }

    /// <summary>One of the approvers accepts it. Only an RFQ that is waiting can be approved.</summary>
    public Result Approve(StatusChange by)
    {
        if (Status != RfqStatus.Submitted)
        {
            return Result.Failure(RfqErrors.NotWaiting(Number, Status));
        }

        var before = Status;
        Status = RfqStatus.Approved;
        Stamp(by);

        Raise(
            ActivityNames.ApproveRfq,
            $"Approved RFQ '{Number}'",
            oldValues: new { status = before.ToString() },
            newValues: new { status = Status.ToString() });
        return Result.Success();
    }

    /// <summary>One of the approvers sends it back, saying why. Only an RFQ that is waiting can be returned.</summary>
    public Result Return(string? reason, StatusChange by)
    {
        if (Status != RfqStatus.Submitted)
        {
            return Result.Failure(RfqErrors.NotWaiting(Number, Status));
        }

        var why = OrgText.CleanRequired(reason);
        if (why.Length is 0 or > MaxReturnReason)
        {
            return Result.Failure(RfqErrors.ReasonRequired());
        }

        var before = Status;
        Status = RfqStatus.Returned;
        ReturnReason = why;
        Stamp(by);

        Raise(
            ActivityNames.ReturnRfq,
            $"Returned RFQ '{Number}'",
            oldValues: new { status = before.ToString() },
            newValues: new { status = Status.ToString(), returnReason = why },
            details: new { reason = why });
        return Result.Success();
    }

    // ---- The enquiries to the suppliers ----------------------------------------------------------------------------------------

    /// <summary>Whether the suppliers can be asked: the RFQ has been approved, and has not been sent back since.</summary>
    public bool IsOpenForEnquiries => Status is RfqStatus.Approved or RfqStatus.Sent;

    /// <summary>
    /// Writes what every supplier is told: the subject (which must hold the RFQ's number), the message and the day to reply by. Only while the RFQ is approved or sent; it is not part of what an
    /// approver approved, so it can be changed after, and again for suppliers that are sent later.
    /// </summary>
    public Result SetEnquiryMail(string? subject, string? body, DateOnly? replyBy)
    {
        if (!IsOpenForEnquiries)
        {
            return Result.Failure(RfqErrors.NotOpenForEnquiries(Number, Status));
        }

        var cleanSubject = OrgText.Clean(subject);
        if (cleanSubject is null || cleanSubject.Length > MaxEnquirySubject)
        {
            return Result.Failure(RfqErrors.EnquirySubjectInvalid($"Write a subject of at most {MaxEnquirySubject} characters."));
        }

        if (!cleanSubject.Contains(Number, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(RfqErrors.EnquirySubjectInvalid($"The subject must contain the RFQ number {Number}, so that the replies can be found."));
        }

        var cleanBody = string.IsNullOrWhiteSpace(body) ? null : body.ReplaceLineEndings("\n").Trim();
        if (cleanBody is null || cleanBody.Length > MaxEnquiryBody)
        {
            return Result.Failure(RfqErrors.EnquiryBodyInvalid($"Write the message, in at most {MaxEnquiryBody} characters."));
        }

        EnquirySubject = cleanSubject;
        EnquiryBody = cleanBody;
        ReplyBy = replyBy;
        return Result.Success();
    }

    /// <summary>
    /// An enquiry went to a supplier, which is named by its code only. The first one makes the RFQ Sent; later ones leave it so. Each is an entry of its own in the log, so what went to whom is
    /// there to read.
    /// </summary>
    public Result RecordEnquirySent(string supplierCode, StatusChange by)
    {
        if (!IsOpenForEnquiries)
        {
            return Result.Failure(RfqErrors.NotOpenForEnquiries(Number, Status));
        }

        var before = Status;
        Status = RfqStatus.Sent;
        if (before != RfqStatus.Sent)
        {
            Stamp(by);
        }

        Raise(
            ActivityNames.SendRfq,
            $"Sent the enquiry of RFQ '{Number}' to supplier '{supplierCode}'",
            oldValues: new { status = before.ToString() },
            newValues: new { status = Status.ToString(), supplier = supplierCode },
            details: new { supplier = supplierCode });
        return Result.Success();
    }

    /// <summary>Says in the log that an enquiry came back, and changes nothing on the RFQ: whoever has it open is not disturbed. The RFQ must be tracked by the save for the entry to be written.</summary>
    public void RecordEnquiryUndelivered(string supplierCode) =>
        Raise(
            ActivityNames.Update,
            $"The enquiry of RFQ '{Number}' to supplier '{supplierCode}' could not be delivered",
            oldValues: null,
            newValues: new { supplier = supplierCode, delivered = false });

    private void Stamp(StatusChange by)
    {
        StatusChangedAt = by.At;
        StatusChangedBy = by.By;
        StatusChangedByName = by.ByName;
    }

    /// <summary>Whether the RFQ may be deleted: only while it can be changed. Nobody is asked to rely on a Draft.</summary>
    public Result CanBeDeleted() => IsChangeable ? Result.Success() : Result.Failure(RfqErrors.NotChangeable(Number, Status));

    /// <summary>Says in the log what changed among the rows that belong to the RFQ, and moves its version.</summary>
    public void RecordRelatedChange(string description, object? oldValues, object? newValues)
    {
        Revision++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }

    /// <summary>
    /// Says in the log what changed in the RFQ's bid (its answers and documents, and the principal's part), and changes nothing on the RFQ: not its version, not its revision. The bid has versions of its
    /// own, so that saving it never makes the window that holds the RFQ, or the plan of its suppliers, out of date. The RFQ must be tracked by the save for the entry to be written.
    /// </summary>
    public void RecordBidChange(string description, object? oldValues, object? newValues) =>
        Raise(ActivityNames.Update, description, oldValues, newValues);

    private void Apply(RfqProfile profile)
    {
        if (profile.CustomerId <= 0)
        {
            throw new DomainException("rfq.invalid_customer", "An RFQ is from a customer.");
        }

        var currency = OrgText.Clean(profile.Currency)?.ToUpperInvariant();
        if (currency is not null && (currency.Length != CurrencyLength || !currency.All(char.IsAsciiLetter)))
        {
            throw new DomainException("rfq.invalid_currency", "A currency is three letters, such as USD.");
        }

        CustomerId = profile.CustomerId;
        CustomerRfqNumber = OrgText.Clean(profile.CustomerRfqNumber);
        RfqDate = profile.RfqDate;
        Title = OrgText.Clean(profile.Title);
        RfqTypeId = profile.RfqTypeId is > 0 ? profile.RfqTypeId : null;
        BuyerName = OrgText.Clean(profile.BuyerName);
        BuyerEmail = OrgText.Clean(profile.BuyerEmail);
        Currency = currency;
        Incoterm = OrgText.Clean(profile.Incoterm);
        IncotermPlace = OrgText.Clean(profile.IncotermPlace);
        ShipTo = OrgText.Clean(profile.ShipTo);
        Remarks = OrgText.Clean(profile.Remarks);
    }
}

/// <summary>The failures of an RFQ that are decided by what it is, not by what was typed.</summary>
public static class RfqErrors
{
    /// <summary>The RFQ is not in a state in which it can be changed or deleted.</summary>
    public static Error NotChangeable(string number, RfqStatus status) =>
        Error.Conflict(
            "rfq.not_changeable",
            $"RFQ {number} is {Describe(status)}, so it cannot be changed or deleted.");

    /// <summary>The RFQ is not waiting for approval, so it cannot be approved or returned (somebody else may just have done it).</summary>
    public static Error NotWaiting(string number, RfqStatus status) =>
        Error.Conflict(
            "rfq.not_waiting_for_approval",
            $"RFQ {number} is not waiting for approval: it is {Describe(status)}.");

    /// <summary>The suppliers can be asked only of an approved RFQ.</summary>
    public static Error NotOpenForEnquiries(string number, RfqStatus status) =>
        Error.Conflict(
            "rfq.not_open_for_enquiries",
            status is RfqStatus.Draft or RfqStatus.Returned or RfqStatus.Submitted
                ? $"RFQ {number} has not been approved yet, so it cannot be sent to suppliers."
                : $"RFQ {number} cannot be sent to suppliers.");

    public static Error EnquirySubjectInvalid(string message) =>
        Error.Validation("rfq.enquiry_subject_invalid", message, new Dictionary<string, string[]> { ["subject"] = [message] });

    public static Error EnquiryBodyInvalid(string message) =>
        Error.Validation("rfq.enquiry_body_invalid", message, new Dictionary<string, string[]> { ["body"] = [message] });

    public static Error ReasonRequired() =>
        Error.Validation(
            "rfq.return_reason_required",
            $"Say why the RFQ is sent back, in at most {Rfq.MaxReturnReason} characters.",
            new Dictionary<string, string[]> { ["reason"] = [$"Say why the RFQ is sent back, in at most {Rfq.MaxReturnReason} characters."] });

    private static string Describe(RfqStatus status) => status switch
    {
        RfqStatus.Submitted => "waiting for approval",
        RfqStatus.Approved => "approved",
        RfqStatus.Sent => "sent to the suppliers",
        RfqStatus.Returned => "returned",
        _ => "a draft",
    };
}
