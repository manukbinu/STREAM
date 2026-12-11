using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>That a set of terms applies to a customer. Changes are logged as changes of the customer.</summary>
[NotAudited]
public sealed class CustomerTerm : CompanyEntity
{
    private CustomerTerm()
    {
    }

    public long CustomerId { get; private set; }

    public long TermsId { get; private set; }

    public static CustomerTerm Create(Customer customer, long termsId) => new() { CustomerId = customer.Id, CompanyId = customer.CompanyId, TermsId = termsId };
}
