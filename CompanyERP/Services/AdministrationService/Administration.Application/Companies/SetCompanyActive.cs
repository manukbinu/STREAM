using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>
/// Switches a company on or off. It needs no version: it states the end it wants, so asking for what already is changes nothing (no entry in the activity
/// log, no event), and a person cannot lose a race against themselves. If somebody saves the company at the same moment it starts over from what is
/// then there. Not an <see cref="ICommand{TResponse}"/>: each attempt is one save, which is atomic by itself, and a conflict must not end a transaction the handler is in.
/// </summary>
public sealed record SetCompanyActiveCommand(long Id, bool Active) : IRequest<CompanyDetail>;

internal sealed class SetCompanyActiveHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<SetCompanyActiveCommand, CompanyDetail>
{
    public async Task<Result<CompanyDetail>> HandleAsync(SetCompanyActiveCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        return await Attempts.OfAsync(db, () => SetAsync(snapshot, command, cancellationToken));
    }

    private async Task<Result<CompanyDetail>> SetAsync(SecuritySnapshot snapshot, SetCompanyActiveCommand command, CancellationToken cancellationToken)
    {
        var company = await db.Companies.VisibleTo(snapshot).FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (company is null)
        {
            return CompanyErrors.NotFound;
        }

        _ = command.Active ? company.Activate() : company.Deactivate();
        await db.SaveChangesAsync(cancellationToken);

        return await CompanyMapping.DetailAsync(db, company, cancellationToken);
    }
}
