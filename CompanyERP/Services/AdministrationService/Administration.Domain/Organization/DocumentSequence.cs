using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Organization;

/// <summary>The kinds of document a company numbers itself, as the sequence keeps them.</summary>
public static class DocumentKinds
{
    /// <summary>A request for quotation that a customer sent the company (<c>RFQ-26-00001</c>).</summary>
    public const string Rfq = "rfq";

    /// <summary>What a supplier quotes for an RFQ (<c>SQ-26-00001</c>).</summary>
    public const string SupplierQuotation = "supplier_quotation";

    /// <summary>The suppliers' prices for an RFQ side by side (<c>PC-26-00001</c>).</summary>
    public const string PriceComparison = "price_comparison";

    /// <summary>What the customer is asked for the items of an RFQ, with charges and profit (<c>CS-26-00001</c>).</summary>
    public const string CostSheet = "cost_sheet";

    /// <summary>What the customer of an RFQ is offered (<c>PRP-26-00001</c>).</summary>
    public const string Proposal = "proposal";

    public const int MaxKind = 20;
}

/// <summary>
/// The running number of one kind of document in one company and one calendar year. The company, not the branch, numbers its documents, so a number is never given twice
/// in the company, and a new year starts again at 1. A number is taken inside the transaction that saves the document, under a lock of its own (see
/// <c>IAdministrationDb.LockDocumentNumberAsync</c>), so two documents saved at the same moment get two numbers and a document that is not saved leaves no gap. It never goes back,
/// so a number a deleted document had is never given to another.
/// <para>
/// It says nothing a person needs to read in the activity log: every number it gives is in the document that carries it.
/// </para>
/// </summary>
[NotAudited]
public sealed class DocumentSequence : CompanyEntity
{
    private DocumentSequence()
    {
    }

    /// <summary>One of <see cref="DocumentKinds"/>.</summary>
    public string Kind { get; private set; } = string.Empty;

    public int Year { get; private set; }

    /// <summary>The last number given; 0 before the first.</summary>
    public int LastNumber { get; private set; }

    /// <summary>A sequence that has given no number yet. Its company is not named here: the platform stamps it with the working company when the row is saved.</summary>
    public static DocumentSequence Start(string kind, int year) => new() { Kind = kind, Year = year };

    /// <summary>Gives the next number.</summary>
    public int TakeNext() => ++LastNumber;
}

/// <summary>How the numbers of the documents are written, in one place, so the one that gives a number and the one that reads it back cannot disagree.</summary>
public static class DocumentNumbers
{
    /// <summary>The widest a number of an RFQ can be written: <c>RFQ-26-</c> and the digits of the largest number.</summary>
    public const int MaxRfqNumberLength = 20;

    /// <summary>The widest a number of a supplier's quotation can be written.</summary>
    public const int MaxSupplierQuotationNumberLength = 20;

    /// <summary>The widest a number of a price comparison can be written.</summary>
    public const int MaxPriceComparisonNumberLength = 20;

    /// <summary>The widest a number of a cost sheet can be written.</summary>
    public const int MaxCostSheetNumberLength = 20;

    /// <summary>The widest a number of a proposal can be written.</summary>
    public const int MaxProposalNumberLength = 20;

    /// <summary>The number of an RFQ: the prefix, the last two digits of the year, and the running number to at least five digits (<c>RFQ-26-00001</c>).</summary>
    public static string Rfq(int year, int number) => Of("RFQ", year, number);

    /// <summary>The number of a supplier's quotation, written the same way (<c>SQ-26-00001</c>).</summary>
    public static string SupplierQuotation(int year, int number) => Of("SQ", year, number);

    /// <summary>The number of a price comparison, written the same way (<c>PC-26-00001</c>).</summary>
    public static string PriceComparison(int year, int number) => Of("PC", year, number);

    /// <summary>The number of a cost sheet, written the same way (<c>CS-26-00001</c>).</summary>
    public static string CostSheet(int year, int number) => Of("CS", year, number);

    /// <summary>
    /// The number of a proposal, written the same way (<c>PRP-26-00001</c>). It is the only one of these a customer reads, and a customer's mail is found by it (<c>MailReferences.FindProposalNumbers</c>).
    /// </summary>
    public static string Proposal(int year, int number) => Of("PRP", year, number);

    private static string Of(string prefix, int year, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 2000);
        return $"{prefix}-{year % 100:D2}-{number:D5}";
    }
}
