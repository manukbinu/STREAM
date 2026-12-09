using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>
/// Saves the form of a company over it, if the caller may see it and the version is the one they read. Switching the company on or off through the form
/// is the same as <see cref="SetCompanyActiveCommand"/>: its own entry in the activity log, and nothing at all when the state is already what was asked.
/// </summary>
public sealed record UpdateCompanyCommand : CompanyInput, ICommand<CompanyDetail>
{
    public UpdateCompanyCommand(long id, uint? version, CompanyInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

internal sealed class UpdateCompanyHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<UpdateCompanyCommand, CompanyDetail>
{
    public async Task<Result<CompanyDetail>> HandleAsync(UpdateCompanyCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        var company = await db.Companies.VisibleTo(snapshot).FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (company is null)
        {
            return CompanyErrors.NotFound;
        }

        // The version they read must still be the one in the database. Said once here, so a save that would change nothing is judged the same as one that would,
        // and once to the database (the original value), which is what catches a change that lands between this look and the save.
        var version = command.Version!.Value;
        if (CompanyMapping.VersionOf(db, company) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.Entry(company).Property<uint>(CompanyMapping.VersionProperty).OriginalValue = version;

        var profile = command.ToProfile();
        var normalizedCode = OrgText.NormalizeCode(profile.Code);
        if (await db.Companies.AnyAsync(other => other.NormalizedCode == normalizedCode && other.Id != company.Id, cancellationToken))
        {
            return CompanyErrors.CodeTaken();
        }

        company.Update(profile);
        _ = command.IsActive ? company.Activate() : company.Deactivate();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return CompanyErrors.CodeTaken();
        }

        return await CompanyMapping.DetailAsync(db, company, cancellationToken);
    }
}
