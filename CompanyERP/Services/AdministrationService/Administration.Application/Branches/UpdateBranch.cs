using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>
/// Saves the form of a branch over it, if it is a branch of the working company the caller may see and the version is the one they read. Switching the
/// branch on or off through the form is the same as <see cref="SetBranchActiveCommand"/>.
/// </summary>
public sealed record UpdateBranchCommand : BranchInput, ICommand<BranchDetail>
{
    public UpdateBranchCommand(long id, uint? version, BranchInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

internal sealed class UpdateBranchHandler(IAdministrationDb db, ICallerSecurity caller, IOrgContext org) : IHandler<UpdateBranchCommand, BranchDetail>
{
    public async Task<Result<BranchDetail>> HandleAsync(UpdateBranchCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return BranchErrors.CompanyRequired;
        }

        var branch = await db.Branches
            .Where(candidate => candidate.CompanyId == companyId && candidate.Id == command.Id)
            .VisibleTo(snapshot, companyId)
            .FirstOrDefaultAsync(cancellationToken);
        if (branch is null)
        {
            return BranchErrors.NotFound;
        }

        var version = command.Version!.Value;
        if (BranchMapping.VersionOf(db, branch) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.Entry(branch).Property<uint>(BranchMapping.VersionProperty).OriginalValue = version;

        var profile = command.ToProfile();
        var normalizedCode = OrgText.NormalizeCode(profile.Code);
        if (await db.Branches.AnyAsync(other => other.CompanyId == companyId && other.NormalizedCode == normalizedCode && other.Id != branch.Id, cancellationToken))
        {
            return BranchErrors.CodeTaken();
        }

        branch.Update(profile);
        _ = command.IsActive ? branch.Activate() : branch.Deactivate();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return BranchErrors.CodeTaken();
        }

        return BranchMapping.DetailOf(db, branch);
    }
}
