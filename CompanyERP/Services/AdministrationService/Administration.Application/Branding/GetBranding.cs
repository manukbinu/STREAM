using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branding;

/// <summary>What the application is called, from <c>Branding</c> in configuration.</summary>
public sealed class BrandingSettings
{
    public const string SectionName = "Branding";

    public const string DefaultApplicationName = "Company ERP";

    public string ApplicationName { get; set; } = DefaultApplicationName;
}

/// <summary>
/// How the application introduces itself before anyone has signed in (the login page, the browser tab). The company name is the first company that
/// was added and is still switched on, once there is one; the logo and the background are empty until images can be uploaded (Stage 8).
/// </summary>
public sealed record PublicBranding(string ApplicationName, string? CompanyName, string? LogoUrl, string? BackgroundUrl);

public sealed record GetBrandingQuery : IQuery<PublicBranding>;

internal sealed class GetBrandingHandler(BrandingSettings settings, IAdministrationDb db) : IHandler<GetBrandingQuery, PublicBranding>
{
    public async Task<Result<PublicBranding>> HandleAsync(GetBrandingQuery request, CancellationToken cancellationToken)
    {
        var applicationName = string.IsNullOrWhiteSpace(settings.ApplicationName)
            ? BrandingSettings.DefaultApplicationName
            : settings.ApplicationName.Trim();

        // One organization speaks for the application before anyone has signed in: its first company that is still in use. Companies are global master
        // data, so nothing here depends on who asks, and a name is no secret (the sign-in page shows it to everyone).
        var companyName = await db.Companies
            .AsNoTracking()
            .Where(company => company.IsActive)
            .OrderBy(company => company.CreatedAt)
            .ThenBy(company => company.Id)
            .Select(company => company.Name)
            .FirstOrDefaultAsync(cancellationToken);

        return new PublicBranding(applicationName, companyName, LogoUrl: null, BackgroundUrl: null);
    }
}
