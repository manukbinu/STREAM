using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where a supplier's quotation stands.</summary>
public enum SupplierQuotationStatus
{
    /// <summary>Something came in that nobody has looked at yet: a reply by mail, or what a person put in.</summary>
    New = 0,

    /// <summary>Somebody looked at what came in, and said so.</summary>
    Checked = 1,

    /// <summary>The supplier was asked again (a revision), and nothing has come back for that yet.</summary>
    RevisionAsked = 2,

    /// <summary>It came by mail for the RFQ, and which supplier it is from could not be told. A person chooses.</summary>
    SupplierToChoose = 3,
}

/// <summary>How a quotation came to be in the list.</summary>
public enum SupplierQuotationSource
{
    /// <summary>The system made it, from a reply it read in the mailbox.</summary>
    Mail = 0,

    /// <summary>A person made it: put in by hand, or made to hold a revision for a supplier that had not answered yet.</summary>
    Person = 1,
}

/// <summary>
/// What one supplier quotes for one RFQ (docs/adr/0067): at most one for each supplier of an RFQ, in versions. The first version (<see cref="SupplierQuotationRevision.Original"/>) is the enquiry as it was
/// asked; each revision after it is what the supplier was asked next. Every version keeps what was asked and what was answered. The mails and files that came belong to a version too.
/// <para>
/// It is made in the RFQ's branch and stays that branch's, and like the RFQ it posts nothing and belongs to no financial period. It never changes the RFQ, which keeps what was approved. Its versions, lines,
/// mails and files are rows of their own that name it; what changes in them is written in the log as a change of the quotation. The log names the supplier by its ID, and holds no price, no text of a
/// mail and no file name: those are read by whoever holds the right to supplier quotations.
/// </para>
/// </summary>
[ActivityScope("Operations", "Activity")]
public sealed class SupplierQuotation : BranchEntity, IHasAuditLabel
{
    public const int MaxCreatedByName = 200;

    private SupplierQuotation()
    {
    }

    /// <summary>The company's own number for it (<c>SQ-26-00001</c>), given when it is made. Unique in the company.</summary>
    public string Number { get; private set; } = string.Empty;

    public long RfqId { get; private set; }

    /// <summary>The supplier it is from; null while that is still to be chosen.</summary>
    public long? SupplierId { get; private set; }

    /// <summary>Where it stands. Changed only by the methods below, which record it.</summary>
    [RecordedByActivity]
    public SupplierQuotationStatus Status { get; private set; } = SupplierQuotationStatus.New;

    public SupplierQuotationSource Source { get; private set; }

    /// <summary>The number of the latest version: 0 for the original, then 1, 2 and so on.</summary>
    [OperationalData]
    public int LatestRevision { get; private set; }

    /// <summary>When something last came from the supplier, by mail or put in by hand; null while nothing has.</summary>
    [OperationalData]
    public DateTimeOffset? ReceivedAt { get; private set; }

    /// <summary>The person who made it, by name, as they were called then; null when it was made from a mail.</summary>
    [OperationalData]
    public string? CreatedByName { get; private set; }

    /// <summary>When somebody last said they had looked at it, and who.</summary>
    [OperationalData]
    public DateTimeOffset? CheckedAt { get; private set; }

    [OperationalData]
    public long? CheckedBy { get; private set; }

    [OperationalData]
    public string? CheckedByName { get; private set; }

    /// <summary>Goes up when only the rows that belong to it change, so that its version moves with them.</summary>
    [OperationalData]
    public int Changes { get; private set; }

    public string AuditLabel => Number;

    /// <summary>One that a person puts in: what the supplier answered on the telephone, on paper, or to a mail that was not read.</summary>
    public static SupplierQuotation ByPerson(string number, Rfq rfq, long supplierId, StatusChange by) =>
        Make(number, rfq, supplierId, SupplierQuotationSource.Person, by.ByName, by.At, SupplierQuotationStatus.New);

    /// <summary>One that is made to hold a revision for a supplier that was asked and has not answered yet. Nothing has come in, so it has no day of receipt.</summary>
    public static SupplierQuotation ToAskAgain(string number, Rfq rfq, long supplierId, StatusChange by) =>
        Make(number, rfq, supplierId, SupplierQuotationSource.Person, by.ByName, null, SupplierQuotationStatus.RevisionAsked);

    /// <summary>One that the system makes from a reply it read. With no supplier, a person has to choose it.</summary>
    public static SupplierQuotation ByMail(string number, Rfq rfq, long? supplierId) =>
        Make(number, rfq, supplierId, SupplierQuotationSource.Mail, null, null, supplierId is null ? SupplierQuotationStatus.SupplierToChoose : SupplierQuotationStatus.New);

    private static SupplierQuotation Make(string number, Rfq rfq, long? supplierId, SupplierQuotationSource source, string? createdByName, DateTimeOffset? receivedAt, SupplierQuotationStatus status)
    {
        ArgumentNullException.ThrowIfNull(rfq);
        if (string.IsNullOrWhiteSpace(number) || number.Length > DocumentNumbers.MaxSupplierQuotationNumberLength)
        {
            throw new DomainException("supplier_quotation.invalid_number", "A supplier quotation needs a number.");
        }

        var name = OrgText.Clean(createdByName);
        return new SupplierQuotation
        {
            Number = number,
            RfqId = rfq.Id,
            SupplierId = supplierId,
            Source = source,
            CreatedByName = name is { Length: > MaxCreatedByName } ? name[..MaxCreatedByName] : name,
            ReceivedAt = receivedAt,
            Status = status,
        };
    }

    /// <summary>Something came from the supplier by mail: it is new again, whatever it was, unless the supplier still has to be chosen.</summary>
    /// <param name="supplierCode">The supplier's ID, for the log; null while it is not known.</param>
    public void RecordReply(DateTimeOffset at, string? supplierCode, string rfqNumber, int revision, bool pricesRead)
    {
        var before = Status;
        if (Status != SupplierQuotationStatus.SupplierToChoose)
        {
            Status = SupplierQuotationStatus.New;
        }

        if (ReceivedAt is null || at > ReceivedAt)
        {
            ReceivedAt = at;
        }

        Changes++;
        var from = supplierCode is null ? "a supplier that is still to be chosen" : $"supplier '{supplierCode}'";
        Raise(
            ActivityNames.ReceiveSupplierQuotation,
            $"Received a reply of {from} to RFQ '{rfqNumber}' ({SupplierQuotationRevision.NameOf(revision)}): supplier quotation '{Number}'",
            oldValues: new { status = before.ToString() },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(revision), pricesRead },
            details: new { rfq = rfqNumber, supplier = supplierCode });
    }

    /// <summary>
    /// Somebody looked at what came in. It is then Checked; or, when the supplier has been asked again and nothing has come back for that, it goes back to waiting for the supplier.
    /// </summary>
    public Result Check(StatusChange by, bool latestIsAnswered)
    {
        if (Status == SupplierQuotationStatus.SupplierToChoose)
        {
            return Result.Failure(SupplierQuotationErrors.SupplierNotChosen(Number));
        }

        if (Status != SupplierQuotationStatus.New)
        {
            return Result.Success();
        }

        Status = latestIsAnswered || LatestRevision == SupplierQuotationRevision.Original ? SupplierQuotationStatus.Checked : SupplierQuotationStatus.RevisionAsked;
        CheckedAt = by.At;
        CheckedBy = by.By;
        CheckedByName = by.ByName;
        Raise(
            ActivityNames.CheckSupplierQuotation,
            $"Marked supplier quotation '{Number}' as checked",
            oldValues: new { status = nameof(SupplierQuotationStatus.New) },
            newValues: new { status = Status.ToString() });
        return Result.Success();
    }

    /// <summary>A person says which supplier a quotation is from that came by mail and could not be told.</summary>
    public Result ChooseSupplier(long supplierId, string supplierCode)
    {
        if (Status != SupplierQuotationStatus.SupplierToChoose)
        {
            return Result.Failure(SupplierQuotationErrors.SupplierAlreadyChosen(Number));
        }

        SupplierId = supplierId;
        Status = SupplierQuotationStatus.New;
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Chose supplier '{supplierCode}' for supplier quotation '{Number}'",
            oldValues: new { status = nameof(SupplierQuotationStatus.SupplierToChoose) },
            newValues: new { status = Status.ToString(), supplier = supplierCode });
        return Result.Success();
    }

    /// <summary>The supplier is asked again: a new version, the latest from now on. Nothing has come back for it yet.</summary>
    public Result AddRevision(int number, string supplierCode, IReadOnlyList<string> changes)
    {
        if (Status == SupplierQuotationStatus.SupplierToChoose)
        {
            return Result.Failure(SupplierQuotationErrors.SupplierNotChosen(Number));
        }

        if (number != LatestRevision + 1)
        {
            throw new DomainException("supplier_quotation.revision_out_of_order", "The next revision is the one after the latest.");
        }

        var before = Status;
        LatestRevision = number;
        Status = SupplierQuotationStatus.RevisionAsked;
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Recorded {SupplierQuotationRevision.NameOf(number)} of supplier quotation '{Number}'",
            oldValues: new { status = before.ToString(), version = SupplierQuotationRevision.NameOf(number - 1) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(number), changes },
            details: new { supplier = supplierCode });
        return Result.Success();
    }

    /// <summary>
    /// The latest version, which was never sent and never answered, is taken away. The one before it is the latest again, and the quotation is what it was with it: new if something came that nobody has
    /// looked at, else waiting for the supplier if that version is a revision that has not been answered, else checked.
    /// </summary>
    public Result RemoveLatestRevision(int number, bool previousIsAnswered)
    {
        if (number == SupplierQuotationRevision.Original || number != LatestRevision)
        {
            return Result.Failure(SupplierQuotationErrors.RevisionStays);
        }

        var before = Status;
        LatestRevision = number - 1;
        var unread = CheckedAt is null || (ReceivedAt is { } came && CheckedAt < came);
        Status = LatestRevision > SupplierQuotationRevision.Original && !previousIsAnswered && (ReceivedAt is null || !unread) ? SupplierQuotationStatus.RevisionAsked
            : unread ? SupplierQuotationStatus.New
            : SupplierQuotationStatus.Checked;
        Changes++;
        Raise(
            ActivityNames.Update,
            $"Removed {SupplierQuotationRevision.NameOf(number)} of supplier quotation '{Number}', which had not been sent or answered",
            oldValues: new { status = before.ToString(), version = SupplierQuotationRevision.NameOf(number) },
            newValues: new { status = Status.ToString(), version = SupplierQuotationRevision.NameOf(LatestRevision) });
        return Result.Success();
    }

    /// <summary>A revision went to the supplier by mail, which is named by its ID.</summary>
    public void RecordRevisionSent(int number, string supplierCode, string rfqNumber)
    {
        Changes++;
        Raise(
            ActivityNames.SendSupplierRevision,
            $"Sent {SupplierQuotationRevision.NameOf(number)} of RFQ '{rfqNumber}' to supplier '{supplierCode}' (supplier quotation '{Number}')",
            newValues: new { version = SupplierQuotationRevision.NameOf(number), supplier = supplierCode },
            details: new { rfq = rfqNumber, supplier = supplierCode });
    }

    /// <summary>
    /// What a person put in about one version was saved. The log says what kind of thing changed and in which items, never a price or a file name. An answer to a revision that was waited for makes the
    /// quotation new, as a reply by mail does.
    /// </summary>
    public void RecordAnswers(string description, object? oldValues, object? newValues, bool answersTheLatest, DateTimeOffset at)
    {
        if (answersTheLatest && Status == SupplierQuotationStatus.RevisionAsked)
        {
            Status = SupplierQuotationStatus.New;
            ReceivedAt = at;
        }

        Changes++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }

    /// <summary>
    /// A price comparison was completed with its prices (docs/adr/0069). Nothing in it changes; only its version moves, so that somebody who changes or deletes it at the same moment does so before the comparison
    /// is completed or after it, never in between.
    /// </summary>
    public void RecordCompared() => Changes++;

    /// <summary>Says in the log what changed among the rows that belong to it, and moves its version.</summary>
    public void RecordRelatedChange(string description, object? oldValues = null, object? newValues = null)
    {
        Changes++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }
}

/// <summary>The failures of a supplier's quotation that are decided by what it is, not by what was typed.</summary>
public static class SupplierQuotationErrors
{
    public static readonly Error RevisionStays = Error.Conflict(
        "supplier_quotation.revision_stays",
        "Only the latest revision can be removed, and only while it has not been sent and nothing has come back for it.");

    public static Error SupplierNotChosen(string number) =>
        Error.Conflict("supplier_quotation.supplier_not_chosen", $"Choose the supplier of quotation {number} first.");

    public static Error SupplierAlreadyChosen(string number) =>
        Error.Conflict("supplier_quotation.supplier_already_chosen", $"The supplier of quotation {number} has already been chosen.");

    /// <summary>An earlier version that has prices is what the supplier once said: it stays as it is.</summary>
    public static Error VersionStays(int number) =>
        Error.Conflict(
            "supplier_quotation.version_stays",
            $"{SupplierQuotationRevision.NameOf(number)} already has prices, and there is a later version, so it stays as it is.");
}
