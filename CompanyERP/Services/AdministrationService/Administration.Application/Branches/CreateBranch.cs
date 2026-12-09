using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>
/// Makes a branch in the working company, and in no other: the company is the one the person is working in, stamped by the platform, never read from the
/// request. Its code must not be one that a live branch of the company has, in any case. Saving it also queues, in the same transaction, the event that
/// tells Identity about it.
/// </summary>
public sealed record CreateBranchCommand : BranchInput, ICommand<BranchDetail>
{
    public CreateBranchCommand(BranchInput input)
        : base(input)
    {
    }
}

internal sealed class CreateBranchHandler(IAdministrationDb db, IOrgContext org) : IHandler<CreateBranchCommand, BranchDetail>
{
    public async Task<Result<BranchDetail>> HandleAsync(CreateBranchCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return BranchErrors.CompanyRequired;
        }

        // The person's snapshot says the company is usable, but Identity's copy may be a moment behind: the company's own row has the last word.
        if (!await db.Companies.AnyAsync(company => company.Id == companyId && company.IsActive, cancellationToken))
        {
            return BranchErrors.CompanyUnavailable;
        }

        var profile = command.ToProfile();
        var normalizedCode = OrgText.NormalizeCode(profile.Code);

        if (await db.Branches.AnyAsync(branch => branch.CompanyId == companyId && branch.NormalizedCode == normalizedCode, cancellationToken))
        {
            return BranchErrors.CodeTaken();
        }

        var branch = Branch.Create(profile, command.IsActive);
        db.Branches.Add(branch);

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
