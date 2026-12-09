using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>
/// Brings a deleted branch of the working company back, as it was (switched on or off). Refused if a live branch of the company now has its code, or if
/// the company itself is deleted or switched off. Restoring what is not deleted is not an error.
/// If somebody saves the branch at the same moment it starts over from what is then there. Not an <see cref="ICommand{TResponse}"/>: each attempt is one save,
/// which is atomic by itself.
/// </summary>
public sealed record RestoreBranchCommand(long Id) : IRequest<BranchDetail>;

internal sealed class RestoreBranchHandler(IAdministrationDb db, ICallerSecurity caller, IOrgContext org) : IHandler<RestoreBranchCommand, BranchDetail>
{
    public async Task<Result<BranchDetail>> HandleAsync(RestoreBranchCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return BranchErrors.CompanyRequired;
        }

        return await Attempts.OfAsync(db, () => RestoreAsync(snapshot, companyId, command, cancellationToken));
    }

    private async Task<Result<BranchDetail>> RestoreAsync(SecuritySnapshot snapshot, long companyId, RestoreBranchCommand command, CancellationToken cancellationToken)
    {
        var branch = await db.BranchesIncludingDeleted()
            .Where(candidate => candidate.CompanyId == companyId && candidate.Id == command.Id)
            .VisibleTo(snapshot, companyId)
            .FirstOrDefaultAsync(cancellationToken);
        if (branch is null)
        {
            return BranchErrors.NotFound;
        }

        if (branch.IsDeleted)
        {
            // Companies hides the deleted ones, so a hit is a live company.
            if (!await db.Companies.AnyAsync(company => company.Id == companyId && company.IsActive, cancellationToken))
            {
                return BranchErrors.CompanyUnavailable;
            }

            // Branches hides the deleted ones, so a hit is a live branch of this company: another one that has taken the code in the meantime.
            if (await db.Branches.AnyAsync(other => other.CompanyId == companyId && other.NormalizedCode == branch.NormalizedCode, cancellationToken))
            {
                return BranchErrors.CodeTaken();
            }

            var restored = branch.Restore();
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
                return BranchErrors.CodeTaken();
            }
        }

        return BranchMapping.DetailOf(db, branch);
    }
}
