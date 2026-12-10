using CompanyERP.Identity.Domain.Users;

namespace CompanyERP.Identity.Application.Users;

/// <summary>
/// What the activity log says about a change of a person's roles: one entry against the person, with the roles they held before and after, by name and code. Written
/// the same way whether the change comes from the person's access page or from the people of a role, so the log reads alike either way.
/// </summary>
internal static class UserRoleRecords
{
    /// <param name="roles">Every role that exists, by id, so a role is named and not only numbered.</param>
    public static void Record(
        User user,
        IReadOnlyDictionary<long, (string Code, string Name)> roles,
        IReadOnlyCollection<long> added,
        IReadOnlyCollection<long> removed,
        IEnumerable<long> before,
        IEnumerable<long> after)
    {
        object Describe(IEnumerable<long> ids) => new
        {
            roles = ids.Where(roles.ContainsKey).Order().Select(id => new { id, code = roles[id].Code, name = roles[id].Name }).ToList(),
        };

        string Names(IEnumerable<long> ids) => string.Join(", ", ids.Where(roles.ContainsKey).Select(id => roles[id].Name));

        var parts = new List<string>();
        if (added.Count > 0)
        {
            parts.Add($"added {Names(added)}");
        }

        if (removed.Count > 0)
        {
            parts.Add($"removed {Names(removed)}");
        }

        user.RecordRoleChange($"Changed the roles of '{user.Username}' ({string.Join("; ", parts)})", Describe(before), Describe(after));
    }
}
