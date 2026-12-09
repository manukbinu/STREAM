using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>
/// Brings a deleted company back, as it was (switched on or off). Refused if a live company now has its code. Restoring what is not deleted is not an error, and
/// neither is somebody saving the company at the same moment: it starts over from what is then there. Not an <see cref="ICommand{TResponse}"/>: each attempt is one
/// save, which is atomic by itself.
/// </summary>
public sealed record RestoreCompanyCommand(long Id) : IRequest<CompanyDetail>;

internal sealed class RestoreCompanyHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<RestoreCompanyCommand, CompanyDetail>
{
    public async Task<Result<CompanyDetail>> HandleAsync(RestoreCompanyCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        return await Attempts.OfAsync(db, () => RestoreAsync(snapshot, command, cancellationToken));
    }

    private async Task<Result<CompanyDetail>> RestoreAsync(SecuritySnapshot snapshot, RestoreCompanyCommand command, CancellationToken cancellationToken)
    {
        var company = await db.CompaniesIncludingDeleted().VisibleTo(snapshot).FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (company is null)
        {
            return CompanyErrors.NotFound;
        }

        if (company.IsDeleted)
        {
            // Companies hides the deleted ones, so a hit is a live company: another one that has taken the code in the meantime.
            if (await db.Companies.AnyAsync(other => other.NormalizedCode == company.NormalizedCode, cancellationToken))
            {
                return CompanyErrors.CodeTaken();
            }

            var restored = company.Restore();
            if (restored.IsFailure)
            {
                return restored.Error;
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
            {
                return CompanyErrors.CodeTaken();
            }
        }

        return await CompanyMapping.DetailAsync(db, company, cancellationToken);
    }
}
