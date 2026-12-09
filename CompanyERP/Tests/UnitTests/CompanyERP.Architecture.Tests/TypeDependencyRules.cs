using System.Reflection;
using NetArchTest.Rules;

namespace CompanyERP.Architecture.Tests;

/// <summary>Rules on the code itself (type-level dependencies). They start meaningful the moment a layer gets its first class.</summary>
public sealed class TypeDependencyRules
{
    public static TheoryData<string> Services => ["Identity", "Administration", "Audit"];

    [Theory]
    [MemberData(nameof(Services))]
    public void Domain_does_not_depend_on_outer_layers_or_frameworks(string service)
    {
        var result = Types.InAssembly(Load($"CompanyERP.{service}.Domain"))
            .ShouldNot()
            .HaveDependencyOnAny(
                $"CompanyERP.{service}.Application",
                $"CompanyERP.{service}.Infrastructure",
                $"CompanyERP.{service}.API",
                "Microsoft.AspNetCore",
                "Microsoft.EntityFrameworkCore",
                "Npgsql")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(Services))]
    public void Application_does_not_depend_on_infrastructure_or_api(string service)
    {
        var result = Types.InAssembly(Load($"CompanyERP.{service}.Application"))
            .ShouldNot()
            .HaveDependencyOnAny(
                $"CompanyERP.{service}.Infrastructure",
                $"CompanyERP.{service}.API",
                "Microsoft.AspNetCore",
                "Npgsql")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(Services))]
    public void Infrastructure_does_not_depend_on_the_api_layer(string service)
    {
        var result = Types.InAssembly(Load($"CompanyERP.{service}.Infrastructure"))
            .ShouldNot()
            .HaveDependencyOn($"CompanyERP.{service}.API")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Identity_core_makes_no_http_calls_to_other_services()
    {
        // Login and authorization must keep working when every other service is down.
        var result = Types.InAssemblies([Load("CompanyERP.Identity.Domain"), Load("CompanyERP.Identity.Application")])
            .ShouldNot()
            .HaveDependencyOn("System.Net.Http")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Contracts_depend_on_no_other_part_of_the_solution()
    {
        var result = Types.InAssembly(Load("CompanyERP.Contracts"))
            .ShouldNot()
            .HaveDependencyOnAny("CompanyERP.SharedKernel", "CompanyERP.Common", "CompanyERP.Identity", "CompanyERP.Administration", "CompanyERP.Audit")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Shared_kernel_and_common_application_are_free_of_web_and_database_dependencies()
    {
        var result = Types.InAssemblies([Load("CompanyERP.SharedKernel"), Load("CompanyERP.Common.Application")])
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    private static Assembly Load(string name) => Assembly.Load(name);

    private static string Describe(NetArchTest.Rules.TestResult result) =>
        result.IsSuccessful
            ? string.Empty
            : "Offending types: " + string.Join(", ", result.FailingTypeNames ?? []);
}
