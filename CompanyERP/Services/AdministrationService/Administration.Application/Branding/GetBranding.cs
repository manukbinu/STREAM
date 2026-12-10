using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Media;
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
/// What the sign-in page says and shows, as anybody may read it: the words and colours the organization chose, and the addresses of the pictures it uploaded. Every part may be null:
/// what is not said is the application's own look.
/// </summary>
/// <param name="Headline">At most 80 characters.</param>
/// <param name="Message">At most 300 characters.</param>
/// <param name="AccentColor"><c>#rrggbb</c>.</param>
/// <param name="BackgroundColor"><c>#rrggbb</c>.</param>
/// <param name="LogoUrl">Where the logo is served (<c>/api/v1/public/media/{id}</c>).</param>
/// <param name="BackgroundUrl">Where the background picture is served.</param>
public sealed record PublicLoginPage(string? Headline, string? Message, string? AccentColor, string? BackgroundColor, string? LogoUrl, string? BackgroundUrl);

/// <summary>
/// How the application introduces itself before anyone has signed in (the login page, the browser tab). The company name is the first company that
/// was added and is still switched on, once there is one. <paramref name="LoginPage"/> is what the organization chose to say and show; <paramref name="LogoUrl"/> and
/// <paramref name="BackgroundUrl"/> repeat its two pictures, as they were before the page had more to say, so an older reader keeps working.
/// </summary>
public sealed record PublicBranding(string ApplicationName, string? CompanyName, string? LogoUrl, string? BackgroundUrl, PublicLoginPage LoginPage);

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

        // What the organization chose for the sign-in page. A picture is shown only while its row is: one that was replaced or removed is gone for everybody at once.
        var page = await db.LoginPages.AsNoTracking()
            .Select(row => new { row.Headline, row.Message, row.AccentColor, row.BackgroundColor, row.LogoAssetId, row.BackgroundAssetId })
            .FirstOrDefaultAsync(cancellationToken);

        if (page is null)
        {
            return new PublicBranding(applicationName, companyName, LogoUrl: null, BackgroundUrl: null, new PublicLoginPage(null, null, null, null, null, null));
        }

        var wanted = new[] { page.LogoAssetId, page.BackgroundAssetId }.OfType<long>().ToArray();
        var live = wanted.Length == 0
            ? []
            : await db.MediaAssets.AsNoTracking().Where(asset => wanted.Contains(asset.Id)).Select(asset => asset.Id).ToListAsync(cancellationToken);

        var logoUrl = page.LogoAssetId is { } logoId && live.Contains(logoId) ? MediaMapping.UrlOf(logoId) : null;
        var backgroundUrl = page.BackgroundAssetId is { } backgroundId && live.Contains(backgroundId) ? MediaMapping.UrlOf(backgroundId) : null;

        return new PublicBranding(
            applicationName,
            companyName,
            logoUrl,
            backgroundUrl,
            new PublicLoginPage(page.Headline, page.Message, page.AccentColor, page.BackgroundColor, logoUrl, backgroundUrl));
    }
}
