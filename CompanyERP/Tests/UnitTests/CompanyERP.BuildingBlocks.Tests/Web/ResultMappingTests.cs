using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using Asp.Versioning;
using CompanyERP.BuildingBlocks.Tests.TestSupport;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Hosting;
using CompanyERP.Common.Web.Http;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Web;

public sealed class EchoBody
{
    [Required]
    public string? Name { get; set; }

    public int Count { get; set; }
}

[ApiVersionNeutral]
[Route("results")]
public sealed class ResultsTestController : ErpControllerBase
{
    [HttpGet("ok")]
    public IActionResult Succeeds() => FromResult(Result.Success("fine"));

    [HttpGet("none")]
    public IActionResult SucceedsWithoutData() => FromResult(Result.Success());

    [HttpGet("{kind}")]
    public IActionResult Fails(string kind) => FromResult(Result.Failure(kind switch
    {
        "notfound" => Error.NotFound("company.not_found", "No such company."),
        "conflict" => Error.Conflict("company.duplicate", "Already exists."),
        "forbidden" => Error.Forbidden("company.forbidden", "Not allowed."),
        "unauthorized" => Error.Unauthorized("auth.required", "Sign in first."),
        "rule" => Error.BusinessRule("company.rule", "The rule forbids this."),
        "failure" => Error.Failure("company.failure", "It failed."),
        "validation" => Error.Validation(
            "company.invalid",
            "The company is invalid.",
            new Dictionary<string, string[]> { ["name"] = ["Name is required."], [""] = ["Check the form."] }),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    }));

    [HttpPost("echo")]
    public IActionResult Echo([FromBody] EchoBody body) => Ok(body);
}

public sealed class ResultMappingTests
{
    private static Task<TestApp> StartAsync() => TestApp.StartAsync(
        configure: app =>
        {
            app.UseMiddleware<CorrelationIdMiddleware>();
            app.UseExceptionHandler();
            app.UseStatusCodePages();
            app.MapControllers();
        },
        configureBuilder: builder =>
        {
            builder.Services.AddErpMvc(builder.Configuration, new ErpServiceInfo("test", "Test service"));
            builder.Services.AddControllers().AddApplicationPart(typeof(ResultsTestController).Assembly);
        },
        settings: new Dictionary<string, string?> { ["Internal:Port"] = "7201" });

    [Theory]
    [InlineData("notfound", 404, "company.not_found")]
    [InlineData("conflict", 409, "company.duplicate")]
    [InlineData("forbidden", 403, "company.forbidden")]
    [InlineData("unauthorized", 401, "auth.required")]
    [InlineData("rule", 422, "company.rule")]
    [InlineData("failure", 500, "company.failure")]
    public async Task A_failed_result_becomes_the_matching_problem_response(string kind, int status, string code)
    {
        await using var host = await StartAsync();

        var response = await host.Client.GetAsync($"/results/{kind}", Ct);

        ((int)response.StatusCode).ShouldBe(status);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var json = await response.ReadJsonAsync();
        json.StringProperty("code").ShouldBe(code);
        json.GetProperty("status").GetInt32().ShouldBe(status);
        json.StringProperty("correlationId").ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_validation_failure_lists_the_errors_per_field()
    {
        await using var host = await StartAsync();

        var response = await host.Client.GetAsync("/results/validation", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var json = await response.ReadJsonAsync();
        json.StringProperty("code").ShouldBe("company.invalid");
        var errors = json.GetProperty("errors");
        errors.GetProperty("name")[0].GetString().ShouldBe("Name is required.");
        errors.GetProperty(string.Empty)[0].GetString().ShouldBe("Check the form.");
    }

    [Fact]
    public async Task A_successful_result_with_data_is_a_200()
    {
        await using var host = await StartAsync();

        var response = await host.Client.GetAsync("/results/ok", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).GetString().ShouldBe("fine");
    }

    [Fact]
    public async Task A_successful_result_without_data_is_a_204()
    {
        await using var host = await StartAsync();

        var response = await host.Client.GetAsync("/results/none", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_body_of_the_wrong_shape_is_rejected_without_leaking_dotnet_type_names()
    {
        await using var host = await StartAsync();
        using var content = new StringContent("""{"name":"ok","count":"not-a-number"}""", System.Text.Encoding.UTF8, "application/json");

        var response = await host.Client.PostAsync("/results/echo", content, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync(Ct);
        body.ShouldNotContain("Int32", customMessage: body);
        var json = await response.ReadJsonAsync();
        json.StringProperty("code").ShouldBe("validation_failed");
        json.GetProperty("errors").GetProperty("count")[0].GetString().ShouldBe("The value is invalid.");
    }

    [Fact]
    public async Task A_missing_required_field_is_reported_under_its_camel_case_name()
    {
        await using var host = await StartAsync();

        var response = await host.Client.PostAsJsonAsync("/results/echo", new { count = 1 }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var json = await response.ReadJsonAsync();
        json.StringProperty("code").ShouldBe("validation_failed");
        json.GetProperty("errors").TryGetProperty("name", out _).ShouldBeTrue();
    }
}
