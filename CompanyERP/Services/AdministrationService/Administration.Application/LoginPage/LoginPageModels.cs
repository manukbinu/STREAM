using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Media;
using CompanyERP.Administration.Domain.LoginPage;
using CompanyERP.Common.Application.Messaging;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.LoginPage;

/// <summary>What the sign-in page says and shows, as the administrator's screen reads it. Every field may be left out.</summary>
/// <param name="Headline">At most 80 characters.</param>
/// <param name="Message">At most 300 characters; may run over several lines.</param>
/// <param name="AccentColor">A colour (<c>#rrggbb</c>) for the accents of the sign-in page.</param>
/// <param name="BackgroundColor">A colour (<c>#rrggbb</c>) behind the sign-in card, shown where there is no picture (or while it loads).</param>
/// <param name="LogoAssetId">The uploaded logo, or null.</param>
/// <param name="BackgroundAssetId">The uploaded background picture, or null.</param>
/// <param name="Logo">What describes the logo (name, type, size, pixels, address), so the screen can show it; null when there is none.</param>
/// <param name="Background">The same for the background picture.</param>
public sealed record LoginPageView(
    string? Headline,
    string? Message,
    string? AccentColor,
    string? BackgroundColor,
    long? LogoAssetId,
    long? BackgroundAssetId,
    MediaView? Logo,
    MediaView? Background);

/// <summary>What an administrator sends to say what the sign-in page says and shows. It replaces everything: what is left out is cleared.</summary>
/// <param name="Headline">Text, at most 80 characters, one line.</param>
/// <param name="Message">Text, at most 300 characters.</param>
/// <param name="AccentColor">A colour as <c>#rrggbb</c>.</param>
/// <param name="BackgroundColor">A colour as <c>#rrggbb</c>.</param>
/// <param name="LogoAssetId">Left out (or null) removes the logo; the id the page has keeps it. Images are put on the page by uploading them (<c>POST settings/media</c>), which gives the id.</param>
/// <param name="BackgroundAssetId">The same for the background picture.</param>
public sealed record SaveLoginPageCommand(
    string? Headline,
    string? Message,
    string? AccentColor,
    string? BackgroundColor,
    long? LogoAssetId,
    long? BackgroundAssetId) : IRequest<LoginPageView>;

internal static class LoginPageViews
{
    public static readonly LoginPageView Empty = new(null, null, null, null, null, null, null, null);

    /// <summary>The page as it is stored, or the empty page when the organization has not said anything yet. Reading creates nothing.</summary>
    public static async Task<LoginPageView> ReadAsync(IAdministrationDb db, CancellationToken cancellationToken)
    {
        var page = await db.LoginPages.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return page is null ? Empty : await OfAsync(db, page, cancellationToken);
    }

    /// <summary>The page with its images described. An image whose row is gone (it never is, while the page points at it) is not shown, and its id with it.</summary>
    public static async Task<LoginPageView> OfAsync(IAdministrationDb db, LoginPageSettings page, CancellationToken cancellationToken)
    {
        var wanted = new[] { page.LogoAssetId, page.BackgroundAssetId }.OfType<long>().ToArray();
        var assets = wanted.Length == 0
            ? []
            : await db.MediaAssets.AsNoTracking().Where(asset => wanted.Contains(asset.Id)).ToListAsync(cancellationToken);

        var logo = assets.FirstOrDefault(asset => asset.Id == page.LogoAssetId);
        var background = assets.FirstOrDefault(asset => asset.Id == page.BackgroundAssetId);

        return new LoginPageView(
            page.Headline,
            page.Message,
            page.AccentColor,
            page.BackgroundColor,
            logo?.Id,
            background?.Id,
            logo is null ? null : MediaMapping.ViewOf(logo),
            background is null ? null : MediaMapping.ViewOf(background));
    }
}
