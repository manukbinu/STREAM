using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Makes a financial year in the working company, and in no other: the company is the one the person is working in, stamped by the platform, never read from the
/// request. Its code must not be one that a live year of the company has, in any case, and its days must not overlap another live year. It starts as a Draft, with
/// the periods its pattern makes (monthly unless it says otherwise), all Draft too: together they are one save, so a year never exists without the periods it was
/// asked for.
/// </summary>
public sealed record CreateFinancialYearCommand : FinancialYearInput, ICommand<FinancialYearDetail>
{
    public CreateFinancialYearCommand(CreateFinancialYearInput input)
        : base(input)
    {
        PeriodPattern = input.PeriodPattern;
    }

    public string? PeriodPattern { get; }
}

internal sealed class CreateFinancialYearHandler(IAdministrationDb db, IOrgContext org) : IHandler<CreateFinancialYearCommand, FinancialYearDetail>
{
    public async Task<Result<FinancialYearDetail>> HandleAsync(CreateFinancialYearCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var profile = new FinancialYearProfile(command.Code ?? string.Empty, command.Name ?? string.Empty, command.StartDate!.Value, command.EndDate!.Value);
        var normalizedCode = OrgText.NormalizeCode(profile.Code);

        if (await db.FinancialYears.AnyAsync(year => year.CompanyId == companyId && year.NormalizedCode == normalizedCode, cancellationToken))
        {
            return FinancialErrors.YearCodeTaken();
        }

        if (await FinancialSupport.YearOverlapAsync(db, companyId, exceptYearId: 0, profile.StartDate, profile.EndDate, cancellationToken) is { } overlap)
        {
            return overlap;
        }

        var year = FinancialYear.Create(profile, command.IsActive);
        db.FinancialYears.Add(year);

        // The year has its id as soon as it is added, which the periods name as theirs for good.
        var pattern = PeriodGenerator.TryParse(command.PeriodPattern, out var parsed) ? parsed : PeriodPattern.Monthly;
        foreach (var generated in PeriodGenerator.Generate(profile.StartDate, profile.EndDate, pattern))
        {
            var period = FinancialPeriod.Create(year, new FinancialPeriodProfile(generated.SequenceNumber, generated.Code, generated.Name, generated.StartDate, generated.EndDate));
            db.FinancialPeriods.Add(period.Value);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (FinancialSupport.RaceLostOn(exception) is not null)
        {
            return FinancialSupport.RaceLostOn(exception)!;
        }

        return await FinancialMapping.YearDetailAsync(db, year, cancellationToken);
    }
}
