namespace CompanyERP.Administration.Domain.Preferences;

/// <summary>What the organization says about one setting: a value (or none) and whether people may change it.</summary>
public sealed record PolicyEntry(string? Value, bool Locked);

/// <summary>
/// How the interface looks to one person, worked out from the three layers, and the layers it came from.
/// </summary>
/// <param name="Values">
/// The effective value of every setting that has one, in key order. A setting nobody has said anything about, whose application default is none (a colour), is not in it:
/// the built-in colour shows.
/// </param>
/// <param name="Defaults">The organization's default of each setting that has one.</param>
/// <param name="Locked">The settings the organization has locked, in key order: people cannot change them.</param>
/// <param name="Own">What the person has chosen and the registry still stands behind, including a choice for a setting that was locked afterwards (it is kept, and not used).</param>
public sealed record EffectiveAppearance(
    IReadOnlyDictionary<string, string> Values,
    IReadOnlyDictionary<string, string> Defaults,
    IReadOnlyList<string> Locked,
    IReadOnlyDictionary<string, string> Own);

/// <summary>
/// The one place that decides what a person sees: the application's own default, then the organization's default, then the person's own choice, and a locked setting
/// is the organization's value (or the application's own default, when the organization gave none) whatever the person chose. A pure function of its inputs, so every
/// rule is tested without a database, and the endpoint, the lock check and the branding cannot disagree.
/// <para>
/// What the registry no longer stands behind is left out of every layer: a key that was retired, a choice that no longer exists. A locked setting whose value was
/// retired is still locked, and shows the application's default. A lock stored for a setting that cannot be locked (the accessibility settings: the text size and the effects level)
/// is ignored: the setting is never in <see cref="EffectiveAppearance.Locked"/>, and the person's choice is always theirs. (The organization's default for it still counts, as
/// the place a person starts.)
/// </para>
/// </summary>
public static class AppearanceResolver
{
    public static EffectiveAppearance Resolve(IReadOnlyDictionary<string, PolicyEntry> policy, IReadOnlyDictionary<string, string> own)
    {
        var organization = Sanitize(policy);
        var kept = PreferenceRegistry.Sanitize(own);

        var defaults = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var locked = new List<string>();
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var definition in PreferenceRegistry.Definitions)
        {
            var key = definition.Key;
            organization.TryGetValue(key, out var entry);

            if (entry?.Value is { } organizationValue)
            {
                defaults[key] = organizationValue;
            }

            string? effective;
            if (entry is { Locked: true })
            {
                locked.Add(key);
                effective = entry.Value ?? definition.SystemDefault;
            }
            else
            {
                effective = kept.TryGetValue(key, out var chosen) ? chosen : entry?.Value ?? definition.SystemDefault;
            }

            if (effective is not null)
            {
                values[key] = effective;
            }
        }

        // Definitions come in key order, so the locked list does too.
        return new EffectiveAppearance(values, defaults, locked, kept);
    }

    /// <summary>The keys the organization has locked, among the settings that exist and can be locked.</summary>
    public static IReadOnlySet<string> LockedKeys(IReadOnlyDictionary<string, PolicyEntry> policy) =>
        policy.Where(pair => pair.Value.Locked && PreferenceRegistry.TryGet(pair.Key, out var definition) && definition.Lockable).Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The policy as the registry still stands behind it, in key order: known keys only, a value that is no longer valid is no value (the lock stays), and a lock on a setting that cannot
    /// be locked is no lock (its value stays).
    /// </summary>
    public static IReadOnlyDictionary<string, PolicyEntry> Sanitize(IReadOnlyDictionary<string, PolicyEntry> policy)
    {
        var kept = new SortedDictionary<string, PolicyEntry>(StringComparer.Ordinal);

        foreach (var (key, entry) in policy)
        {
            if (!PreferenceRegistry.TryGet(key, out var definition))
            {
                continue;
            }

            var value = entry.Value is null ? null : definition.Normalize(entry.Value);
            var locked = entry.Locked && definition.Lockable;
            if (value is not null || locked)
            {
                kept[key] = new PolicyEntry(value, locked);
            }
        }

        return kept;
    }
}
