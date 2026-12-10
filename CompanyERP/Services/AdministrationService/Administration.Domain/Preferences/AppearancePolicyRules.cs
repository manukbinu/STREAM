using System.Text.Json;

namespace CompanyERP.Administration.Domain.Preferences;

/// <summary>What an administrator sent for one setting, as sent: a value (text, or nothing) and whether to lock it.</summary>
public sealed record PolicyInput(JsonElement? Value, bool Locked);

/// <summary>What <see cref="AppearancePolicyRules.Check"/> found out about a submitted policy.</summary>
/// <param name="Accepted">The policy to keep, in key order: every known key with a valid value, or a lock, or both. A setting with neither is not in it.</param>
/// <param name="Problems">One message per key that was refused for what it is (unknown, or a value the registry does not accept), under the key as it was sent.</param>
/// <param name="NotLockable">One message per key that was asked to be locked and cannot be (an accessibility setting). Only keys whose value was fine are here, so a key is in one list or the other.</param>
public sealed record PolicyCheck(
    IReadOnlyDictionary<string, PolicyEntry> Accepted,
    IReadOnlyDictionary<string, string> Problems,
    IReadOnlyDictionary<string, string> NotLockable)
{
    public bool IsValid => Problems.Count == 0 && NotLockable.Count == 0;
}

/// <summary>
/// The rules for what the organization may say about the settings, written once and tested without a database: a key must exist, a value must be one the registry accepts
/// (the same rules a person's own value follows, so what an organization can set is what a person can choose), a setting that is an accessibility setting may be given a value but
/// not locked, and a setting that has no value and is not locked says nothing and is not kept.
/// </summary>
public static class AppearancePolicyRules
{
    public static PolicyCheck Check(IReadOnlyDictionary<string, PolicyInput?> submitted)
    {
        var accepted = new SortedDictionary<string, PolicyEntry>(StringComparer.Ordinal);
        var problems = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var notLockable = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var (key, input) in submitted)
        {
            if (!PreferenceRegistry.TryGet(key, out var definition))
            {
                problems[key] = PreferenceRegistry.UnknownKey;
                continue;
            }

            // An entry of null says nothing about the setting, like a setting that is not mentioned.
            if (input is null)
            {
                continue;
            }

            string? value = null;
            if (input.Value is { } element && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
            {
                value = element.ValueKind == JsonValueKind.String ? definition.Normalize(element.GetString()!) : null;
                if (value is null)
                {
                    problems[key] = definition.Requirement;
                    continue;
                }
            }

            // A default is only a starting point, and is allowed for every setting; a lock takes the choice away, and is not for the settings people need to make for themselves.
            if (input.Locked && !definition.Lockable)
            {
                notLockable[key] = PreferenceRegistry.NotLockable;
                continue;
            }

            if (value is not null || input.Locked)
            {
                accepted[key] = new PolicyEntry(value, input.Locked);
            }
        }

        return new PolicyCheck(accepted, problems, notLockable);
    }
}
