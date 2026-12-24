namespace CompanyERP.Administration.Domain.Organization;

/// <summary>
/// The names of the activities an entity of this service raises itself. The well-known list is <c>ActivityTypes</c> in Contracts, which a domain
/// project may not reference, so the strings are repeated here and a test requires them to be the same.
/// </summary>
public static class ActivityNames
{
    /// <summary>A company, branch, financial year or financial period, or a record of Operations, was switched on or off.</summary>
    public const string ChangeStatus = "ChangeStatus";

    /// <summary>Something that belongs to a record changed, such as a customer's contacts: the record says so itself.</summary>
    public const string Update = "Update";

    // The life cycle of a financial year and of a financial period: the entity raises the entry itself, in the same save as the change.
    public const string OpenFinancialYear = "OpenFinancialYear";
    public const string CloseFinancialYear = "CloseFinancialYear";
    public const string LockFinancialYear = "LockFinancialYear";
    public const string ReopenFinancialYear = "ReopenFinancialYear";
    public const string OpenFinancialPeriod = "OpenFinancialPeriod";
    public const string CloseFinancialPeriod = "CloseFinancialPeriod";
    public const string LockFinancialPeriod = "LockFinancialPeriod";
    public const string ReopenFinancialPeriod = "ReopenFinancialPeriod";

    // The life cycle of an RFQ after it is written.
    public const string SubmitRfq = "SubmitRfq";
    public const string ApproveRfq = "ApproveRfq";
    public const string ReturnRfq = "ReturnRfq";

    /// <summary>An enquiry of an approved RFQ was sent to one supplier (named by its code only).</summary>
    public const string SendRfq = "SendRfq";

    // What suppliers quote (docs/adr/0067). A supplier is named by its ID only, and no price, mail or file is.

    /// <summary>A supplier's reply to an RFQ was read in the mailbox and filed.</summary>
    public const string ReceiveSupplierQuotation = "ReceiveSupplierQuotation";

    /// <summary>Somebody said that they looked at a supplier's quotation.</summary>
    public const string CheckSupplierQuotation = "CheckSupplierQuotation";

    /// <summary>A revision of an RFQ was sent to one supplier.</summary>
    public const string SendSupplierRevision = "SendSupplierRevision";

    // From the suppliers' prices to the customer's answer (docs/adr/0069). No amount, rate or reason is said.

    /// <summary>Somebody said of every item of an RFQ which supplier is selected for it, and the prices were kept as they stood.</summary>
    public const string CompletePriceComparison = "CompletePriceComparison";

    /// <summary>A completed price comparison was taken back, to be changed.</summary>
    public const string ReopenPriceComparison = "ReopenPriceComparison";

    // The life cycle of a cost sheet after it is written (docs/adr/0070). No amount, percentage or reason is said.
    public const string SubmitCostSheet = "SubmitCostSheet";
    public const string ApproveCostSheet = "ApproveCostSheet";
    public const string ReturnCostSheet = "ReturnCostSheet";

    /// <summary>A submitted or approved cost sheet was taken back, to be changed.</summary>
    public const string ReopenCostSheet = "ReopenCostSheet";

    // A proposal on its way to the customer and back, and how it ended (docs/adr/0071). No price, address, mail or reason is said.

    /// <summary>A version of a proposal went to the customer, by mail or another way.</summary>
    public const string SendProposal = "SendProposal";

    /// <summary>The customer's reply to a proposal was read in the mailbox and filed.</summary>
    public const string ReceiveProposalReply = "ReceiveProposalReply";

    /// <summary>A new version of a proposal was started, with one of its price comparison and its cost sheet.</summary>
    public const string ReviseProposal = "ReviseProposal";

    public const string FinaliseProposal = "FinaliseProposal";

    public const string NotAcceptProposal = "NotAcceptProposal";

    /// <summary>A finalised or not accepted proposal was opened again.</summary>
    public const string ReopenProposal = "ReopenProposal";
}
