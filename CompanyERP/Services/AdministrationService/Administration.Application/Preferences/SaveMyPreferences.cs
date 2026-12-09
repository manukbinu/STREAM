using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Preferences;

/// <summary>
/// Replaces the signed-in user's whole set of choices with this one. Sending the same set again changes nothing, and sending none is the same as
/// <see cref="ResetMyPreferencesCommand"/>. A <c>null</c> value means "no explicit value" and is not kept.
/// Not an <see cref="ICommand{TResponse}"/>: a command runs inside a transaction, and a person's first two saves can race to create their row;
/// the loser's insert is refused by the database, which would end such a transaction, so the handler starts over instead (see <see cref="ConflictRetry"/>).
/// Each attempt is one save, which is atomic on its own.
/// </summary>
/// <param name="Settings">Preference key to value, as sent. Null when the request had none, which is refused.</param>
public sealed record SaveMyPreferencesCommand(IReadOnlyDictionary<string, JsonElement?>? Settings) : IRequest<MyPreferences>;

internal sealed class SaveMyPreferencesHandler(IAdministrationDb db, ICurrentUser currentUser) : IHandler<SaveMyPreferencesCommand, MyPreferences>
{
    public async Task<Result<MyPreferences>> HandleAsync(SaveMyPreferencesCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PreferenceErrors.NotSignedIn;
        }

        if (command.Settings is null)
        {
            return Refused("settings", "Send the settings as an object, empty if nothing is chosen.");
        }

        if (command.Settings.Count > PreferenceRegistry.MaxEntries)
        {
            return Refused("settings", $"Send at most {PreferenceRegistry.MaxEntries} settings.");
        }

        // The keys are reported as they were sent, under "settings.", so each problem lands on the control it is about.
        var check = PreferenceRegistry.Check(command.Settings);
        if (!check.IsValid)
        {
            return Error.Validation(
                ValidationErrors.Code,
                "One or more validation errors occurred.",
                check.Problems.ToDictionary(problem => $"settings.{problem.Key}", problem => new[] { problem.Value }));
        }

        await ConflictRetry.RunAsync(() => ReplaceAsync(userId, check.Accepted, cancellationToken), db.ChangeTracker.Clear);
        return new MyPreferences(check.Accepted);
    }

    private async Task ReplaceAsync(long userId, IReadOnlyDictionary<string, string> accepted, CancellationToken cancellationToken)
    {
        // A row that was reset is deleted, and the filter hides it: a person who chooses again gets a new row beside it.
        var row = await db.UserPreferences.FirstOrDefaultAsync(preference => preference.UserId == userId, cancellationToken);

        if (accepted.Count == 0)
        {
            // Nothing chosen is no row at all, so a row always holds at least one choice.
            if (row is not null)
            {
                db.UserPreferences.Remove(row);
            }
        }
        else if (row is null)
        {
            db.UserPreferences.Add(UserPreference.Create(userId, StoredPreferences.Write(accepted)));
        }
        else if (!StoredPreferences.AreSame(StoredPreferences.Read(row.Settings), accepted))
        {
            // Only when something differs: the column is jsonb, which keeps its own spelling, so comparing the text would see a change that is none.
            row.Replace(StoredPreferences.Write(accepted));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Error Refused(string field, string message) =>
        Error.Validation(ValidationErrors.Code, "One or more validation errors occurred.", new Dictionary<string, string[]> { [field] = [message] });
}
