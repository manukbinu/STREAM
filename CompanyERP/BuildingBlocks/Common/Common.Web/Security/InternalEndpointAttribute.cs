using Microsoft.AspNetCore.Authorization;

namespace CompanyERP.Common.Web.Security;

/// <summary>
/// Declares that an endpoint is part of the internal, service-to-service surface. It exists only on the loopback port and the internal-API-key
/// guard in front of the router already decides who may call it, so it takes no user token and no permission. It is anonymous in the sense of
/// ASP.NET Core authorization only; marking it says so on purpose, because every endpoint must declare its access rule.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class InternalEndpointAttribute : AllowAnonymousAttribute;
