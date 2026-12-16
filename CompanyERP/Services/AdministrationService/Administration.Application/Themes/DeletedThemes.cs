using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Domain.Themes;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Themes;

/// <summary>A deleted theme as a list shows it.</summary>
public sealed record DeletedThemeSummary(long Id, string Name, string Scope, bool IsDeleted);

/// <summary>A deleted theme in full: what it held, so it can be looked at before it is brought back.</summary>
public sealed record DeletedThemeDetail(
    long Id,
    string Name,
    string Scope,
    IReadOnlyDictionary<string, string> Values,
    bool IsDeleted,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

internal static class DeletedThemeAccess
{
    /// <summary>
    /// The deleted themes a person may bring back, which are the ones they could have deleted: their own, and the organization's for a person who may change the organization's
    /// defaults. Everybody may apply an organization theme, but a deleted one is nothing to anybody else.
    /// </summary>
    public static IQueryable<Theme> DeletedAndRestorableBy(this IQueryable<Theme> themes, long userId, bool organizationToo) =>
        themes.Where(theme => theme.IsDeleted
            && (theme.OwnerUserId == userId || (organizationToo && theme.Scope == ThemeScopes.Organization)));
}

/// <summary>A page of the deleted themes the person may bring back, by name.</summary>
public sealed record ListDeletedThemesQuery(PageRequest Page) : IQuery<PagedResult<DeletedThemeSummary>>;

internal sealed class ListDeletedThemesHandler(IAdministrationDb db, ICurrentUser currentUser, ICallerSecurity caller)
    : IHandler<ListDeletedThemesQuery, PagedResult<DeletedThemeSummary>>
{
    public async Task<Result<PagedResult<DeletedThemeSummary>>> HandleAsync(ListDeletedThemesQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        var themes = db.ThemesIncludingDeleted().AsNoTracking()
            .DeletedAndRestorableBy(userId, caller.Allows(PermissionCodes.Settings.OrganizationDefaults.Edit));

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            themes = themes.Where(theme => EF.Functions.Like(SqlText.Lower(theme.Name), pattern, ListSupport.LikeEscape));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "deletedat" => themes.OrderedByMoment(theme => theme.DeletedAt, theme => theme.NormalizedName, descending),
            _ => themes.OrderedBy(theme => theme.NormalizedName, descending),
        };

        return await ListSupport.PageAsync(
            ordered.Select(theme => new DeletedThemeSummary(theme.Id, theme.Name, theme.Scope, theme.IsDeleted)),
            query.Page,
            cancellationToken);
    }
}

/// <summary>One deleted theme, if the person may bring it back. Any other is <c>theme.not_found</c>.</summary>
public sealed record GetDeletedThemeQuery(long Id) : IQuery<DeletedThemeDetail>;

internal sealed class GetDeletedThemeHandler(IAdministrationDb db, ICurrentUser currentUser, ICallerSecurity caller)
    : IHandler<GetDeletedThemeQuery, DeletedThemeDetail>
{
    public async Task<Result<DeletedThemeDetail>> HandleAsync(GetDeletedThemeQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        var theme = await db.ThemesIncludingDeleted().AsNoTracking()
            .DeletedAndRestorableBy(userId, caller.Allows(PermissionCodes.Settings.OrganizationDefaults.Edit))
            .FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);

        return theme is null
            ? SettingsErrors.ThemeNotFound
            : new DeletedThemeDetail(theme.Id, theme.Name, theme.Scope, StoredPreferences.ReadValid(theme.Settings), theme.IsDeleted, theme.CreatedAt, theme.ModifiedAt);
    }
}

/// <summary>
/// Brings a deleted theme back, as it was. A person restores their own; the organization's only a person who may change the organization's defaults. It is refused while a live theme
/// of the same owner has its name, and while the person already keeps <see cref="ThemeRules.MaxPersonalThemes"/> of their own. A theme that is not deleted is answered as it is.
/// Not an <see cref="ICommand{TResponse}"/>: each attempt is one save, which is atomic by itself.
/// </summary>
public sealed record RestoreThemeCommand(long Id) : IRequest<ThemeView>;

internal sealed class RestoreThemeHandler(IAdministrationDb db, ICurrentUser currentUser, ICallerSecurity caller, IActivityRecorder activity)
    : IHandler<RestoreThemeCommand, ThemeView>
{
    public async Task<Result<ThemeView>> HandleAsync(RestoreThemeCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        return await Attempts.OfAsync(db, () => RestoreAsync(userId, command, cancellationToken));
    }

    private async Task<Result<ThemeView>> RestoreAsync(long userId, RestoreThemeCommand command, CancellationToken cancellationToken)
    {
        var theme = await db.ThemesIncludingDeleted().VisibleTo(userId).FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (theme is null)
        {
            return SettingsErrors.ThemeNotFound;
        }

        if (!theme.IsPersonal && !caller.Allows(PermissionCodes.Settings.OrganizationDefaults.Edit))
        {
            return SettingsErrors.OrganizationThemeForbidden;
        }

        if (!theme.IsDeleted)
        {
            return ThemeMapping.ViewOf(theme, ThemeMapping.VersionOf(db, theme));
        }

        var sameOwner = db.Themes.OfTheSameOwner(theme.Scope, userId);

        if (theme.IsPersonal && await sameOwner.CountAsync(cancellationToken) >= ThemeRules.MaxPersonalThemes)
        {
            return SettingsErrors.ThemeLimitReached;
        }

        if (await sameOwner.AnyAsync(other => other.NormalizedName == theme.NormalizedName, cancellationToken))
        {
            return SettingsErrors.RestoreThemeNameTaken(theme.IsPersonal);
        }

        theme.Restore();
        activity.Stage(ThemeActivity.Restored(theme, StoredPreferences.ReadValid(theme.Settings)));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            // Somebody took the name between the look and the save: the index decided, and the answer is the same.
            return SettingsErrors.RestoreThemeNameTaken(theme.IsPersonal);
        }

        return ThemeMapping.ViewOf(theme, ThemeMapping.VersionOf(db, theme));
    }
}
