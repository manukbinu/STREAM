using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>A customer as a dropdown needs it.</summary>
public sealed record CustomerOption(long Id, string Code, string Name);

public sealed record ListCustomerOptionsQuery : IQuery<IReadOnlyList<CustomerOption>>;

/// <summary>The active customers the person may see, for whoever fills in a form that names a customer (the numbers a customer calls an item by).</summary>
internal sealed class ListCustomerOptionsHandler(BranchReach reach) : IHandler<ListCustomerOptionsQuery, IReadOnlyList<CustomerOption>>
{
    public async Task<Result<IReadOnlyList<CustomerOption>>> HandleAsync(ListCustomerOptionsQuery query, CancellationToken cancellationToken) =>
        await (await reach.VisibleAsync<Customer>(false, cancellationToken)).AsNoTracking()
            .Where(customer => customer.IsActive)
            .OrderBy(customer => customer.NormalizedCode)
            .Select(customer => new CustomerOption(customer.Id, customer.Code, customer.Name))
            .ToListAsync(cancellationToken);
}
