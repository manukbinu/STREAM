using CompanyERP.Contracts;
using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace CompanyERP.Common.Web.Http;

/// <summary>
/// Gives every request a correlation id: it adopts a well-formed incoming <c>X-Correlation-Id</c> (so the id survives
/// the hop from the gateway to a service) or generates one. The id is written back to the request headers (so the
/// reverse proxy forwards it), to the response, and to every log line.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string ItemKey = "Erp.CorrelationId";

    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Resolve(context.Request.Headers[ErpHeaders.CorrelationId].ToString());

        context.Items[ItemKey] = correlationId;
        context.Request.Headers[ErpHeaders.CorrelationId] = correlationId;

        // OnStarting, not an immediate header: the exception handler clears response headers before writing its body.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ErpHeaders.CorrelationId] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context);
        }
    }

    private static string Resolve(string? incoming) =>
        IsWellFormed(incoming) ? incoming! : Guid.NewGuid().ToString("N");

    private static bool IsWellFormed(string? value) =>
        !string.IsNullOrEmpty(value)
        && value.Length <= MaxLength
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');
}

public static class HttpContextCorrelationExtensions
{
    /// <summary>The correlation id of the current request, or null before the middleware has run.</summary>
    public static string? GetCorrelationId(this HttpContext context) =>
        context.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out var value) ? value as string : null;
}
