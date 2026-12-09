using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Common.Web.Http;

public static class ForwardedHeadersSetup
{
    /// <summary>
    /// Trusts <c>X-Forwarded-*</c> headers only from loopback (the framework default) and from the addresses listed in
    /// <c>ForwardedHeaders:KnownProxies</c>. Without this every request would look like it came from the gateway and the
    /// real client IP in logs and activity records would be wrong; trusting every sender would let clients forge it.
    /// </summary>
    public static IServiceCollection AddErpForwardedHeaders(this IServiceCollection services, IConfiguration configuration)
    {
        // Parsed here, not inside the options callback, so a typo stops the host at startup instead of on the first request.
        var knownProxies = new List<IPAddress>();
        foreach (var proxy in configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
        {
            if (!IPAddress.TryParse(proxy, out var address))
            {
                throw new InvalidOperationException($"ForwardedHeaders:KnownProxies contains an invalid IP address: '{proxy}'.");
            }

            knownProxies.Add(address);
        }

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            options.ForwardLimit = 1;

            foreach (var address in knownProxies)
            {
                options.KnownProxies.Add(address);
            }
        });

        return services;
    }
}
