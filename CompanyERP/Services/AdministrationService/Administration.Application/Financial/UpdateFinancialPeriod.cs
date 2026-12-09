using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Saves the form of a financial period over it, if it is one of the working company's and the version is the one they read, as far as its status allows: every field
/// while it is a Draft (inside its year), only the name once it is Open, nothing once it is Closed or Locked. It never moves to another year. Its days must not overlap
/// another live period; its code and number must not be another live period's of the year. Switching it on or off through the form is the same as
/// <see cref="SetFinancialPeriodActiveCommand"/>.
/// </summary>
public sealed record UpdateFinancialPeriodCommand : FinancialPeriodInput, ICommand<FinancialPeriodDetail>
{
    public UpdateFinancialPeriodCommand(long id, uint? version, FinancialPeriodInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

internal sealed class UpdateFinancialPeriodHandler(IAdministrationDb db, IOrgContext org) : IHandler<UpdateFinancialPeriodCommand, FinancialPeriodDetail>
{
    public async Task<Result<FinancialPeriodDetail>> HandleAsync(UpdateFinancialPeriodCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var (period, year) = await FinancialSupport.LockAndLoadPeriodAsync(db, companyId, command.Id, includeDeleted: false, cancellationToken);
        if (period is null)
        {
            return FinancialPeriodErrors.NotFound;
        }

        if (year is null or { IsDeleted: true })
        {
            return FinancialErrors.YearDeleted(period.Name, year?.Name ?? string.Empty);
        }

        var version = command.Version!.Value;
        if (FinancialMapping.VersionOf(db, period) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.Entry(period).Property<uint>(FinancialMapping.VersionProperty).OriginalValue = version;

        var profile = new FinancialPeriodProfile(command.SequenceNumber!.Value, command.Code ?? string.Empty, command.Name ?? string.Empty, command.StartDate!.Value, command.EndDate!.Value);

        var updated = period.Update(profile, year);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        if (await FinancialSupport.PeriodOverlapAsync(db, companyId, period.Id, profile.StartDate, profile.EndDate, cancellationToken) is { } overlap)
        {
            return overlap;
        }

        var normalizedCode = OrgText.NormalizeCode(profile.Code);
        if (await db.FinancialPeriods.AnyAsync(other => other.FinancialYearId == period.FinancialYearId && other.NormalizedCode == normalizedCode && other.Id != period.Id, cancellationToken))
        {
            return FinancialErrors.PeriodCodeTaken();
        }

        if (await db.FinancialPeriods.AnyAsync(other => other.FinancialYearId == period.FinancialYearId && other.SequenceNumber == profile.SequenceNumber && other.Id != period.Id, cancellationToken))
        {
            return FinancialErrors.SequenceTaken(profile.SequenceNumber);
        }

        var active = command.IsActive ? period.Activate() : period.Deactivate();
        if (active.IsFailure)
        {
            return active.Error;
        }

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
