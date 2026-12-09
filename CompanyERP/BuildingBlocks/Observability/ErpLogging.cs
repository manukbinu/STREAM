using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Formatting.Compact;

namespace CompanyERP.Observability;

public static class ErpLogging
{
    /// <summary>
    /// Runs a service's entry point behind a console-only bootstrap logger, so a failure while the host is starting
    /// (bad configuration, port in use) is logged instead of lost, and the log is flushed on exit.
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Top-level handler: log the fatal error, then exit non-zero.")]
    public static int Run(string serviceName, Action start)
    {
        Log.Logger = new LoggerConfiguration()
            .Enrich.WithProperty("Service", serviceName)
            .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
            .CreateLogger();

        var aborted = false;
        try
        {
            start();
            return 0;
        }
        catch (HostAbortedException)
        {
            // Raised on purpose by WebApplicationFactory and EF design-time tooling to stop the entry point once the host
            // is built. The host owns the logger then, so it must not be closed here.
            aborted = true;
            throw;
        }
        catch (Exception exception)
        {
            Log.Fatal(exception, "{Service} terminated unexpectedly", serviceName);
            return 1;
        }
        finally
        {
            if (!aborted)
            {
                Log.CloseAndFlush();
            }
        }
    }

    /// <summary>
    /// Structured logging: readable console output in Development, compact JSON elsewhere, minimum levels from the
    /// <c>Serilog</c> configuration section, and an optional rolling file (<c>FileLogging:Enabled</c>).
    /// </summary>
    public static WebApplicationBuilder AddErpSerilog(this WebApplicationBuilder builder, string serviceName)
    {
        builder.Host.UseSerilog((context, services, configuration) =>
        {
            configuration
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Service", serviceName)
                .Enrich.WithProperty("Environment", context.HostingEnvironment.EnvironmentName);

            if (context.HostingEnvironment.IsDevelopment())
            {
                configuration.WriteTo.Console(
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Service} {CorrelationId} {Message:lj}{NewLine}{Exception}",
                    formatProvider: CultureInfo.InvariantCulture);
            }
            else
            {
                configuration.WriteTo.Console(new RenderedCompactJsonFormatter());
            }

            if (context.Configuration.GetValue<bool>("FileLogging:Enabled"))
            {
                var directory = context.Configuration.GetValue<string>("FileLogging:Path") ?? "logs";
                configuration.WriteTo.File(
                    new RenderedCompactJsonFormatter(),
                    Path.Combine(directory, $"{serviceName}-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 14);
            }
        });

        return builder;
    }
}
