using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>
/// Deletes a company, which is a soft delete: the row stays, hidden, and can be restored. A company that still has branches that are not deleted cannot be
/// deleted. Deleting what is already deleted is not an error, and neither is somebody saving the company at the same moment: it starts over from what is then there.
/// Not an <see cref="ICommand{TResponse}"/>: each attempt is one save, which is atomic by itself.
/// </summary>
public sealed record DeleteCompanyCommand(long Id) : IRequest<Unit>;

internal sealed class DeleteCompanyHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<DeleteCompanyCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteCompanyCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        return await Attempts.OfAsync(db, () => DeleteAsync(snapshot, command, cancellationToken));
    }

    private async Task<Result<Unit>> DeleteAsync(SecuritySnapshot snapshot, DeleteCompanyCommand command, CancellationToken cancellationToken)
    {
        var company = await db.CompaniesIncludingDeleted().VisibleTo(snapshot).FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (company is null)
        {
            return CompanyErrors.NotFound;
        }

        if (company.IsDeleted)
        {
            return Unit.Value;
        }

        // The company's own branches, which are in another company's context as far as the request is concerned: counted by name, not by the working company.
        if (await db.BranchesOf(company.Id).AnyAsync(cancellationToken))
        {
            return CompanyErrors.HasBranches;
        }

        db.Companies.Remove(company);
        await db.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
