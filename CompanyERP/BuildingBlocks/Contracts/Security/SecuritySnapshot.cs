namespace CompanyERP.Contracts.Security;

/// <summary>
/// Everything a service needs to decide, for one signed-in user, whether a request may proceed: whether the account may act, which of its
/// sessions have been ended, and the flat codes of every permission it holds. Identity computes it with the one evaluator; the other services
/// ask for it, cache it, and drop it when the change feed says something changed. An access token carries none of this, which is why a change
/// takes effect within seconds instead of waiting for a token to expire.
/// </summary>
/// <param name="IsActive">The account exists, is active and is not the system identity. False means nothing is allowed.</param>
/// <param name="MustChangePassword">The person may do nothing but change their password (and see who they are, and sign out).</param>
/// <param name="Version">Changes whenever anything that affects this snapshot changes. Sent to the browser with every response, so it knows to refresh its menus.</param>
/// <param name="Permissions">The flat codes the user may use, sorted ordinally.</param>
/// <param name="RevokedSessionIds">Sessions of this user that were ended recently enough for an access token of theirs to still be unexpired.</param>
public sealed record SecuritySnapshot(
    long UserId,
    string Username,
    string DisplayName,
    bool IsActive,
    bool MustChangePassword,
    long Version,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<long> RevokedSessionIds)
{
    /// <summary>
    /// Where the person may work: the companies and branches they are assigned to. Checked beside the permissions on every request that names a company
    /// or branch, so a permission is never enough to reach another company's data.
    /// </summary>
    public OrgScope Scope { get; init; } = OrgScope.None;

    /// <summary>
    /// The ids of the roles the person holds that are switched on. Permissions say what a person may do; a role itself is what some work is addressed to (the role that approves RFQs), which a
    /// permission cannot say. An Identity that does not send them leaves the list empty, and nobody then holds any role: what asks for one fails closed.
    /// </summary>
    public IReadOnlyList<long> RoleIds { get; init; } = [];

    /// <summary>Whether the person holds the role, and it is switched on.</summary>
    public bool HoldsRole(long roleId) => RoleIds.Contains(roleId);

    /// <summary>Whether the user holds the permission. The list is sorted, so this is a binary search, not a scan.</summary>
    public bool Allows(string permission)
    {
        var low = 0;
        var high = Permissions.Count - 1;

        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            var comparison = string.CompareOrdinal(Permissions[middle], permission);
            if (comparison == 0)
            {
                return true;
            }

            if (comparison < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return false;
    }

    public bool IsSessionRevoked(long sessionId) => RevokedSessionIds.Contains(sessionId);
}

/// <summary>
/// What changed since a cursor. A service that polls it drops the cached snapshots of the users named, or all of them if <paramref name="Everyone"/>
/// (the permission catalog changed, or too much changed to list), and polls again from <paramref name="Cursor"/>.
/// </summary>
public sealed record AuthzChanges(long Cursor, bool Everyone, IReadOnlyList<long> UserIds);
