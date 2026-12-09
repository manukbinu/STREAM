using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Requests;

namespace CompanyERP.Common.Infrastructure.Persistence;

/// <summary>No signed-in user: background work and anonymous requests. Rows are then stamped with the system identity.</summary>
public sealed class NullCurrentUser : ICurrentUser
{
    public bool IsAuthenticated => false;

    public long? UserId => null;

    public string? Username => null;

    public long? SessionId => null;
}

/// <summary>No HTTP request: background work.</summary>
public sealed class NullRequestInfo : IRequestInfo
{
    public string? IpAddress => null;

    public string? UserAgent => null;

    public string? RequestId => null;

    public string? CorrelationId => null;
}
