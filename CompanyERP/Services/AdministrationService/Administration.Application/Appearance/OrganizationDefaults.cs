using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Appearance;

/// <summary>What the organization says about its settings: for each setting it says something about, a default value (or none) and whether people may change it.</summary>
/// <param name="Settings">Setting key to what is said about it, in key order. A setting with no value and no lock says nothing and is not here.</param>
public sealed record OrganizationDefaults(IReadOnlyDictionary<string, PolicyView> Settings);

public sealed record GetOrganizationDefaultsQuery : IQuery<OrganizationDefaults>;

internal sealed class GetOrganizationDefaultsHandler(IAdministrationDb db) : IHandler<GetOrganizationDefaultsQuery, OrganizationDefaults>
{
    public async Task<Result<OrganizationDefaults>> HandleAsync(GetOrganizationDefaultsQuery request, CancellationToken cancellationToken) =>
        OrganizationDefaultsViews.Of(AppearanceResolver.Sanitize(await AppearancePolicies.ReadAsync(db, cancellationToken)));
}

/// <summary>
/// Replaces everything the organization says about its settings with this: a setting that is not in the new set is no longer said anything about, so people are free to choose it
/// again. An unknown setting or a value the registry does not accept is refused, by name, and nothing is changed. Saving what is already saved changes nothing and writes nothing;
/// a real change is one <c>ModifySettings</c> entry in the activity log with the old and the new state of every setting that changed.
/// Saves happen one at a time (the lock of <see cref="IAdministrationDb.LockOrganizationDefaultsAsync"/>), so two administrators saving at once leave the set of the one that saved last,
/// never a mixture. Not an <see cref="ICommand{TResponse}"/>, for the reason <see cref="SaveMyPreferencesCommand"/> is not: the transaction is the attempt's own, so that an attempt the
/// database refuses (a change that is not one of these saves met it) ends it and the next one starts a new one.
/// </summary>
/// <param name="Settings">Setting key to what is said about it, as sent. Null when the request had none, which is refused.</param>
public sealed record SaveOrganizationDefaultsCommand(IReadOnlyDictionary<string, PolicyInput?>? Settings) : IRequest<OrganizationDefaults>;

internal sealed class SaveOrganizationDefaultsHandler(IAdministrationDb db, IActivityRecorder activity) : IHandler<SaveOrganizationDefaultsCommand, OrganizationDefaults>
{
    public async Task<Result<OrganizationDefaults>> HandleAsync(SaveOrganizationDefaultsCommand command, CancellationToken cancellationToken)
    {
        if (command.Settings is null)
        {
            return SettingsErrors.Invalid("settings", "Send the settings as an object, empty to say nothing about any of them.");
        }

        if (command.Settings.Count > PreferenceRegistry.MaxEntries)
        {
            return SettingsErrors.Invalid("settings", $"Send at most {PreferenceRegistry.MaxEntries} settings.");
        }

        // The keys are reported as they were sent, under "settings.", so each problem lands on the control it is about.
        var check = AppearancePolicyRules.Check(command.Settings);
        if (!check.IsValid)
        {
            var fields = check.Problems.ToDictionary(problem => $"settings.{problem.Key}", problem => new[] { problem.Value });
            foreach (var (key, message) in check.NotLockable)
            {
                fields[$"settings.{key}"] = [message];
            }

            // A lock that cannot be made says so with a code of its own, as a person's choice of a locked setting does: the screen knows to show that setting without a lock switch.
            return check.NotLockable.Count > 0
                ? Error.Validation(SettingsErrors.NotLockableCode, SettingsErrors.NotLockableMessage, fields)
                : SettingsErrors.Invalid(fields);
        }

        await ConflictRetry.RunAsync(() => ReplaceAsync(check.Accepted, cancellationToken), db.ChangeTracker.Clear);
        return OrganizationDefaultsViews.Of(check.Accepted);
    }

    private async Task ReplaceAsync(IReadOnlyDictionary<string, PolicyEntry> accepted, CancellationToken cancellationToken)
    {
        // One administrator at a time: the second waits for the first, then reads what the first left and replaces it. A save that is refused by the database (it met a change that
        // is not one of these saves) ends the transaction, and the next attempt starts a new one.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        await db.LockOrganizationDefaultsAsync(cancellationToken);

        var rows = await db.AppearancePolicies.ToListAsync(cancellationToken);
        var before = rows.ToDictionary(row => row.SettingKey, row => new PolicyEntry(row.DefaultValue, row.IsLocked), StringComparer.Ordinal);

        var change = OrganizationDefaultsChange.Between(before, accepted);
        if (change.IsEmpty)
        {
            return;
        }

        foreach (var row in rows)
        {
            if (!accepted.TryGetValue(row.SettingKey, out var entry))
            {
                db.AppearancePolicies.Remove(row);
            }
            else
            {
                row.Set(entry.Value, entry.Locked);
            }
        }

        var existing = rows.Select(row => row.SettingKey).ToHashSet(StringComparer.Ordinal);
        foreach (var (key, entry) in accepted.Where(pair => !existing.Contains(pair.Key)))
        {
            db.AppearancePolicies.Add(AppearancePolicy.Create(key, entry.Value, entry.Locked));
        }

        activity.Stage(SettingsActivity.Modified(
            SettingsActivity.AppearanceSection,
            "OrganizationDefaults",
            "organization",
            "Organization defaults",
            change.Description,
            change.Old,
            change.New));

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

internal static class OrganizationDefaultsViews
{
    public static OrganizationDefaults Of(IReadOnlyDictionary<string, PolicyEntry> policy) =>
        new(new SortedDictionary<string, PolicyView>(policy.ToDictionary(pair => pair.Key, pair => new PolicyView(pair.Value.Value, pair.Value.Locked), StringComparer.Ordinal), StringComparer.Ordinal));
}
