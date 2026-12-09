using System.Globalization;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Identity;
using Microsoft.AspNetCore.Http;

namespace CompanyERP.Common.Web.Security;

/// <summary>
/// The caller of the current request: read from the validated access token (user and session id) and the snapshot loaded with it (name).
/// Nothing here comes from the request body or headers. A flow that signs people in itself establishes who it has authenticated with
/// <see cref="ActAs"/>, after which the rows it writes and the events it records belong to that person.
/// </summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser, IActingUserScope
{
    private long? _actingUserId;
    private string? _actingUsername;

    public bool IsAuthenticated => UserId is not null;

    public long? UserId => _actingUserId ?? Claim(JwtDefaults.SubjectClaim);

    public string? Username => _actingUsername ?? (accessor.HttpContext?.Items[SecurityKeys.SnapshotItem] as SecuritySnapshot)?.Username;

    public long? SessionId => Claim(JwtDefaults.SessionClaim);

    public void ActAs(long userId, string username)
    {
        _actingUserId = userId;
        _actingUsername = username;
    }

    private long? Claim(string type) =>
        long.TryParse(accessor.HttpContext?.User.FindFirst(type)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
}
