using CompanyERP.SharedKernel.Requests;
using Microsoft.AspNetCore.Http;

namespace CompanyERP.Common.Web.Http;

/// <summary>
/// The request facts an activity record needs, read from the current HTTP request. The IP address is the connection's address
/// <em>after</em> the forwarded-headers middleware has applied its trusted-proxy check, so a client cannot forge it.
/// </summary>
public sealed class HttpRequestInfo(IHttpContextAccessor accessor) : IRequestInfo
{
    private const int MaxUserAgentLength = 512;

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent
    {
        get
        {
            var value = accessor.HttpContext?.Request.Headers.UserAgent.ToString();
            return string.IsNullOrWhiteSpace(value) ? null : value.Length <= MaxUserAgentLength ? value : value[..MaxUserAgentLength];
        }
    }

    public string? RequestId => accessor.HttpContext?.TraceIdentifier;

    public string? CorrelationId => accessor.HttpContext?.GetCorrelationId();
}
