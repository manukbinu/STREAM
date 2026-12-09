using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>
/// Switches a branch of the working company on or off. It needs no version: it states the end it wants, so asking for what already is changes nothing
/// (no entry in the activity log, no event).
/// If somebody saves the branch at the same moment it starts over from what is then there. Not an <see cref="ICommand{TResponse}"/>: each attempt is one save,
/// which is atomic by itself.
/// </summary>
public sealed record SetBranchActiveCommand(long Id, bool Active) : IRequest<BranchDetail>;

internal sealed class SetBranchActiveHandler(IAdministrationDb db, ICallerSecurity caller, IOrgContext org) : IHandler<SetBranchActiveCommand, BranchDetail>
{
    public async Task<Result<BranchDetail>> HandleAsync(SetBranchActiveCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return BranchErrors.CompanyRequired;
        }

        return await Attempts.OfAsync(db, () => SetAsync(snapshot, companyId, command, cancellationToken));
    }

    private async Task<Result<BranchDetail>> SetAsync(SecuritySnapshot snapshot, long companyId, SetBranchActiveCommand command, CancellationToken cancellationToken)
    {
        var branch = await db.Branches
            .Where(candidate => candidate.CompanyId == companyId && candidate.Id == command.Id)
            .VisibleTo(snapshot, companyId)
            .FirstOrDefaultAsync(cancellationToken);
        if (branch is null)
        {
            return BranchErrors.NotFound;
        }

        _ = command.Active ? branch.Activate() : branch.Deactivate();
        await db.SaveChangesAsync(cancellationToken);

        return BranchMapping.DetailOf(db, branch);
    }
}
