using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Administration.Domain.Themes;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Themes;

/// <summary>
/// Saves a new theme: a person's own (at most <see cref="ThemeRules.MaxPersonalThemes"/>; its name must not be one they already have, whatever the case) or, for a person who may
/// change the organization's defaults, one for the organization (its name must not be one the organization already has). Only the colours, the mode, the depth and the effects
/// level can be part of a theme. Not an <see cref="ICommand{TResponse}"/>: it is one save, which is atomic, and a refusal by the database (two saves of the same name at once)
/// is answered as the first look would have answered it, which a transaction that has been refused could not do.
/// </summary>
public sealed record CreateThemeCommand(string? Name, string? Scope, IReadOnlyDictionary<string, System.Text.Json.JsonElement?>? Values)
    : ThemeFields(Name, Scope, Values), IRequest<ThemeView>;

internal sealed class CreateThemeHandler(IAdministrationDb db, ICurrentUser currentUser, ICallerSecurity caller, IActivityRecorder activity)
    : IHandler<CreateThemeCommand, ThemeView>
{
    public async Task<Result<ThemeView>> HandleAsync(CreateThemeCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        var scope = command.Scope ?? ThemeScopes.Personal;
        var organizational = scope == ThemeScopes.Organization;

        if (organizational && !caller.Allows(PermissionCodes.Settings.OrganizationDefaults.Edit))
        {
            return SettingsErrors.OrganizationThemeForbidden;
        }

        var normalized = ThemeRules.NormalizeName(command.Name!);
        var sameOwner = db.Themes.OfTheSameOwner(scope, userId);

        if (!organizational && await sameOwner.CountAsync(cancellationToken) >= ThemeRules.MaxPersonalThemes)
        {
            return SettingsErrors.ThemeLimitReached;
        }

        if (await sameOwner.AnyAsync(theme => theme.NormalizedName == normalized, cancellationToken))
        {
            return organizational ? SettingsErrors.OrganizationThemeNameTaken() : SettingsErrors.ThemeNameTaken();
        }

        var values = PreferenceRegistry.CheckTheme(command.Values!).Accepted;
        var json = StoredPreferences.Write(values);
        var theme = organizational ? Theme.CreateOrganization(command.Name!, json) : Theme.CreatePersonal(userId, command.Name!, json);

        db.Themes.Add(theme);
        activity.Stage(ThemeActivity.Created(theme, values));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            // Somebody saved the same name between the look and the save: the index decided, and the answer is the same.
            return organizational ? SettingsErrors.OrganizationThemeNameTaken() : SettingsErrors.ThemeNameTaken();
        }

        return ThemeMapping.ViewOf(theme, ThemeMapping.VersionOf(db, theme));
    }
}

/// <summary>
/// Saves the form of a theme over it: its name and its settings (everything the form holds replaces what was there). Who it belongs to never changes. A person changes their own
/// themes; the organization's only by a person who may change the organization's defaults. The version they read must still be the one in the database, or the answer is 409;
/// saving what changes nothing writes nothing and records nothing.
/// </summary>
public sealed record UpdateThemeCommand(long Id, uint? Version, string? Name, string? Scope, IReadOnlyDictionary<string, System.Text.Json.JsonElement?>? Values)
    : ThemeFields(Name, Scope, Values), IRequest<ThemeView>;

internal sealed class UpdateThemeHandler(IAdministrationDb db, ICurrentUser currentUser, ICallerSecurity caller, IActivityRecorder activity)
    : IHandler<UpdateThemeCommand, ThemeView>
{
    public async Task<Result<ThemeView>> HandleAsync(UpdateThemeCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        var theme = await db.Themes.VisibleTo(userId).FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (theme is null)
        {
            return SettingsErrors.ThemeNotFound;
        }

        if (!theme.IsPersonal && !caller.Allows(PermissionCodes.Settings.OrganizationDefaults.Edit))
        {
            return SettingsErrors.OrganizationThemeForbidden;
        }

        if (command.Scope is { } scope && scope != theme.Scope)
        {
            return SettingsErrors.Invalid("scope", "A theme cannot change who it belongs to. Save a new one instead.");
        }

        // The version they read must still be the one in the database: said once here, so a save that would change nothing is judged the same as one that would, and once to the
        // database (the original value), which is what catches a change that lands between this look and the save.
        var version = command.Version!.Value;
        if (ThemeMapping.VersionOf(db, theme) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.Entry(theme).Property<uint>(ThemeMapping.VersionProperty).OriginalValue = version;

        var normalized = ThemeRules.NormalizeName(command.Name!);
        if (await db.Themes.OfTheSameOwner(theme.Scope, userId).AnyAsync(other => other.NormalizedName == normalized && other.Id != theme.Id, cancellationToken))
        {
            return theme.IsPersonal ? SettingsErrors.ThemeNameTaken() : SettingsErrors.OrganizationThemeNameTaken();
        }

        var oldName = theme.Name;
        var oldValues = StoredPreferences.ReadValid(theme.Settings);
        var newValues = PreferenceRegistry.CheckTheme(command.Values!).Accepted;

        var newName = ThemeRules.CleanName(command.Name);
        if (string.Equals(oldName, newName, StringComparison.Ordinal) && StoredPreferences.AreSame(oldValues, newValues))
        {
            return ThemeMapping.ViewOf(theme, version);
        }

        theme.Update(command.Name!, StoredPreferences.Write(newValues));
        activity.Stage(ThemeActivity.Updated(theme, oldName, oldValues, newValues));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return theme.IsPersonal ? SettingsErrors.ThemeNameTaken() : SettingsErrors.OrganizationThemeNameTaken();
        }

        return ThemeMapping.ViewOf(theme, ThemeMapping.VersionOf(db, theme));
    }
}
