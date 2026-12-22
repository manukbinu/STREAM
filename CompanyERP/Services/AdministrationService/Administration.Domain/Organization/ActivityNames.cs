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
}
