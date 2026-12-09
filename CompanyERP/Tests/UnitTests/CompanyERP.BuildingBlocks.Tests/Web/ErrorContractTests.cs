using System.Net;
using CompanyERP.BuildingBlocks.Tests.TestSupport;
using CompanyERP.Common.Web.Http;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Web;

public sealed class ErrorContractTests
{
    private static void Pipeline(WebApplication app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.MapGet("/boom", () => { throw new InvalidOperationException("sensitive internal detail"); });
        app.MapGet("/domain", () => { throw new DomainException("account.locked", "The account is locked."); });
        app.MapGet("/malformed", () => { throw new BadHttpRequestException("parser detail that must not leak", StatusCodes.Status400BadRequest); });
    }

    [Fact]
    public async Task An_unexpected_exception_becomes_a_generic_problem_without_internal_details()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var response = await host.Client.GetAsync("/boom", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");

        var body = await response.Content.ReadAsStringAsync(Ct);
        body.ShouldNotContain("sensitive internal detail");

        var json = await response.ReadJsonAsync();
        json.StringProperty("code").ShouldBe("internal_error");
        json.GetProperty("status").GetInt32().ShouldBe(500);
        json.StringProperty("correlationId").ShouldNotBeNullOrEmpty();
        json.StringProperty("traceId").ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Development_includes_the_exception_message_to_help_the_developer()
    {
        await using var host = await TestApp.StartAsync(Pipeline, environment: "Development");

        var response = await host.Client.GetAsync("/boom", Ct);

        (await response.ReadJsonAsync()).StringProperty("detail").ShouldBe("sensitive internal detail");
    }

    [Fact]
    public async Task A_domain_exception_is_reported_as_422_with_its_own_code_and_message()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var response = await host.Client.GetAsync("/domain", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var json = await response.ReadJsonAsync();
        json.StringProperty("code").ShouldBe("account.locked");
        json.StringProperty("detail").ShouldBe("The account is locked.");
    }

    [Fact]
    public async Task A_malformed_request_is_a_400_that_does_not_echo_parser_details()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var response = await host.Client.GetAsync("/malformed", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain("parser detail");
        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("bad_request");
    }

    [Fact]
    public async Task An_unknown_route_answers_with_a_problem_document_too()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var response = await host.Client.GetAsync("/no/such/route", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var json = await response.ReadJsonAsync();
        json.StringProperty("code").ShouldBe("not_found");
        json.StringProperty("correlationId").ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task The_correlation_id_survives_into_the_error_response_header_and_body()
    {
        await using var host = await TestApp.StartAsync(Pipeline);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/boom");
        request.Headers.Add("X-Correlation-Id", "trace-me-123");

        var response = await host.Client.SendAsync(request, Ct);

        response.Headers.GetValues("X-Correlation-Id").ShouldBe(["trace-me-123"]);
        (await response.ReadJsonAsync()).StringProperty("correlationId").ShouldBe("trace-me-123");
    }
}
