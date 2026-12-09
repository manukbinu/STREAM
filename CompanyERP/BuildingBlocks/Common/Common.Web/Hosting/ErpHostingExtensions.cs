using Asp.Versioning;
using CompanyERP.Contracts.Security;
using CompanyERP.Common.Web.Errors;
using CompanyERP.Common.Web.Health;
using CompanyERP.Common.Web.Http;
using CompanyERP.Common.Web.Http.InternalApi;
using CompanyERP.Common.Web.OpenApi;
using CompanyERP.Common.Web.Security;
using CompanyERP.Observability;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Requests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Text.Json.Serialization;

namespace CompanyERP.Common.Web.Hosting;

/// <summary>
/// The shared host recipe. A service's <c>Program.cs</c> is: <c>AddErpDefaults</c>, its own registrations,
/// <c>UseErpServicePipeline</c>, <c>MapErpEndpoints</c>. The gateway uses the core pieces only.
/// </summary>
public static class ErpHostingExtensions
{
    /// <summary>Everything a backend service needs: logging, core services and the MVC/API stack.</summary>
    public static WebApplicationBuilder AddErpDefaults(this WebApplicationBuilder builder, ErpServiceInfo service)
    {
        builder.AddErpSerilog(service.Name);
        builder.Services.AddErpCore(builder.Configuration, service);
        builder.Services.AddErpMvc(builder.Configuration, service);
        return builder;
    }

    /// <summary>Services every host needs, with or without MVC: time, forwarded headers, error contract, health, headers.</summary>
    public static IServiceCollection AddErpCore(this IServiceCollection services, IConfiguration configuration, ErpServiceInfo service)
    {
        services.AddSingleton(service);
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddScoped<IRequestInfo, HttpRequestInfo>();
        services.AddScoped<HttpCurrentUser>();
        services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<HttpCurrentUser>());
        services.AddScoped<IActingUserScope>(provider => provider.GetRequiredService<HttpCurrentUser>());
        services.AddScoped<ICallerSecurity, HttpCallerSecurity>();
        services.AddErpForwardedHeaders(configuration);
        services.AddErpProblemDetails();
        services.AddErpHealthChecks();
        services.Configure<SecurityHeadersOptions>(configuration.GetSection(SecurityHeadersOptions.SectionName));
        return services;
    }

    /// <summary>Controllers, URL versioning, OpenAPI and the internal-endpoint options.</summary>
    public static IServiceCollection AddErpMvc(this IServiceCollection services, IConfiguration configuration, ErpServiceInfo service)
    {
        services.Configure<Microsoft.AspNetCore.Routing.RouteOptions>(options => options.LowercaseUrls = true);

        // Removing the plain-text string formatter makes a returned string a JSON string, so every response is JSON or a problem.
        services.AddControllers(options => options.OutputFormatters.RemoveType<StringOutputFormatter>())
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = InvalidModelStateResponse.Create);

        services.AddApiVersioning(options =>
            {
                options.DefaultApiVersion = new ApiVersion(1, 0);
                options.AssumeDefaultVersionWhenUnspecified = false;
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddMvc()
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            })
            .AddErpOpenApi(service.DisplayName);

        services.AddSingleton<IValidateOptions<InternalApiOptions>, InternalApiOptionsValidator>();
        services.AddOptions<InternalApiOptions>()
            .Bind(configuration.GetSection(InternalApiOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }

    /// <summary>
    /// The shared front of the pipeline, in order: forwarded headers, correlation id, exception handler, status-code
    /// pages, security headers, request logging.
    /// </summary>
    public static WebApplication UseErpCorePipeline(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseErpRequestLogging();
        return app;
    }

    /// <summary>Core pipeline, then the internal-surface guard, routing, and security (authentication, the permissions version header, authorization).</summary>
    /// <param name="beforeSecurity">Middleware that must run after routing but before authentication, such as a rate limiter.</param>
    public static WebApplication UseErpServicePipeline(this WebApplication app, Action<WebApplication>? beforeSecurity = null)
    {
        app.UseErpCorePipeline();
        app.UseMiddleware<InternalApiGuardMiddleware>();
        app.UseRouting();
        beforeSecurity?.Invoke(app);
        app.UseErpSecurity();
        return app;
    }

    public static WebApplication MapErpEndpoints(this WebApplication app)
    {
        app.MapControllers();
        app.MapErpHealthChecks();
        app.MapErpOpenApi();
        return app;
    }
}
