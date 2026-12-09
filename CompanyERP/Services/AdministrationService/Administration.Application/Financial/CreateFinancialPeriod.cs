using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Makes a financial period in a year of the working company, a Draft. It must lie inside its year, which must still be a Draft or Open (the periods of a closed or locked
/// year are complete and frozen), and it must not overlap another live period of the company; its code and its number must not be another live period's of the year.
/// Without a number it is the next one in its year. The year is locked while it is made, so it cannot be opened or closed beneath it.
/// </summary>
public sealed record CreateFinancialPeriodCommand : FinancialPeriodInput, ICommand<FinancialPeriodDetail>
{
    public CreateFinancialPeriodCommand(CreateFinancialPeriodInput input)
        : base(input)
    {
        FinancialYearId = input.FinancialYearId;
    }

    public long? FinancialYearId { get; }
}

internal sealed class CreateFinancialPeriodHandler(IAdministrationDb db, IOrgContext org) : IHandler<CreateFinancialPeriodCommand, FinancialPeriodDetail>
{
    public async Task<Result<FinancialPeriodDetail>> HandleAsync(CreateFinancialPeriodCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var yearId = command.FinancialYearId!.Value;
        if (!await db.LockFinancialYearAsync(companyId, yearId, exclusive: false, cancellationToken))
        {
            return FinancialYearErrors.NotFound;
        }

        var year = await db.FinancialYears.Where(candidate => candidate.CompanyId == companyId && candidate.Id == yearId).FirstOrDefaultAsync(cancellationToken);
        if (year is null)
        {
            return FinancialYearErrors.NotFound;
        }

        var sequenceNumber = command.SequenceNumber
            ?? (await db.FinancialPeriods.Where(period => period.FinancialYearId == yearId).MaxAsync(period => (int?)period.SequenceNumber, cancellationToken) ?? 0) + 1;

        var profile = new FinancialPeriodProfile(sequenceNumber, command.Code ?? string.Empty, command.Name ?? string.Empty, command.StartDate!.Value, command.EndDate!.Value);

        var made = FinancialPeriod.Create(year, profile, command.IsActive);
        if (made.IsFailure)
        {
            return made.Error;
        }

        var period = made.Value;

        if (await FinancialSupport.PeriodOverlapAsync(db, companyId, exceptPeriodId: 0, profile.StartDate, profile.EndDate, cancellationToken) is { } overlap)
        {
            return overlap;
        }

        var normalizedCode = OrgText.NormalizeCode(profile.Code);
        if (await db.FinancialPeriods.AnyAsync(other => other.FinancialYearId == yearId && other.NormalizedCode == normalizedCode, cancellationToken))
        {
            return FinancialErrors.PeriodCodeTaken();
        }

        if (await db.FinancialPeriods.AnyAsync(other => other.FinancialYearId == yearId && other.SequenceNumber == sequenceNumber, cancellationToken))
        {
            return FinancialErrors.SequenceTaken(sequenceNumber);
        }

        db.FinancialPeriods.Add(period);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (FinancialSupport.RaceLostOn(exception) is not null)
        {
            return FinancialSupport.RaceLostOn(exception)!;
        }

        return FinancialMapping.PeriodDetailOf(period, year.Code, FinancialMapping.VersionOf(db, period));
    }
}
