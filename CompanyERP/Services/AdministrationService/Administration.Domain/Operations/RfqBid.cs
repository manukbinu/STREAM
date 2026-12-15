using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>3.1 of a customer's bid sheet: whether the company bids for a principal (as its agent) or for itself.</summary>
public enum BiddingAs
{
    Agent = 0,
    Direct = 1,
}

/// <summary>3.11.1 and 3.12.4.1: what kind of business the bidder, or its principal, is.</summary>
public enum IcvSupplierType
{
    ServiceProvider = 0,
    GoodsManufacturer = 1,
}

/// <summary>The answers to a question that asks the bidder to confirm something (3.11.7, 3.11.8): yes, partly, no.</summary>
public enum BidConfirmation
{
    Yes = 0,
    Partial = 1,
    No = 2,
}

/// <summary>3.12.4.2: how the principal bids.</summary>
public enum PrincipalStructure
{
    NotApplicable = 0,
    Consortium = 1,
    JointVenture = 2,
}

/// <summary>The words the answers of a bid go by on the wire (lower case, with underscores). A blank word is no answer (null); a word that is not one of them is not read.</summary>
public static class BidWords
{
    private static readonly (BiddingAs Value, string Word)[] BiddingAsWords = [(BiddingAs.Agent, "agent"), (BiddingAs.Direct, "direct")];

    private static readonly (IcvSupplierType Value, string Word)[] SupplierTypeWords =
        [(IcvSupplierType.ServiceProvider, "service_provider"), (IcvSupplierType.GoodsManufacturer, "goods_manufacturer")];

    private static readonly (BidConfirmation Value, string Word)[] ConfirmationWords =
        [(BidConfirmation.Yes, "yes"), (BidConfirmation.Partial, "partial"), (BidConfirmation.No, "no")];

    private static readonly (PrincipalStructure Value, string Word)[] StructureWords =
        [(PrincipalStructure.NotApplicable, "not_applicable"), (PrincipalStructure.Consortium, "consortium"), (PrincipalStructure.JointVenture, "joint_venture")];

    public static string? Word(BiddingAs? value) => WordOf(BiddingAsWords, value);

    public static string? Word(IcvSupplierType? value) => WordOf(SupplierTypeWords, value);

    public static string? Word(BidConfirmation? value) => WordOf(ConfirmationWords, value);

    public static string? Word(PrincipalStructure? value) => WordOf(StructureWords, value);

    public static bool TryParse(string? word, out BiddingAs? value) => TryRead(BiddingAsWords, word, out value);

    public static bool TryParse(string? word, out IcvSupplierType? value) => TryRead(SupplierTypeWords, word, out value);

    public static bool TryParse(string? word, out BidConfirmation? value) => TryRead(ConfirmationWords, word, out value);

    public static bool TryParse(string? word, out PrincipalStructure? value) => TryRead(StructureWords, word, out value);

    /// <summary>The answer a word stands for: none when it is blank or is not one of the words.</summary>
    public static BiddingAs? BiddingAsOf(string? word) => TryParse(word, out BiddingAs? value) ? value : null;

    public static IcvSupplierType? SupplierTypeOf(string? word) => TryParse(word, out IcvSupplierType? value) ? value : null;

    public static BidConfirmation? ConfirmationOf(string? word) => TryParse(word, out BidConfirmation? value) ? value : null;

    public static PrincipalStructure? StructureOf(string? word) => TryParse(word, out PrincipalStructure? value) ? value : null;

    private static string? WordOf<T>((T Value, string Word)[] pairs, T? value)
        where T : struct, Enum =>
        value is { } held ? pairs.First(pair => EqualityComparer<T>.Default.Equals(pair.Value, held)).Word : null;

    private static bool TryRead<T>((T Value, string Word)[] pairs, string? word, out T? value)
        where T : struct, Enum
    {
        var clean = word?.Trim().ToLowerInvariant();
        value = null;
        if (string.IsNullOrEmpty(clean))
        {
            return true;
        }

        foreach (var pair in pairs)
        {
            if (pair.Word == clean)
            {
                value = pair.Value;
                return true;
            }
        }

        return false;
    }
}

/// <summary>What a person types in the Technical details and Bidder ICV tabs, as typed. The entity tidies it. An answer that is left out is no answer.</summary>
public sealed record RfqBidAnswers(
    BiddingAs? BiddingAs = null,
    string? SpecialInstructions = null,
    bool? HasTechnicalDeviation = null,
    int? BidValidityDays = null,
    IcvSupplierType? BidderIcvType = null,
    decimal? BidderIcvScore = null,
    DateOnly? IcvCertificateExpiry = null,
    bool? IsLocalManufacturer = null,
    BidConfirmation? Prequalification = null,
    BidConfirmation? LocalSourcing = null);

/// <summary>
/// What the company answers a customer's bid sheet with, apart from the principal's part: the answers of the Technical details and Bidder ICV tabs (3.1 to 3.11 of an Ariba sheet), at most one row for
/// an RFQ. It is kept apart from the RFQ on purpose: the RFQ is locked once it is submitted, the bid is not (the principal's quotation only arrives after the enquiries went out), and saving it must never
/// move the RFQ's own version, which the Suppliers tab saves against. It has a version of its own (<see cref="Revision"/> makes the row change even when only a document of the bid did, so that its
/// version moves). Changes are logged as changes of the RFQ, through <see cref="Rfq.RecordBidChange"/>.
/// </summary>
[NotAudited]
public sealed class RfqBid : CompanyEntity
{
    public const int MaxSpecialInstructions = 2000;

    /// <summary>What a person is told when the text holds the one character a text column cannot keep.</summary>
    public const string NulMessage = "The special instructions cannot hold that character.";

    /// <summary>Whether a text holds the NUL character, which a PostgreSQL text column refuses: it is a refusal of the person's, never a failure of the save.</summary>
    public static bool HasNul(string? text) => text is not null && text.Contains('\0', StringComparison.Ordinal);
    public const int MinBidValidityDays = 1;
    public const int MaxBidValidityDays = 999;
    public const decimal MaxScore = 100m;

    private RfqBid()
    {
    }

    public long RfqId { get; private set; }

    /// <summary>3.1</summary>
    public BiddingAs? BiddingAs { get; private set; }

    /// <summary>3.2</summary>
    public string? SpecialInstructions { get; private set; }

    /// <summary>3.5</summary>
    public bool? HasTechnicalDeviation { get; private set; }

    /// <summary>3.6</summary>
    public int? BidValidityDays { get; private set; }

    /// <summary>3.11.1</summary>
    public IcvSupplierType? BidderIcvType { get; private set; }

    /// <summary>3.11.2, a percentage with at most two decimals.</summary>
    public decimal? BidderIcvScore { get; private set; }

    /// <summary>3.11.4</summary>
    public DateOnly? IcvCertificateExpiry { get; private set; }

    /// <summary>3.11.6: true when the company bids as a local manufacturer.</summary>
    public bool? IsLocalManufacturer { get; private set; }

    /// <summary>3.11.7</summary>
    public BidConfirmation? Prequalification { get; private set; }

    /// <summary>3.11.8</summary>
    public BidConfirmation? LocalSourcing { get; private set; }

    /// <summary>Goes up with every change to the bid, its documents included, so that the row's version moves with it.</summary>
    public int Revision { get; private set; }

    /// <summary>Whether a number is a score the column holds: from 0 to 100, with at most two decimals.</summary>
    public static bool IsScore(decimal value) => value is >= 0 and <= MaxScore && decimal.Round(value, 2) == value;

    public static RfqBid Create(Rfq rfq) => new() { RfqId = rfq.Id, CompanyId = rfq.CompanyId };

    /// <summary>The answers as they are kept.</summary>
    public RfqBidAnswers Answers() => new(
        BiddingAs,
        SpecialInstructions,
        HasTechnicalDeviation,
        BidValidityDays,
        BidderIcvType,
        BidderIcvScore,
        IcvCertificateExpiry,
        IsLocalManufacturer,
        Prequalification,
        LocalSourcing);

    /// <summary>Whether keeping these answers would change nothing.</summary>
    public bool Says(RfqBidAnswers answers) => Answers() == Tidy(answers);

    /// <summary>Replaces the answers.</summary>
    /// <exception cref="DomainException">An answer is not acceptable. The validators judge them first.</exception>
    public void Apply(RfqBidAnswers answers)
    {
        var tidy = Tidy(answers);
        if (tidy.SpecialInstructions is { Length: > MaxSpecialInstructions })
        {
            throw new DomainException("rfq_bid.invalid_special_instructions", $"The special instructions can have at most {MaxSpecialInstructions} characters.");
        }

        if (HasNul(tidy.SpecialInstructions))
        {
            throw new DomainException("rfq_bid.invalid_special_instructions", NulMessage);
        }

        if (tidy.BidValidityDays is { } days && (days < MinBidValidityDays || days > MaxBidValidityDays))
        {
            throw new DomainException("rfq_bid.invalid_bid_validity", $"The bid validity is a whole number of days from {MinBidValidityDays} to {MaxBidValidityDays}.");
        }

        if (tidy.BidderIcvScore is { } score && !IsScore(score))
        {
            throw new DomainException("rfq_bid.invalid_icv_score", "The ICV score is a percentage from 0 to 100, with at most two decimals.");
        }

        BiddingAs = tidy.BiddingAs;
        SpecialInstructions = tidy.SpecialInstructions;
        HasTechnicalDeviation = tidy.HasTechnicalDeviation;
        BidValidityDays = tidy.BidValidityDays;
        BidderIcvType = tidy.BidderIcvType;
        BidderIcvScore = tidy.BidderIcvScore;
        IcvCertificateExpiry = tidy.IcvCertificateExpiry;
        IsLocalManufacturer = tidy.IsLocalManufacturer;
        Prequalification = tidy.Prequalification;
        LocalSourcing = tidy.LocalSourcing;
    }

    /// <summary>Says that something about the bid changed, so that the row (and so its version) changes too.</summary>
    public void Touch() => Revision++;

    private static RfqBidAnswers Tidy(RfqBidAnswers answers) => answers with { SpecialInstructions = OrgText.Clean(answers.SpecialInstructions) };
}

/// <summary>What a person types about the principal's part of a bid, as typed (3.12.4.1 to 3.12.4.3).</summary>
public sealed record RfqPrincipalAnswers(IcvSupplierType? IcvType = null, PrincipalStructure? Structure = null, decimal? IcvScore = null);

/// <summary>
/// The principal's part of a bid: what kind of business the principal is, how it bids and its ICV percentage (3.12.4), at most one row for an RFQ. The principal's documents (3.12.1 to 3.12.3) are
/// <see cref="RfqBidDocument"/>s of the kind <see cref="RfqBidDocumentKind.Principal"/>. It has a version of its own, like <see cref="RfqBid"/>, and it is read and changed only by whoever holds the
/// right to the principal's documents: what a principal quoted says who the supplier is. Nothing here names the principal.
/// </summary>
[NotAudited]
public sealed class RfqPrincipal : CompanyEntity
{
    private RfqPrincipal()
    {
    }

    public long RfqId { get; private set; }

    /// <summary>3.12.4.1</summary>
    public IcvSupplierType? IcvType { get; private set; }

    /// <summary>3.12.4.2</summary>
    public PrincipalStructure? Structure { get; private set; }

    /// <summary>3.12.4.3, a percentage with at most two decimals.</summary>
    public decimal? IcvScore { get; private set; }

    /// <summary>Goes up with every change to the principal's part, its documents included, so that the row's version moves with it.</summary>
    public int Revision { get; private set; }

    public static RfqPrincipal Create(Rfq rfq) => new() { RfqId = rfq.Id, CompanyId = rfq.CompanyId };

    public RfqPrincipalAnswers Answers() => new(IcvType, Structure, IcvScore);

    public bool Says(RfqPrincipalAnswers answers) => Answers() == answers;

    /// <exception cref="DomainException">The score is not a percentage. The validators judge it first.</exception>
    public void Apply(RfqPrincipalAnswers answers)
    {
        if (answers.IcvScore is { } score && !RfqBid.IsScore(score))
        {
            throw new DomainException("rfq_principal.invalid_icv_score", "The ICV percentage is a number from 0 to 100, with at most two decimals.");
        }

        IcvType = answers.IcvType;
        Structure = answers.Structure;
        IcvScore = answers.IcvScore;
    }

    public void Touch() => Revision++;
}
