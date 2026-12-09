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
/// Saves the form of a financial year over it, if it is one of the working company's and the version is the one they read, as far as its status allows: every field
/// while it is a Draft, only the name once it is Open, nothing once it is Closed or Locked. The new dates must not leave a period outside the year, nor overlap another
/// year; the code must not be another live year's. Switching it on or off through the form is the same as <see cref="SetFinancialYearActiveCommand"/>.
/// </summary>
public sealed record UpdateFinancialYearCommand : FinancialYearInput, ICommand<FinancialYearDetail>
{
    public UpdateFinancialYearCommand(long id, uint? version, FinancialYearInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

internal sealed class UpdateFinancialYearHandler(IAdministrationDb db, IOrgContext org) : IHandler<UpdateFinancialYearCommand, FinancialYearDetail>
{
    public async Task<Result<FinancialYearDetail>> HandleAsync(UpdateFinancialYearCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        // Locked before it is read, so what is judged here is what is there when it is saved.
        var year = await FinancialSupport.LockAndLoadYearAsync(db, companyId, command.Id, includeDeleted: false, cancellationToken);
        if (year is null)
        {
            return FinancialYearErrors.NotFound;
        }

        var version = command.Version!.Value;
        if (FinancialMapping.VersionOf(db, year) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.Entry(year).Property<uint>(FinancialMapping.VersionProperty).OriginalValue = version;

        var profile = new FinancialYearProfile(command.Code ?? string.Empty, command.Name ?? string.Empty, command.StartDate!.Value, command.EndDate!.Value);

        var updated = year.Update(profile);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        // A year whose days are changed must still hold every period it has.
        foreach (var period in await FinancialSupport.PeriodsOfAsync(db, year.Id, cancellationToken))
        {
            // The new first day cuts a period that begins before it, and the new last day one that ends after it: a period wholly outside is cut by the day on its side.
            var startCuts = period.StartDate < profile.StartDate;
            var endCuts = period.EndDate > profile.EndDate;
            if (startCuts || endCuts)
            {
                return FinancialErrors.YearWouldLeavePeriodOutside(period.Name, period.StartDate, period.EndDate, startCuts, endCuts);
            }
        }

        if (await FinancialSupport.YearOverlapAsync(db, companyId, year.Id, profile.StartDate, profile.EndDate, cancellationToken) is { } overlap)
        {
            return overlap;
        }

        var normalizedCode = OrgText.NormalizeCode(profile.Code);
        if (await db.FinancialYears.AnyAsync(other => other.CompanyId == companyId && other.NormalizedCode == normalizedCode && other.Id != year.Id, cancellationToken))
        {
            return FinancialErrors.YearCodeTaken();
        }

        var active = command.IsActive ? year.Activate() : year.Deactivate();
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

        return await FinancialMapping.YearDetailAsync(db, year, cancellationToken);
    }
}
