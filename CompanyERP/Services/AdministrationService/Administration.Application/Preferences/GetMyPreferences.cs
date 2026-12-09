using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Preferences;

/// <summary>The signed-in user's own choices. Whose they are is decided by the access token, never by the request.</summary>
public sealed record GetMyPreferencesQuery : IQuery<MyPreferences>;

internal sealed class GetMyPreferencesHandler(IAdministrationDb db, ICurrentUser currentUser) : IHandler<GetMyPreferencesQuery, MyPreferences>
{
    public async Task<Result<MyPreferences>> HandleAsync(GetMyPreferencesQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        var stored = await db.UserPreferences.AsNoTracking()
            .Where(preference => preference.UserId == userId)
            .Select(preference => preference.Settings)
            .FirstOrDefaultAsync(cancellationToken);

        return new MyPreferences(StoredPreferences.ReadValid(stored));
    }
}
