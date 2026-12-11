using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>An emirate as a dropdown needs it.</summary>
public sealed record EmirateOption(string Code, string Name);

/// <summary>The seven emirates, in the order they are usually listed.</summary>
public sealed record ListEmirateOptionsQuery : IQuery<IReadOnlyList<EmirateOption>>;

internal sealed class ListEmirateOptionsHandler(IAdministrationDb db) : IHandler<ListEmirateOptionsQuery, IReadOnlyList<EmirateOption>>
{
    public async Task<Result<IReadOnlyList<EmirateOption>>> HandleAsync(ListEmirateOptionsQuery query, CancellationToken cancellationToken) =>
        await db.Emirates.AsNoTracking()
            .OrderBy(emirate => emirate.Id)
            .Select(emirate => new EmirateOption(emirate.Code, emirate.Name))
            .ToListAsync(cancellationToken);
}
