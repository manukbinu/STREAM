using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The gateway serving the built Angular application: the page and the files with their cache rules, the application's own addresses answered with the
/// page, the platform's own addresses and missing files answered with 404, and the policy the page is sent with. The build is a small stand-in in a
/// folder of its own, shaped like the real one (a page, a hashed script, a hashed style, an unhashed boot script and a font).
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class GatewaySpaTests(PlatformFixture platform) : IDisposable
{
    private const string Page = "<!doctype html><html><head><script src=\"theme-boot.js\"></script></head><body><erp-root></erp-root><script src=\"main-ABCD1234.js\" type=\"module\"></script></body></html>";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"erp-spa-{Guid.NewGuid():N}");

    private GatewayFactory Gateway(bool withBuild = true)
    {
        if (withBuild)
        {
            Directory.CreateDirectory(Path.Combine(_root, "media"));
            File.WriteAllText(Path.Combine(_root, "index.html"), Page);
            File.WriteAllText(Path.Combine(_root, "main-ABCD1234.js"), "console.log('main');");
            File.WriteAllText(Path.Combine(_root, "chunk-XYZ98765.js"), "console.log('chunk');");
            File.WriteAllText(Path.Combine(_root, "styles-QWER5678.css"), "body{margin:0}");
            File.WriteAllText(Path.Combine(_root, "theme-boot.js"), "document.documentElement.dataset.boot='1';");
            File.WriteAllBytes(Path.Combine(_root, "media", "inter-latin-wght-normal-HASH1234.woff2"), [0x77, 0x4F, 0x46, 0x32]);
            File.WriteAllText(Path.Combine(_root, "secret.txt"), "not part of a build, but it is a file: it is served like any other file of the folder");
        }

        return platform.CreateGateway(withBuild ? new Dictionary<string, string> { ["Spa:Root"] = _root } : null);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    public async Task The_page_is_served_at_the_root_and_is_never_kept_by_a_browser_without_asking(string path)
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe(Page);
        response.Headers.CacheControl!.NoCache.ShouldBeTrue("the page names the hashed files of this build: it must be asked for again every time");
    }

    [Theory]
    [InlineData("/login")]
    [InlineData("/administration/users")]
    [InlineData("/administration/users?view=7")]
    [InlineData("/settings/theme")]
    [InlineData("/a/route/that/the/application/does/not/have")]
    public async Task An_address_of_the_application_is_answered_with_the_page_so_that_a_reload_or_a_link_works(string path)
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe(Page);
        response.Headers.CacheControl!.NoCache.ShouldBeTrue();
    }

    [Theory]
    [InlineData("/main-ABCD1234.js", "text/javascript")]
    [InlineData("/chunk-XYZ98765.js", "text/javascript")]
    [InlineData("/styles-QWER5678.css", "text/css")]
    [InlineData("/media/inter-latin-wght-normal-HASH1234.woff2", "font/woff2")]
    public async Task A_file_the_build_names_by_its_content_is_kept_by_the_browser_for_ever(string path, string contentType)
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(contentType);
        response.Headers.CacheControl!.Public.ShouldBeTrue();
        response.Headers.CacheControl.MaxAge.ShouldBe(TimeSpan.FromDays(365));
        response.Headers.GetValues("Cache-Control").Single().ShouldContain("immutable");
    }

    [Fact]
    public async Task A_file_that_keeps_its_name_between_builds_is_asked_for_again_every_time()
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync("/theme-boot.js", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoCache.ShouldBeTrue();
        response.Headers.CacheControl.MaxAge.ShouldBeNull();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/login")]
    [InlineData("/main-ABCD1234.js")]
    public async Task What_the_browser_loads_comes_with_a_policy_that_allows_scripts_only_from_the_application_itself(string path)
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync(path, Ct);

        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        policy.ShouldContain("default-src 'self'");
        policy.ShouldContain("script-src 'self';");
        policy.ShouldNotContain("script-src 'self' 'unsafe-inline'");
        policy.ShouldNotContain("'unsafe-eval'");
        policy.ShouldContain("object-src blob:", Case.Sensitive, "a printed PDF is a blob address the page made, shown by the browser's PDF viewer in a new tab");
        policy.ShouldNotContain("object-src 'none'");
        policy.ShouldNotContain("object-src *");
        policy.ShouldNotContain("object-src 'self'");
        policy.ShouldContain("frame-ancestors 'none'");
        policy.ShouldContain("connect-src 'self'");
        policy.ShouldContain("img-src 'self' data: blob:", Case.Sensitive, "the upload control previews the chosen file from a blob address the page made");
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("X-Frame-Options").ShouldBe(["DENY"]);
        response.Headers.GetValues("Referrer-Policy").ShouldBe(["no-referrer"]);
    }

    [Theory]
    [InlineData("/api/v1/no/such/thing")]
    [InlineData("/api")]
    [InlineData("/internal/v1/anything")]
    [InlineData("/health/unknown")]
    [InlineData("/swagger/v1/swagger.json")]
    public async Task What_belongs_to_the_platform_is_never_answered_with_the_page(string path)
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (response.Content.Headers.ContentType?.MediaType ?? string.Empty).ShouldNotBe("text/html");
    }

    [Theory]
    [InlineData("/missing-script.js")]
    [InlineData("/assets/missing.png")]
    [InlineData("/main-NOTTHERE.js")]
    public async Task A_missing_file_is_a_404_and_not_the_page(string path)
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (response.Content.Headers.ContentType?.MediaType ?? string.Empty).ShouldNotBe("text/html");
    }

    [Theory]
    [InlineData("/../../etc/passwd")]
    [InlineData("/..%2f..%2fetc%2fpasswd")]
    [InlineData("/%2e%2e/%2e%2e/etc/passwd")]
    [InlineData("/media/..%5c..%5cindex.html.bak")]
    public async Task A_path_that_climbs_out_of_the_folder_gets_nothing_of_it(string path)
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync(path, Ct);
        var body = response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(Ct) : string.Empty;

        body.ShouldNotContain("root:", Case.Insensitive);
        body.ShouldNotContain("secret", Case.Insensitive);
        (response.StatusCode == HttpStatusCode.OK ? body : Page).ShouldBe(Page, "at most the page: never a file from outside the folder");
    }

    [Fact]
    public async Task A_folder_is_not_listed_and_a_post_to_an_address_of_the_application_is_not_answered_with_the_page()
    {
        await using var gateway = Gateway();
        using var client = gateway.CreateClient();

        using var folder = await client.GetAsync("/media/", Ct);
        using var post = await client.PostAsync("/administration/users", new StringContent("{}"), Ct);

        (await folder.Content.ReadAsStringAsync(Ct)).ShouldNotContain("inter-latin");
        post.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Loading_the_application_is_not_counted_against_the_limit_on_the_API()
    {
        await using var gateway = platform.CreateGateway(new Dictionary<string, string>
        {
            ["Spa:Root"] = PrepareBuild(),
            ["RateLimiting:Global:PermitLimit"] = "3",
            ["RateLimiting:Global:WindowSeconds"] = "60",
        });
        using var client = gateway.CreateClient();

        for (var load = 0; load < 12; load++)
        {
            (await client.GetAsync("/main-ABCD1234.js", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await client.GetAsync("/api/v1/system/identity/info", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Without_a_build_the_gateway_serves_no_pages_as_in_development()
    {
        await using var gateway = Gateway(withBuild: false);
        using var client = gateway.CreateClient();

        using var root = await client.GetAsync("/", Ct);
        using var route = await client.GetAsync("/login", Ct);
        using var api = await client.GetAsync("/api/v1/system/identity/info", Ct);

        root.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        route.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        api.StatusCode.ShouldBe(HttpStatusCode.OK, "the API is the gateway's own business whether or not it serves the application");
    }

    [Fact]
    public async Task A_folder_that_is_not_a_build_serves_nothing_here_and_stops_a_production_gateway_from_starting()
    {
        Directory.CreateDirectory(_root);
        await using var gateway = platform.CreateGateway(new Dictionary<string, string> { ["Spa:Root"] = _root });
        using var client = gateway.CreateClient();

        using var response = await client.GetAsync("/", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private string PrepareBuild()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "index.html"), Page);
        File.WriteAllText(Path.Combine(_root, "main-ABCD1234.js"), "console.log('main');");
        return _root;
    }
}
