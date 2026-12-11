using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>That a set of terms applies to a supplier. Changes are logged as changes of the supplier.</summary>
[NotAudited]
public sealed class SupplierTerm : CompanyEntity
{
    private SupplierTerm()
    {
    }

    public long SupplierId { get; private set; }

    public long TermsId { get; private set; }

    public static SupplierTerm Create(Supplier supplier, long termsId) => new() { SupplierId = supplier.Id, CompanyId = supplier.CompanyId, TermsId = termsId };
}
