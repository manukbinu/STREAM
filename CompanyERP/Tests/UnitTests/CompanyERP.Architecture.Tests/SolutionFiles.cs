using System.Xml.Linq;

namespace CompanyERP.Architecture.Tests;

internal sealed record PackageRef(string Name, string? InlineVersion);

internal sealed record ProjectInfo(
    string Name,
    string Path,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<PackageRef> Packages,
    IReadOnlyList<string> FrameworkReferences)
{
    public bool IsTest =>
        Name.EndsWith("Tests", StringComparison.Ordinal)
        || Path.Contains($"{System.IO.Path.DirectorySeparatorChar}Tests{System.IO.Path.DirectorySeparatorChar}", StringComparison.Ordinal);
}

/// <summary>Reads the real solution and project files, so architecture rules hold even for layers that contain no code yet.</summary>
internal static class SolutionFiles
{
    public static string Root { get; } = FindRoot();

    public static IReadOnlyList<ProjectInfo> Projects { get; } = LoadProjects();

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CompanyERP.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException($"CompanyERP.slnx was not found above '{AppContext.BaseDirectory}'.");
    }

    private static List<ProjectInfo> LoadProjects()
    {
        var solution = XDocument.Load(Path.Combine(Root, "CompanyERP.slnx"));

        return solution
            .Descendants("Project")
            .Select(project => Parse(Path.Combine(Root, (string)project.Attribute("Path")!)))
            .ToList();
    }

    private static ProjectInfo Parse(string path)
    {
        var document = XDocument.Load(path);

        return new ProjectInfo(
            Path.GetFileNameWithoutExtension(path),
            path,
            document.Descendants("ProjectReference").Select(e => Path.GetFileNameWithoutExtension((string)e.Attribute("Include")!)).ToList(),
            document.Descendants("PackageReference").Select(e => new PackageRef((string)e.Attribute("Include")!, (string?)e.Attribute("Version"))).ToList(),
            document.Descendants("FrameworkReference").Select(e => (string)e.Attribute("Include")!).ToList());
    }
}
