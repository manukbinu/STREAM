using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Themes;

/// <summary>The themes the signed-in person may apply: their own, then the organization's, each by name. Another person's themes are never in it.</summary>
public sealed record ListThemesQuery : IQuery<IReadOnlyList<ThemeView>>;

internal sealed class ListThemesHandler(IAdministrationDb db, ICurrentUser currentUser) : IHandler<ListThemesQuery, IReadOnlyList<ThemeView>>
{
    public async Task<Result<IReadOnlyList<ThemeView>>> HandleAsync(ListThemesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        return await db.Themes.AsNoTracking()
            .VisibleTo(userId)
            .OrderByDescending(theme => theme.Scope) // "personal" before "organization"
            .ThenBy(theme => theme.NormalizedName)
            .ThenBy(theme => theme.Id)
            .ToViewsAsync(cancellationToken);
    }
}

/// <summary>One theme, if it is the person's own or the organization's. Another person's theme is <c>theme.not_found</c>, the same answer as for a theme that does not exist.</summary>
public sealed record GetThemeQuery(long Id) : IQuery<ThemeView>;

internal sealed class GetThemeHandler(IAdministrationDb db, ICurrentUser currentUser) : IHandler<GetThemeQuery, ThemeView>
{
    public async Task<Result<ThemeView>> HandleAsync(GetThemeQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        var found = await db.Themes.AsNoTracking().VisibleTo(userId).Where(candidate => candidate.Id == request.Id).ToViewsAsync(cancellationToken);
        return found.Count == 0 ? Settings.SettingsErrors.ThemeNotFound : found[0];
    }
}
