namespace SharpShift.Assessment.Tests;

internal static class TestPaths
{
    public static string FindRepoFile(params string[] relativeParts)
    {
        var relative = Path.Combine(relativeParts);
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException($"Could not locate '{relative}' above '{AppContext.BaseDirectory}'.");
    }

    public static string ProgramSourcePath => FindRepoFile("src", "SharpShift", "Program.cs");

    public static string AppSettingsPath => FindRepoFile("src", "SharpShift", "appsettings.json");

    public const string SampleInventoryJson = """
        [
          {
            "SolutionName": "Sample",
            "SolutionPath": "/tmp/sample/Sample.sln",
            "RepositoryUrl": "",
            "IsArchived": false,
            "Projects": [],
            "Summary": {}
          }
        ]
        """;
}
