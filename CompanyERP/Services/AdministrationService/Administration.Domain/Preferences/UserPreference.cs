using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Preferences;

/// <summary>
/// What one person has chosen for how the application looks to them (mode, density, effects, colour, type size): only the choices they made,
/// as one row per user. A person who has chosen nothing has no row, and the application's defaults apply.
/// </summary>
[ActivityScope("Settings", "Appearance")]
public sealed class UserPreference : AuditableEntity, IHasAuditLabel
{
    private UserPreference()
    {
    }

    /// <summary>
    /// The person these choices belong to: the id of a user of the Identity service. A logical reference only: services own their schemas,
    /// so there is no foreign key across them.
    /// </summary>
    public long UserId { get; private set; }

    /// <summary>
    /// The choices as a JSON object of preference key to value (a <c>jsonb</c> column). Whoever writes it has already passed the set through
    /// <see cref="PreferenceRegistry"/>, so it holds only known keys and valid, normalised values.
    /// </summary>
    [RecordedAsJson]
    public string Settings { get; private set; } = "{}";

    public string AuditLabel => $"user {UserId}";

    public static UserPreference Create(long userId, string settings) => new() { UserId = userId, Settings = settings };

    /// <summary>Replaces the whole set: what is not in the new one is no longer chosen.</summary>
    public void Replace(string settings) => Settings = settings;
}
