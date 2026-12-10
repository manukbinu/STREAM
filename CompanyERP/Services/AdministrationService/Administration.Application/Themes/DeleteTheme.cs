using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Administration.Application.Settings;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Themes;

/// <summary>
/// Deletes a theme, which is a soft delete: the row stays, hidden. A person deletes their own; the organization's only a person who may change the organization's defaults. A theme
/// that is not there (or is another person's) is <c>theme.not_found</c>. Somebody saving the theme at the same moment does not stop it: it starts over from what is then there.
/// Not an <see cref="ICommand{TResponse}"/>: each attempt is one save, which is atomic by itself.
/// </summary>
public sealed record DeleteThemeCommand(long Id) : IRequest<Unit>;

internal sealed class DeleteThemeHandler(IAdministrationDb db, ICurrentUser currentUser, ICallerSecurity caller, IActivityRecorder activity)
    : IHandler<DeleteThemeCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteThemeCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        return await Attempts.OfAsync(db, () => DeleteAsync(userId, command, cancellationToken));
    }

    private async Task<Result<Unit>> DeleteAsync(long userId, DeleteThemeCommand command, CancellationToken cancellationToken)
    {
        var theme = await db.Themes.VisibleTo(userId).FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (theme is null)
        {
            return SettingsErrors.ThemeNotFound;
        }

        if (!theme.IsPersonal && !caller.Allows(PermissionCodes.Settings.OrganizationDefaults.Edit))
        {
            return SettingsErrors.OrganizationThemeForbidden;
        }

        db.Themes.Remove(theme);
        activity.Stage(ThemeActivity.Deleted(theme, StoredPreferences.ReadValid(theme.Settings)));
        await db.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
