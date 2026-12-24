using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>
/// Makes a company. Its code must not be one that a live company has, in any case. Saving it also queues, in the same transaction, the event that tells
/// Identity about it (see the DbContext) and gives the person who made it access to it there. A company is made with its current financial year and period
/// (<see cref="FirstFinancialYear"/>), in the same save, so it is never seen without them: the header has something to offer from the first day. It is also made with the five supplier categories a
/// company starts with (<see cref="SupplierCategory.Defaults"/>), in the same save: one of them, Manufacturer, is what makes a supplier a manufacturer (docs/adr/0063), so a company always has it. So it is
/// with the six kinds of charges of a cost sheet (<see cref="ChargeType.Defaults"/>).
/// </summary>
public sealed record CreateCompanyCommand : CompanyInput, ICommand<CompanyDetail>
{
    public CreateCompanyCommand(CompanyInput input)
        : base(input)
    {
    }
}

internal sealed class CreateCompanyHandler(IAdministrationDb db, ICallerSecurity caller, TimeProvider time) : IHandler<CreateCompanyCommand, CompanyDetail>
{
    public async Task<Result<CompanyDetail>> HandleAsync(CreateCompanyCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        var profile = command.ToProfile();
        var normalizedCode = OrgText.NormalizeCode(profile.Code);

        if (await db.Companies.AnyAsync(company => company.NormalizedCode == normalizedCode, cancellationToken))
        {
            return CompanyErrors.CodeTaken();
        }

        var company = Company.Create(profile, command.IsActive);
        db.Companies.Add(company); // it has its id now, which its first financial year names

        FirstFinancialYear.Add(db, company.Id, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), FinancialSupport.ChangeBy(snapshot, time));

        foreach (var (code, name, remarks) in SupplierCategory.Defaults)
        {
            db.SupplierCategories.Add(SupplierCategory.CreateForCompany(company.Id, code, name, remarks));
        }

        foreach (var (code, name, description) in ChargeType.Defaults)
        {
            db.ChargeTypes.Add(ChargeType.CreateForCompany(company.Id, code, name, description));
        }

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
