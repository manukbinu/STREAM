using CompanyERP.Common.Web.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Common.Web.Errors;

public static class ProblemDetailsSetup
{
    /// <summary>
    /// One error contract for the whole platform: RFC 9457 problem details with a stable <c>code</c>, a
    /// <c>correlationId</c> and (for validation) per-field <c>errors</c>. Covers thrown exceptions, 4xx status pages
    /// and results returned by controllers.
    /// </summary>
    public static IServiceCollection AddErpProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = Customize);
        services.AddExceptionHandler<GlobalExceptionHandler>();
        return services;
    }

    private static void Customize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        var status = problem.Status ?? context.HttpContext.Response.StatusCode;

        problem.Extensions.TryAdd(ErpProblemKeys.Code, DefaultCode(status));

        var correlationId = context.HttpContext.GetCorrelationId();
        if (correlationId is not null)
        {
            problem.Extensions[ErpProblemKeys.CorrelationId] = correlationId;
        }
    }

    private static string DefaultCode(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "bad_request",
        StatusCodes.Status401Unauthorized => "unauthorized",
        StatusCodes.Status403Forbidden => "forbidden",
        StatusCodes.Status404NotFound => "not_found",
        StatusCodes.Status405MethodNotAllowed => "method_not_allowed",
        StatusCodes.Status409Conflict => "conflict",
        StatusCodes.Status415UnsupportedMediaType => "unsupported_media_type",
        StatusCodes.Status422UnprocessableEntity => "business_rule_violation",
        StatusCodes.Status429TooManyRequests => "rate_limited",
        StatusCodes.Status502BadGateway => "bad_gateway",
        StatusCodes.Status503ServiceUnavailable => "service_unavailable",
        StatusCodes.Status504GatewayTimeout => "gateway_timeout",
        >= 500 => "internal_error",
        _ => "error",
    };
}
