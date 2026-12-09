using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>
/// Deletes a branch of the working company, which is a soft delete: the row stays, hidden, and can be restored. A branch may always be deleted.
/// Deleting what is already deleted is not an error.
/// If somebody saves the branch at the same moment it starts over from what is then there. Not an <see cref="ICommand{TResponse}"/>: each attempt is one save,
/// which is atomic by itself.
/// </summary>
public sealed record DeleteBranchCommand(long Id) : IRequest<Unit>;

internal sealed class DeleteBranchHandler(IAdministrationDb db, ICallerSecurity caller, IOrgContext org) : IHandler<DeleteBranchCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteBranchCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return BranchErrors.CompanyRequired;
        }

        return await Attempts.OfAsync(db, () => DeleteAsync(snapshot, companyId, command, cancellationToken));
    }

    private async Task<Result<Unit>> DeleteAsync(SecuritySnapshot snapshot, long companyId, DeleteBranchCommand command, CancellationToken cancellationToken)
    {
        var branch = await db.BranchesIncludingDeleted()
            .Where(candidate => candidate.CompanyId == companyId && candidate.Id == command.Id)
            .VisibleTo(snapshot, companyId)
            .FirstOrDefaultAsync(cancellationToken);
        if (branch is null)
        {
            return BranchErrors.NotFound;
        }

        if (!branch.IsDeleted)
        {
            db.Branches.Remove(branch);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Unit.Value;
    }
}
