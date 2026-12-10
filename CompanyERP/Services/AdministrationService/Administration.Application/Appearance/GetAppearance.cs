using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Appearance;

/// <summary>
/// How the interface looks to the signed-in person, and why: the effective value of each setting, the organization's defaults, the settings the organization has locked and what the
/// person has chosen themselves. Whose it is comes from the access token, never from the request.
/// </summary>
/// <param name="Values">The effective value of every setting that has one: the application's default, then the organization's, then the person's own, and a locked setting is the organization's whatever the person chose. A colour nobody has set is not here: the built-in colour shows.</param>
/// <param name="Defaults">What the organization has set as the default of a setting.</param>
/// <param name="Locked">The settings people cannot change, in key order.</param>
/// <param name="Own">What the person has saved. It can still hold a choice for a setting that was locked afterwards: it is not deleted, and it is not used while the lock lasts.</param>
public sealed record AppearanceView(
    IReadOnlyDictionary<string, string> Values,
    IReadOnlyDictionary<string, string> Defaults,
    IReadOnlyList<string> Locked,
    IReadOnlyDictionary<string, string> Own);

public sealed record GetAppearanceQuery : IQuery<AppearanceView>;

internal sealed class GetAppearanceHandler(IAdministrationDb db, ICurrentUser currentUser) : IHandler<GetAppearanceQuery, AppearanceView>
{
    public async Task<Result<AppearanceView>> HandleAsync(GetAppearanceQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        var policy = await AppearancePolicies.ReadAsync(db, cancellationToken);
        var stored = await db.UserPreferences.AsNoTracking()
            .Where(preference => preference.UserId == userId)
            .Select(preference => preference.Settings)
            .FirstOrDefaultAsync(cancellationToken);

        var effective = AppearanceResolver.Resolve(policy, StoredPreferences.Read(stored));
        return new AppearanceView(effective.Values, effective.Defaults, effective.Locked, effective.Own);
    }
}

/// <summary>Reading the organization's policy, in the one place that does it.</summary>
internal static class AppearancePolicies
{
    /// <summary>What the organization says about each setting it says something about, as stored (key to entry). Unordered and unchecked: <see cref="AppearanceResolver"/> judges it.</summary>
    public static async Task<IReadOnlyDictionary<string, PolicyEntry>> ReadAsync(IAdministrationDb db, CancellationToken cancellationToken)
    {
        var rows = await db.AppearancePolicies.AsNoTracking()
            .Select(row => new { row.SettingKey, row.DefaultValue, row.IsLocked })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(row => row.SettingKey, row => new PolicyEntry(row.DefaultValue, row.IsLocked), StringComparer.Ordinal);
    }
}
