using CompanyERP.BuildingBlocks.Tests.TestSupport;
using CompanyERP.Common.Web.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Web;

public sealed class CorrelationIdTests
{
    private static void Pipeline(WebApplication app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.MapGet("/seen-by-handler", (HttpContext context) => context.Request.Headers["X-Correlation-Id"].ToString());
        app.MapGet("/from-context", (HttpContext context) => context.GetCorrelationId());
    }

    private static async Task<string> CorrelationIdFor(TestApp host, string? incoming)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/seen-by-handler");
        if (incoming is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", incoming);
        }

        var response = await host.Client.SendAsync(request, Ct);
        return response.Headers.GetValues("X-Correlation-Id").Single();
    }

    [Fact]
    public async Task A_missing_id_is_generated_and_returned()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var id = await CorrelationIdFor(host, incoming: null);

        id.Length.ShouldBe(32);
        id.ShouldMatch("^[0-9a-f]{32}$");
    }

    [Fact]
    public async Task A_well_formed_incoming_id_is_kept()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        (await CorrelationIdFor(host, "gateway-7f3a.01_x")).ShouldBe("gateway-7f3a.01_x");
    }

    [Theory]
    [InlineData("has spaces in it")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("line\\nbreak")]
    public async Task A_malformed_incoming_id_is_replaced(string incoming)
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var id = await CorrelationIdFor(host, incoming);

        id.ShouldNotBe(incoming);
        id.ShouldMatch("^[0-9a-f]{32}$");
    }

    [Fact]
    public async Task An_overlong_incoming_id_is_replaced()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var id = await CorrelationIdFor(host, new string('a', 65));

        id.ShouldMatch("^[0-9a-f]{32}$");
    }

    [Fact]
    public async Task The_request_header_is_normalised_so_a_reverse_proxy_forwards_the_same_id()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var response = await host.Client.GetAsync("/seen-by-handler", Ct);

        var forwarded = await response.Content.ReadAsStringAsync(Ct);
        forwarded.ShouldBe(response.Headers.GetValues("X-Correlation-Id").Single());
    }

    [Fact]
    public async Task Application_code_can_read_the_id_from_the_http_context()
    {
        await using var host = await TestApp.StartAsync(Pipeline);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/from-context");
        request.Headers.Add("X-Correlation-Id", "abc-123");

        var response = await host.Client.SendAsync(request, Ct);

        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("abc-123");
    }
}
