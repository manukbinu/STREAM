using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>
/// Makes a company. Its code must not be one that a live company has, in any case. Saving it also queues, in the same transaction, the event that tells
/// Identity about it (see the DbContext) and gives the person who made it access to it there.
/// </summary>
public sealed record CreateCompanyCommand : CompanyInput, ICommand<CompanyDetail>
{
    public CreateCompanyCommand(CompanyInput input)
        : base(input)
    {
    }
}

internal sealed class CreateCompanyHandler(IAdministrationDb db) : IHandler<CreateCompanyCommand, CompanyDetail>
{
    public async Task<Result<CompanyDetail>> HandleAsync(CreateCompanyCommand command, CancellationToken cancellationToken)
    {
        var profile = command.ToProfile();
        var normalizedCode = OrgText.NormalizeCode(profile.Code);

        if (await db.Companies.AnyAsync(company => company.NormalizedCode == normalizedCode, cancellationToken))
        {
            return CompanyErrors.CodeTaken();
        }

        var company = Company.Create(profile, command.IsActive);
        db.Companies.Add(company);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            // Somebody saved the same code between the look and the save: the index decided, and the answer is the same.
            return CompanyErrors.CodeTaken();
        }

        return CompanyMapping.DetailOf(company, CompanyMapping.VersionOf(db, company), branchCount: 0);
    }
}
