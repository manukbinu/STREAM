using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Preferences;

/// <summary>
/// Removes every explicit choice of the signed-in user, so the application's defaults apply again. Safe to repeat. The row is deleted the way
/// every row is (kept, flagged and recorded), and a later save creates a new one. Not an <see cref="ICommand{TResponse}"/>, for the same reason as
/// <see cref="SaveMyPreferencesCommand"/>.
/// </summary>
public sealed record ResetMyPreferencesCommand : IRequest<Unit>;

internal sealed class ResetMyPreferencesHandler(IAdministrationDb db, ICurrentUser currentUser) : IHandler<ResetMyPreferencesCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ResetMyPreferencesCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        await ConflictRetry.RunAsync(() => RemoveAsync(userId, cancellationToken), db.ChangeTracker.Clear);
        return Unit.Value;
    }

    private async Task RemoveAsync(long userId, CancellationToken cancellationToken)
    {
        var row = await db.UserPreferences.FirstOrDefaultAsync(preference => preference.UserId == userId, cancellationToken);
        if (row is null)
        {
            return;
        }

        db.UserPreferences.Remove(row);
        await db.SaveChangesAsync(cancellationToken);
    }
}
