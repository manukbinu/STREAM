using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// Which Operations lists a company keeps branch-wise: on, each branch sees only what it added; off, every branch sees everything. One row
/// per company, and a company without one has everything off. The platform does not audit it row by row: a change is written by the handler
/// as one <c>ModifySettings</c> entry.
/// </summary>
[NotAudited]
public sealed class OperationsSettings : CompanyEntity
{
    private OperationsSettings()
    {
    }

    public bool CustomersBranchWise { get; private set; }

    public bool SuppliersBranchWise { get; private set; }

    public bool PaymentSchedulesBranchWise { get; private set; }

    public bool TermsBranchWise { get; private set; }

    public bool DocumentTypesBranchWise { get; private set; }

    /// <summary>
    /// The vendor numbers the import of an approved vendor list leaves out (the company's own number among them), as they were last used, separated by commas. The next import offers them again.
    /// </summary>
    public string? VendorsLeftOut { get; private set; }

    public static OperationsSettings Create() => new();

    public const int MaxVendorsLeftOut = 4000;

    /// <summary>Remembers the vendor numbers an import left out. Nothing (null) when there are none.</summary>
    public void LeaveVendorsOut(IEnumerable<string> numbers)
    {
        var text = string.Join(',', numbers.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        VendorsLeftOut = text.Length is 0 or > MaxVendorsLeftOut ? null : text;
    }

    public void Choose(bool customers, bool suppliers, bool paymentSchedules, bool terms, bool documentTypes)
    {
        CustomersBranchWise = customers;
        SuppliersBranchWise = suppliers;
        PaymentSchedulesBranchWise = paymentSchedules;
        TermsBranchWise = terms;
        DocumentTypesBranchWise = documentTypes;
    }
}
