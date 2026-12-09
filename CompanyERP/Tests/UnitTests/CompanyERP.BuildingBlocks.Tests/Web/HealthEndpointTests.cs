using System.Net;
using CompanyERP.BuildingBlocks.Tests.TestSupport;
using CompanyERP.Common.Web.Health;
using CompanyERP.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Web;

public sealed class HealthEndpointTests
{
    [Fact]
    public async Task Live_reports_healthy_with_the_check_breakdown()
    {
        await using var host = await TestApp.StartAsync(app => app.MapErpHealthChecks());

        var response = await host.Client.GetAsync("/health/live", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.ReadJsonAsync();
        json.StringProperty("status").ShouldBe("Healthy");
        json.GetProperty("checks")[0].StringProperty("name").ShouldBe("self");
    }

    [Fact]
    public async Task The_breakdown_can_be_withheld_from_callers_who_should_not_see_it()
    {
        await using var host = await TestApp.StartAsync(app => app.MapErpHealthChecks(includeDetails: _ => false));

        var json = await (await host.Client.GetAsync("/health/ready", Ct)).ReadJsonAsync();

        json.StringProperty("status").ShouldBe("Healthy");
        json.TryGetProperty("checks", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task A_failing_ready_check_answers_503_but_live_stays_healthy()
    {
        await using var host = await TestApp.StartAsync(
            app => app.MapErpHealthChecks(),
            builder => builder.Services.AddHealthChecks().AddCheck(
                "database",
                () => HealthCheckResult.Unhealthy("down", new InvalidOperationException("connection string with a secret")),
                tags: [HealthTags.Ready]));

        var ready = await host.Client.GetAsync("/health/ready", Ct);
        var live = await host.Client.GetAsync("/health/live", Ct);

        ready.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await ready.Content.ReadAsStringAsync(Ct)).ShouldNotContain("secret");
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
