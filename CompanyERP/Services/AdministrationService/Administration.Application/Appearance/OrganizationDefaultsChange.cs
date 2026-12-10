using CompanyERP.Administration.Domain.Preferences;

namespace CompanyERP.Administration.Application.Appearance;

/// <summary>What the organization's defaults say about one setting, as the activity log and the API show it.</summary>
public sealed record PolicyView(string? Value, bool Locked);

/// <summary>
/// What changed between two states of the organization's defaults: the old and the new state of every setting whose state is not the same, and a sentence for the activity log.
/// A pure comparison, so every shape of change (a default set, changed or removed; a lock added or lifted; both at once; nothing) is tested without a database.
/// </summary>
internal sealed record OrganizationDefaultsChange(
    IReadOnlyDictionary<string, PolicyView?> Old,
    IReadOnlyDictionary<string, PolicyView?> New,
    string Description)
{
    /// <summary>The settings a sentence names before it says "and N more".</summary>
    private const int MaxNamed = 10;

    public bool IsEmpty => New.Count == 0;

    /// <summary>
    /// The change from one state to the other. A setting that was said something about and no longer is has a null in the new state; one that was not and now is has a null in the old.
    /// </summary>
    public static OrganizationDefaultsChange Between(IReadOnlyDictionary<string, PolicyEntry> before, IReadOnlyDictionary<string, PolicyEntry> after)
    {
        var old = new SortedDictionary<string, PolicyView?>(StringComparer.Ordinal);
        var current = new SortedDictionary<string, PolicyView?>(StringComparer.Ordinal);

        foreach (var key in before.Keys.Concat(after.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var stateBefore = before.TryGetValue(key, out var previous) ? new PolicyView(previous.Value, previous.Locked) : null;
            var stateAfter = after.TryGetValue(key, out var next) ? new PolicyView(next.Value, next.Locked) : null;

            if (stateBefore != stateAfter)
            {
                old[key] = stateBefore;
                current[key] = stateAfter;
            }
        }

        return new OrganizationDefaultsChange(old, current, Describe(current));
    }

    private static string Describe(SortedDictionary<string, PolicyView?> changed)
    {
        if (changed.Count == 0)
        {
            return "Saved the organization defaults without changes";
        }

        var named = changed.Take(MaxNamed).Select(pair => $"{pair.Key} ({Say(pair.Value)})");
        var rest = changed.Count - MaxNamed;
        return $"Changed the organization defaults: {string.Join(", ", named)}{(rest > 0 ? $" and {rest} more" : string.Empty)}";
    }

    private static string Say(PolicyView? state) => state switch
    {
        null => "no longer set",
        { Value: { } value, Locked: true } => $"default {value}, locked",
        { Value: { } value } => $"default {value}",
        _ => "locked",
    };
}
