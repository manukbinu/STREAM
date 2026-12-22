using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.WorkingContexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What stands at the head of a sheet: the company as it is registered, where it is and how to reach it, and which day it is there.</summary>
internal sealed record SheetHead(string CompanyName, IReadOnlyList<string> Lines, DateOnly Today);

/// <summary>The letterhead of every sheet a supplier is sent, whether it is an enquiry's or a revision's.</summary>
internal sealed class EnquiryLetterhead(IAdministrationDb db, TimeProvider time)
{
    public async Task<SheetHead> ReadAsync(long companyId, CancellationToken cancellationToken)
    {
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == companyId, cancellationToken);
        string? country = null;
        if (company?.CountryCode is { Length: > 0 } countryCode)
        {
            country = await db.Countries.AsNoTracking().Where(candidate => candidate.Code == countryCode).Select(candidate => candidate.Name).FirstOrDefaultAsync(cancellationToken);
        }

        var lines = new[]
        {
            company?.AddressLine1,
            company?.AddressLine2,
            string.Join(", ", new[] { company?.City, company?.State, company?.PostalCode }.Where(part => !string.IsNullOrWhiteSpace(part))),
            country,
            company?.Phone is { } phone ? $"Tel: {phone}" : null,
            company?.Email is { } email ? $"Email: {email}" : null,
            company?.Website is { } website ? $"Web: {website}" : null,
            company?.TaxNumber is { } tax ? $"Tax number: {tax}" : null,
        };

        return new SheetHead(
            string.IsNullOrWhiteSpace(company?.LegalName) ? company?.Name ?? string.Empty : company.LegalName,
            [.. lines.Where(line => !string.IsNullOrWhiteSpace(line)).Select(line => line!.Trim())],
            await WorkingContextSupport.TodayAsync(db, companyId, time, cancellationToken));
    }
}
