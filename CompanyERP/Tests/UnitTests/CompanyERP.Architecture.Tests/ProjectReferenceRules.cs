namespace CompanyERP.Architecture.Tests;

/// <summary>
/// The dependency graph is part of the architecture. These rules read the project files, so a forbidden reference fails
/// the build the moment it is added, even in a layer that has no code yet.
/// </summary>
public sealed class ProjectReferenceRules
{
    private static readonly string[] ServiceNames = ["Identity", "Administration", "Audit"];

    /// <summary>For every non-test project: exactly which projects it may reference. A new project must be added here.</summary>
    private static readonly Dictionary<string, string[]> AllowedReferences = BuildAllowedReferences();

    private static IEnumerable<ProjectInfo> ProductionProjects => SolutionFiles.Projects.Where(p => !p.IsTest);

    [Fact]
    public void Every_production_project_is_classified_in_the_rules()
    {
        var unclassified = ProductionProjects.Select(p => p.Name).Where(name => !AllowedReferences.ContainsKey(name)).ToList();

        unclassified.ShouldBeEmpty("Add the new project to AllowedReferences so its dependencies are governed.");
    }

    [Fact]
    public void Projects_reference_only_what_their_layer_allows()
    {
        var violations = ProductionProjects
            .Where(p => AllowedReferences.ContainsKey(p.Name))
            .SelectMany(p => p.ProjectReferences
                .Where(reference => !AllowedReferences[p.Name].Contains(reference))
                .Select(reference => $"{p.Name} -> {reference}"))
            .ToList();

        violations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Identity")]
    [InlineData("Administration")]
    [InlineData("Audit")]
    public void A_service_never_references_another_service(string service)
    {
        var others = ServiceNames.Where(name => name != service).ToArray();

        var violations = ProductionProjects
            .Where(p => p.Name.StartsWith($"CompanyERP.{service}.", StringComparison.Ordinal))
            .SelectMany(p => p.ProjectReferences
                .Where(reference => others.Any(other => reference.StartsWith($"CompanyERP.{other}.", StringComparison.Ordinal)))
                .Select(reference => $"{p.Name} -> {reference}"))
            .ToList();

        violations.ShouldBeEmpty("Services share only BuildingBlocks (Contracts for messages). Cross-service calls go over HTTP.");
    }

    [Fact]
    public void Domain_projects_are_pure()
    {
        var violations = ProductionProjects
            .Where(p => p.Name.EndsWith(".Domain", StringComparison.Ordinal))
            .Where(p => p.Packages.Count > 0 || p.FrameworkReferences.Count > 0)
            .Select(p => p.Name)
            .ToList();

        violations.ShouldBeEmpty("A domain project references nothing but the shared kernel: no packages, no framework.");
    }

    [Fact]
    public void Application_projects_do_not_depend_on_web_or_database_providers()
    {
        string[] forbiddenPrefixes = ["Microsoft.AspNetCore", "Npgsql", "Swashbuckle", "Asp.Versioning", "Yarp"];

        var applicationLayers = ProductionProjects.Where(p =>
            p.Name.EndsWith(".Application", StringComparison.Ordinal));

        var violations = applicationLayers
            .SelectMany(p => p.Packages
                .Where(package => forbiddenPrefixes.Any(prefix => package.Name.StartsWith(prefix, StringComparison.Ordinal)))
                .Select(package => $"{p.Name}: {package.Name}")
                .Concat(p.FrameworkReferences.Select(framework => $"{p.Name}: {framework}")))
            .ToList();

        violations.ShouldBeEmpty();
    }

    [Fact]
    public void Package_versions_are_managed_centrally()
    {
        var violations = SolutionFiles.Projects
            .SelectMany(p => p.Packages.Where(package => package.InlineVersion is not null).Select(package => $"{p.Name}: {package.Name}"))
            .ToList();

        violations.ShouldBeEmpty("Declare versions only in Directory.Packages.props.");
    }

    [Fact]
    public void Microsoft_packages_stay_on_the_dotnet_10_line()
    {
        var props = File.ReadAllText(Path.Combine(SolutionFiles.Root, "Directory.Packages.props"));
        var document = System.Xml.Linq.XDocument.Parse(props);

        string[] microsoftPrefixes = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Microsoft.Extensions"];

        var violations = document.Descendants("PackageVersion")
            .Select(e => (Name: (string)e.Attribute("Include")!, Version: (string)e.Attribute("Version")!))
            .Where(p => microsoftPrefixes.Any(prefix => p.Name.StartsWith(prefix, StringComparison.Ordinal)))
            .Where(p => !p.Name.StartsWith("Microsoft.Extensions.TimeProvider.Testing", StringComparison.Ordinal))
            .Where(p => !p.Version.StartsWith("10.", StringComparison.Ordinal))
            .Select(p => $"{p.Name} {p.Version}")
            .ToList();

        violations.ShouldBeEmpty(".NET 11 is already on NuGet; do not bump Microsoft packages past 10.x without an ADR.");
    }

    private static Dictionary<string, string[]> BuildAllowedReferences()
    {
        var rules = new Dictionary<string, string[]>
        {
            ["CompanyERP.SharedKernel"] = [],
            ["CompanyERP.Contracts"] = [],
            ["CompanyERP.Common.Application"] = ["CompanyERP.SharedKernel"],
            ["CompanyERP.Common.Infrastructure"] = ["CompanyERP.Common.Application", "CompanyERP.SharedKernel", "CompanyERP.Contracts"],
            ["CompanyERP.Observability"] = ["CompanyERP.Contracts"],
            ["CompanyERP.Common.Web"] = ["CompanyERP.SharedKernel", "CompanyERP.Contracts", "CompanyERP.Observability"],
            ["CompanyERP.Gateway"] = ["CompanyERP.Common.Web", "CompanyERP.Observability", "CompanyERP.Contracts", "CompanyERP.SharedKernel"],
            ["CompanyERP.DbMigrator"] = [.. ServiceNames.Select(service => $"CompanyERP.{service}.Infrastructure")],
        };

        foreach (var service in ServiceNames)
        {
            var prefix = $"CompanyERP.{service}";
            rules[$"{prefix}.Domain"] = ["CompanyERP.SharedKernel"];
            rules[$"{prefix}.Application"] = [$"{prefix}.Domain", "CompanyERP.Common.Application", "CompanyERP.SharedKernel", "CompanyERP.Contracts"];
            rules[$"{prefix}.Infrastructure"] = [$"{prefix}.Application", "CompanyERP.Common.Infrastructure"];
            rules[$"{prefix}.API"] =
            [
                $"{prefix}.Application", $"{prefix}.Infrastructure", "CompanyERP.Common.Web",
                "CompanyERP.Observability", "CompanyERP.Contracts", "CompanyERP.SharedKernel",
            ];
        }

        return rules;
    }
}
