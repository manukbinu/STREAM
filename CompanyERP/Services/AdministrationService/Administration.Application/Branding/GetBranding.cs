using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Branding;

/// <summary>What the application is called, from <c>Branding</c> in configuration.</summary>
public sealed class BrandingSettings
{
    public const string SectionName = "Branding";

    public const string DefaultApplicationName = "Company ERP";

    public string ApplicationName { get; set; } = DefaultApplicationName;
}

/// <summary>
/// How the application introduces itself before anyone has signed in (the login page, the browser tab). Everything but the application's name is
/// empty until there is something to say: the company name arrives with companies, the logo and the background with uploaded images.
/// </summary>
public sealed record PublicBranding(string ApplicationName, string? CompanyName, string? LogoUrl, string? BackgroundUrl);

public sealed record GetBrandingQuery : IQuery<PublicBranding>;

internal sealed class GetBrandingHandler(BrandingSettings settings) : IHandler<GetBrandingQuery, PublicBranding>
{
    public Task<Result<PublicBranding>> HandleAsync(GetBrandingQuery request, CancellationToken cancellationToken)
    {
        var applicationName = string.IsNullOrWhiteSpace(settings.ApplicationName)
            ? BrandingSettings.DefaultApplicationName
            : settings.ApplicationName.Trim();

        // CompanyName, LogoUrl and BackgroundUrl are modelled so that the stages that have them only fill them in here.
        Result<PublicBranding> branding = new PublicBranding(applicationName, CompanyName: null, LogoUrl: null, BackgroundUrl: null);
        return Task.FromResult(branding);
    }
}
