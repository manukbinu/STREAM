using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Administration.Domain.Themes;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Themes;

/// <summary>A theme as the application reads it.</summary>
/// <param name="Id">The theme's id.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Scope"><c>personal</c> or <c>organization</c> (see <see cref="ThemeScopes"/>).</param>
/// <param name="Values">The settings it holds, key to value, in key order: colours, the mode, the depth and the effects level, as the registry normalised them.</param>
/// <param name="Version">The row version the theme was read at: a save of a stale one is refused (409).</param>
public sealed record ThemeView(long Id, string Name, string Scope, IReadOnlyDictionary<string, string> Values, uint Version);

/// <summary>
/// What the form of a theme sends: its name, who it is for (a person's own unless it says <c>organization</c>), and its settings. The commands that carry it derive from it, so a
/// rule on a field is reported against that field (<c>name</c>, <c>values.&lt;key&gt;</c>), which is the name of the form control.
/// </summary>
/// <param name="Name">As typed; the entity tidies it.</param>
/// <param name="Scope">Left out means <c>personal</c>.</param>
/// <param name="Values">Setting key to value, as sent. Null when the request had none, which is refused (a theme with no settings sends an empty object).</param>
public abstract record ThemeFields(string? Name, string? Scope, IReadOnlyDictionary<string, JsonElement?>? Values);

internal static class ThemeMapping
{
    /// <summary>The row version is PostgreSQL's <c>xmin</c>: a shadow property of every entity, read by name.</summary>
    public const string VersionProperty = "xmin";

    public static ThemeView ViewOf(Theme theme, uint version) => new(theme.Id, theme.Name, theme.Scope, StoredPreferences.ReadValid(theme.Settings), version);

    /// <summary>The themes of the query as the application reads them, in the order the query gives: the columns they show, and the row version, straight from the database.</summary>
    public static async Task<List<ThemeView>> ToViewsAsync(this IQueryable<Theme> themes, CancellationToken cancellationToken)
    {
        var rows = await themes
            .Select(theme => new { theme.Id, theme.Name, theme.Scope, theme.Settings, Version = EF.Property<uint>(theme, VersionProperty) })
            .ToListAsync(cancellationToken);

        return rows.Select(row => new ThemeView(row.Id, row.Name, row.Scope, StoredPreferences.ReadValid(row.Settings), row.Version)).ToList();
    }

    /// <summary>The row version the entity has in memory: what it was read at, or what the last save of it gave it.</summary>
    public static uint VersionOf(IAdministrationDb db, Theme theme) => db.Entry(theme).Property<uint>(VersionProperty).CurrentValue;

    /// <summary>The themes a person may see: the organization's, and their own. Nobody's themes but their own are ever in it, so another person's theme is simply not there.</summary>
    public static IQueryable<Theme> VisibleTo(this IQueryable<Theme> themes, long userId) =>
        themes.Where(theme => theme.Scope == ThemeScopes.Organization || theme.OwnerUserId == userId);

    /// <summary>The live themes that share a name space with a theme of this scope: the person's own, or the organization's.</summary>
    public static IQueryable<Theme> OfTheSameOwner(this IQueryable<Theme> themes, string scope, long userId) =>
        scope == ThemeScopes.Organization
            ? themes.Where(theme => theme.Scope == ThemeScopes.Organization)
            : themes.Where(theme => theme.Scope == ThemeScopes.Personal && theme.OwnerUserId == userId);
}
