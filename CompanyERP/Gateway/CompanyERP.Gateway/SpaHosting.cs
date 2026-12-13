using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Net.Http.Headers;

namespace CompanyERP.Gateway;

/// <summary>
/// Where the built Angular application is and the policy its pages are sent with. In production the browser gets the application and the API from one
/// origin (the cookie that renews a session is <c>SameSite=Strict</c> and the API checks the origin of every request that carries it), so the gateway
/// serves both; in development the Angular dev server does the first and proxies <c>/api</c> to the gateway.
/// </summary>
public sealed class SpaOptions
{
    public const string SectionName = "Spa";

    /// <summary>
    /// The folder the Angular build wrote (its <c>browser</c> folder). Empty: the gateway serves no pages. In Production a folder that does not exist
    /// stops the gateway from starting, because an application nobody can open is a deployment mistake to hear of at once.
    /// </summary>
    public string? Root { get; set; }

    /// <summary>
    /// Sent with the application's pages and files. Scripts only from the application itself (there is no inline script: the build does not inline
    /// critical styles, and the theme is applied by an external file). Styles may be inline because Angular adds each component's styles to the page
    /// as it is first used; a policy with a nonce per response would need the page to be made for each request, and it is not worth the cost while no
    /// script can be injected. Everything the application loads, pictures and fonts included, comes from its own origin (a picture may also be a `data:` or `blob:` address the page made itself: the upload control previews the file that was chosen). No plugins, except that an object may be a `blob:` address the page made itself: a printed list is a PDF the page fetched with its own session and opens in a new tab, and the browser's PDF viewer is an object of that tab (docs/adr/0052).
    /// </summary>
    public string ContentSecurityPolicy { get; set; } =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; "
        + "object-src blob:; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
}

public static partial class SpaHosting
{
    /// <summary>What the build names with a hash of the content: it never changes under the same name, so a browser may keep it for ever.</summary>
    [GeneratedRegex(@"^(main|chunk|styles|polyfills|scripts)-[^/]+\.(js|css)$", RegexOptions.CultureInvariant)]
    private static partial Regex HashedBuildFile();

    /// <summary>Paths that are the platform's and are never answered with the application, whatever they look like.</summary>
    private static readonly string[] PlatformPaths = ["/api", "/health", "/internal", "/swagger"];

    /// <summary>
    /// Serves the built application: its files with their cache rules, and <c>index.html</c> for every address a person can open in the browser (the
    /// application's own routes), so that a reload or a link to <c>/administration/users</c> works. An address with a file extension that is not a file
    /// is a 404 (a missing script must not come back as a page), and so is anything of the platform's own.
    /// </summary>
    public static WebApplication UseErpSpa(this WebApplication app)
    {
        var options = app.Configuration.GetSection(SpaOptions.SectionName).Get<SpaOptions>() ?? new SpaOptions();
        if (string.IsNullOrWhiteSpace(options.Root))
        {
            return app;
        }

        var root = Path.GetFullPath(options.Root);
        if (!Directory.Exists(root) || !File.Exists(Path.Combine(root, "index.html")))
        {
            if (app.Environment.IsProduction())
            {
                throw new InvalidOperationException($"Spa:Root is '{root}', which is not the folder of a built application (it has no index.html). Set it to the 'browser' folder of the Angular build.");
            }

            Log.NotABuild(app.Logger, root);
            return app;
        }

        var files = new PhysicalFileProvider(root);
        var types = new FileExtensionContentTypeProvider();

        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            ServeUnknownFileTypes = false,
            ContentTypeProvider = types,
            OnPrepareResponse = context => Prepare(context.Context, context.File.Name, options),
        });

        var index = files.GetFileInfo("index.html");
        app.MapFallback(async context =>
        {
            var path = context.Request.Path.Value ?? string.Empty;
            var isPlatform = PlatformPaths.Any(prefix => path.Equals(prefix, StringComparison.OrdinalIgnoreCase) || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));
            var isPageRequest = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);

            if (isPlatform || !isPageRequest || Path.HasExtension(path))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            Prepare(context, index.Name, options);
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.SendFileAsync(index, context.RequestAborted);
        });

        return app;
    }

    private static void Prepare(HttpContext context, string fileName, SpaOptions options)
    {
        var headers = context.Response.Headers;
        headers[HeaderNames.CacheControl] = HashedBuildFile().IsMatch(fileName) || context.Request.Path.StartsWithSegments("/media")
            ? "public, max-age=31536000, immutable"
            : "no-cache";
        headers[HeaderNames.ContentSecurityPolicy] = options.ContentSecurityPolicy;
    }
}

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Spa:Root '{Root}' is not the folder of a built application; no pages are served")]
    public static partial void NotABuild(ILogger logger, string root);
}
