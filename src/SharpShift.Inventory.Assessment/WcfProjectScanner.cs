using System.Xml.Linq;

namespace SharpShift.Inventory.Assessment;

/// <summary>Finds project-file WCF indicators and candidate C# source files without building projects.</summary>
public static class WcfProjectScanner
{
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static IReadOnlyList<string> FindReferences(string projectPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        var document = LoadProject(projectPath);
        return document.Descendants()
            .Where(item => item.Name.LocalName is "Reference" or "PackageReference")
            .SelectMany(item => item.Attributes().Where(attribute => attribute.Name.LocalName is "Include" or "Update"))
            .SelectMany(attribute => attribute.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(value => value.Split(',', 2)[0].Trim())
            .Where(name => name.Equals("System.ServiceModel", StringComparison.OrdinalIgnoreCase) ||
                           name.StartsWith("System.ServiceModel.", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<string> FindSourceFiles(string projectPath, Action<string> warning)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        ArgumentNullException.ThrowIfNull(warning);
        var fullProjectPath = Path.GetFullPath(projectPath);
        var projectDirectory = Path.GetDirectoryName(fullProjectPath)!;
        var document = LoadProject(fullProjectPath);
        var files = new HashSet<string>(PathComparer);

        void Visit(string directory)
        {
            if (!PathComparer.Equals(directory, projectDirectory) &&
                Directory.EnumerateFiles(directory, "*.*", SearchOption.TopDirectoryOnly).Any(file =>
                    Path.GetExtension(file).Equals(".csproj", StringComparison.OrdinalIgnoreCase) ||
                    Path.GetExtension(file).Equals(".vbproj", StringComparison.OrdinalIgnoreCase) ||
                    Path.GetExtension(file).Equals(".fsproj", StringComparison.OrdinalIgnoreCase) ||
                    Path.GetExtension(file).Equals(".vcxproj", StringComparison.OrdinalIgnoreCase)))
                return;

            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.TopDirectoryOnly))
                files.Add(Path.GetFullPath(file));
            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var name = Path.GetFileName(child);
                if (name.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
                    (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0)
                    continue;
                Visit(child);
            }
        }

        Visit(projectDirectory);
        foreach (var include in document.Descendants()
            .Where(item => item.Name.LocalName == "Compile")
            .Select(item => item.Attribute("Include")?.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            foreach (var value in include!.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (value.IndexOfAny(['*', '?', '$', '@', '%']) >= 0)
                {
                    warning($"Cannot resolve Compile Include '{value}' without MSBuild evaluation.");
                    continue;
                }
                var source = Path.GetFullPath(Path.Combine(projectDirectory,
                    value.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
                if (!source.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!File.Exists(source))
                    throw new FileNotFoundException($"Compile Include in project '{fullProjectPath}' was not found.", source);
                files.Add(source);
            }
        }
        return files.OrderBy(file => file, PathComparer).ToArray();
    }

    private static XDocument LoadProject(string projectPath)
    {
        var document = XDocument.Load(projectPath);
        if (document.Root?.Name.LocalName != "Project")
            throw new InvalidDataException($"Project file '{projectPath}' has no Project root element.");
        return document;
    }
}
