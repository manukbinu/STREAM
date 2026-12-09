using CompanyERP.Contracts.Security;
using Microsoft.AspNetCore.Http;

namespace CompanyERP.Common.Web.Security;

/// <summary>The caller's snapshot, read from the request item that authentication filled in (nothing from the request body or headers).</summary>
internal sealed class HttpCallerSecurity(IHttpContextAccessor accessor) : ICallerSecurity
{
    public SecuritySnapshot? Snapshot => accessor.HttpContext?.Items[SecurityKeys.SnapshotItem] as SecuritySnapshot;
}
