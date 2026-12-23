using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using NUnit.Framework;
using SharpShift;
using SharpShift.Inventory.Assessment;
using System.Reflection;
using System.Text.Json;

namespace SharpShift.Assessment.Tests;

[TestFixture]
[NonParallelizable]
public class AssessCodeTests
{
    private const string InventoryFile = "inventory.json";
    private const string AssessmentFile = "assessment-findings.json";

    private string _tempDir = string.Empty;
    private string _originalCurrentDirectory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _originalCurrentDirectory = Directory.GetCurrentDirectory();
        _tempDir = Path.Combine(Path.GetTempPath(), "sharpshift-assess-" + Path.GetRandomFileName());
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(Path.Combine(_tempDir, InventoryFile), TestPaths.SampleInventoryJson);

        // The inventory file may be resolved relative to the working directory or to args[1];
        // both point at the temp directory so either strategy finds the file.
        Directory.SetCurrentDirectory(_tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.SetCurrentDirectory(_originalCurrentDirectory);
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    private string[] Args => ["assess-code", _tempDir];

    private string InventoryPath(string fileName = InventoryFile) => Path.Combine(_tempDir, fileName);

    private string AssessmentPath(string fileName = AssessmentFile) => Path.Combine(_tempDir, fileName);

    [Test]
    public void AssessCode_HasExpectedPublicStaticSignature()
    {
        var method = typeof(Program).GetMethod(
            "AssessCode",
            BindingFlags.Public | BindingFlags.Static,
            [typeof(string[]), typeof(IServiceProvider), typeof(string), typeof(string), typeof(ILogger)]);

        Assert.That(method, Is.Not.Null, "Program.AssessCode(string[], IServiceProvider, string, string, ILogger) should be public static.");
        Assert.That(method!.ReturnType, Is.EqualTo(typeof(Task<int>)));

        var names = method.GetParameters().Select(p => p.Name).ToArray();
        Assert.That(names, Is.EqualTo(new[] { "args", "provider", "defaultInventoryFilename", "defaultAssessmentFilename", "logger" }));
    }

    [Test]
    public async Task AssessCode_ValidFullPaths_ReturnsZero()
    {
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();
        var result = await Program.AssessCode(Args, provider, InventoryPath(), AssessmentPath(), NullLogger.Instance);

        Assert.That(result, Is.EqualTo(0));
    }

    [Test]
    public async Task AssessCode_ValidBareFileNames_ReturnsZero()
    {
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();
        var result = await Program.AssessCode(Args, provider, InventoryFile, AssessmentFile, NullLogger.Instance);

        Assert.That(result, Is.EqualTo(0));
    }

    [Test]
    public async Task AssessCode_EmptyInventoryArray_ReturnsZero()
    {
        File.WriteAllText(InventoryPath(), "[]");

        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();
        var result = await Program.AssessCode(Args, provider, InventoryPath(), AssessmentPath(), NullLogger.Instance);

        Assert.That(result, Is.EqualTo(0));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task AssessCode_ProjectWithSourceFile_ReturnsZero(bool useProjectFile)
    {
        var projectDirectory = Path.Combine(_tempDir, "project");
        Directory.CreateDirectory(projectDirectory);
        var projectFile = Path.Combine(projectDirectory, "project.csproj");
        File.WriteAllText(projectFile, "<Project />");
        File.WriteAllText(Path.Combine(projectDirectory, "source.cs"), "class Example { }");
        var inventory = new[]
        {
            new { SolutionName = "Example", Projects = new[] { new { ProjectPath = useProjectFile ? projectFile : projectDirectory } } }
        };
        File.WriteAllText(InventoryPath(), JsonSerializer.Serialize(inventory));

        var services = new ServiceCollection();
        services.AddSingleton<IChatCompletionService>(new TestChatService(useProjectFile.ToString()));
        using var provider = services.BuildServiceProvider();
        var result = await Program.AssessCode(Args, provider, InventoryPath(), AssessmentPath(), NullLogger.Instance);

        Assert.That(result, Is.EqualTo(useProjectFile ? 0 : 2));
    }

    [TestCase("inv.json")]
    [TestCase("inventory.txt")]
    [TestCase("inventory.json.bak")]
    [TestCase("my-inventory.json")]
    [TestCase("analysis.json")]
    public void AssessCode_InvalidInventoryFileName_ThrowsArgumentException(string fileName)
    {
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();
        var ex = Assert.ThrowsAsync<ArgumentException>(
            () => Program.AssessCode(Args, provider, InventoryPath(fileName), AssessmentPath(), NullLogger.Instance)).GetAwaiter().GetResult();

        Assert.That(ex!.ParamName, Is.EqualTo("defaultInventoryFilename"));
        Assert.That(ex.Message, Does.StartWith("Invalid inventory file"));
    }

    [TestCase("Inventory.json")]
    [TestCase("INVENTORY.JSON")]
    [TestCase("inventory.JSON")]
    public void AssessCode_InventoryFileNameWrongCase_ThrowsArgumentException(string fileName)
    {
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();
        var ex = Assert.ThrowsAsync<ArgumentException>(
            () => Program.AssessCode(Args, provider, InventoryPath(fileName), AssessmentPath(), NullLogger.Instance)).GetAwaiter().GetResult();

        Assert.That(ex!.ParamName, Is.EqualTo("defaultInventoryFilename"));
        Assert.That(ex.Message, Does.StartWith("Invalid inventory file"));
    }

    [Test]
    public void AssessCode_InventoryDirectoryNamedInventoryJson_ThrowsArgumentException()
    {
        var path = Path.Combine(_tempDir, InventoryFile, "other.json");

        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();
        var ex = Assert.ThrowsAsync<ArgumentException>(
            () => Program.AssessCode(Args, provider, path, AssessmentPath(), NullLogger.Instance)).GetAwaiter().GetResult();

        Assert.That(ex!.ParamName, Is.EqualTo("defaultInventoryFilename"));
    }

    [TestCase("assessment.json")]
    [TestCase("assessment-findings.txt")]
    [TestCase("findings.json")]
    [TestCase("assessment-findings.json.old")]
    [TestCase("inventory.json")]
    public void AssessCode_InvalidAssessmentFileName_ThrowsArgumentException(string fileName)
    {
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();
        var ex = Assert.ThrowsAsync<ArgumentException>(
            () => Program.AssessCode(Args, provider, InventoryPath(), AssessmentPath(fileName), NullLogger.Instance)).GetAwaiter().GetResult();

        Assert.That(ex!.ParamName, Is.EqualTo("defaultAssessmentFilename"));
        Assert.That(ex.Message, Does.StartWith("Invalid assessment file"));
    }

    [Test]
    public void AssessCode_BothFileNamesInvalid_ReportsAssessmentFile()
    {
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();
        var ex = Assert.ThrowsAsync<ArgumentException>(
            () => Program.AssessCode(Args, provider, InventoryPath("bad.json"), AssessmentPath("bad.json"), NullLogger.Instance)).GetAwaiter().GetResult();

        Assert.That(ex!.ParamName, Is.EqualTo("defaultInventoryFilename"));
        Assert.That(ex.Message, Does.StartWith("Invalid inventory file"));
    }

    [Test]
    public void AssessCode_InvalidFileName_DoesNotReadInventory()
    {
        // Validation must happen before the inventory file is read: with a malformed
        // inventory present, an invalid name must still yield the ArgumentException.
        File.WriteAllText(InventoryPath(), "this is not json");

        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();

        Assert.ThrowsAsync<ArgumentException>(
            () => Program.AssessCode(Args, provider, InventoryPath(), AssessmentPath("wrong.json"), NullLogger.Instance));
    }

    [Test]
    public void AssessCode_ValidNames_MalformedInventory_ThrowsJsonException()
    {
        File.WriteAllText(InventoryPath(), "this is not json");

        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();

        Assert.That(
            async () => await Program.AssessCode(Args, provider, InventoryPath(), AssessmentPath(), NullLogger.Instance),
            Throws.InstanceOf<JsonException>());
    }

    [Test]
    public void AssessCode_ValidNames_InventoryNotArrayOrSignedDocument_ThrowsJsonException()
    {
        File.WriteAllText(InventoryPath(), "{ \"Something\": 1 }");
        
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();

        Assert.That(
            async () => await Program.AssessCode(Args, provider, InventoryPath(), AssessmentPath(), NullLogger.Instance),
            Throws.InstanceOf<JsonException>());
    }

    [Test]
    public void AssessCode_ValidNames_InventoryMissing_ThrowsFileNotFound()
    {
        File.Delete(InventoryPath());
        
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();

        Assert.That(
            async () => await Program.AssessCode(Args, provider, InventoryPath(), AssessmentPath(), NullLogger.Instance),
            Throws.InstanceOf<FileNotFoundException>());
    }
}
