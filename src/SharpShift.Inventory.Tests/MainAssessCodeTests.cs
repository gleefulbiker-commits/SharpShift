using System.Text.Json;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SharpShift.Assessment.Tests;

[TestFixture]
[NonParallelizable]
public class MainAssessCodeTests
{
    private static string ReadMainBody()
    {
        var source = File.ReadAllText(TestPaths.ProgramSourcePath);
        var start = source.IndexOf("Task<int> Main(", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), "Could not find Main in Program.cs.");

        var braceStart = source.IndexOf('{', start);
        var depth = 0;
        for (var i = braceStart; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0)
                return source.Substring(braceStart, i - braceStart + 1);
        }

        Assert.Fail("Could not parse the body of Main.");
        return string.Empty;
    }

    private static string? ExtractCatchBody(string mainBody, string exceptionType)
    {
        var match = Regex.Match(mainBody, @"catch\s*\(\s*" + Regex.Escape(exceptionType) + @"(\s+\w+)?\s*\)\s*\{");
        if (!match.Success)
            return null;

        var braceStart = match.Index + match.Length - 1;
        var depth = 0;
        for (var i = braceStart; i < mainBody.Length; i++)
        {
            if (mainBody[i] == '{') depth++;
            else if (mainBody[i] == '}' && --depth == 0)
                return mainBody.Substring(braceStart, i - braceStart + 1);
        }

        return null;
    }

    [Test]
    public void Main_SwitchExpression_HasAssessCodeCase()
    {
        var body = ReadMainBody();

        Assert.That(
            Regex.IsMatch(body, @"""assess-code""\s*=>\s*await\s+AssessCode\s*\(\s*args\s*,\s*provider\s*,\s*defaultInventoryFilename\s*,\s*defaultAssessmentFilename\s*,\s*logger\s*\)"),
            Is.True,
            "Main's switch expression should contain: \"assess-code\" => await AssessCode(args, provider, defaultInventoryFilename, defaultAssessmentFilename, logger)");
    }

    [Test]
    public void Main_HasArgumentExceptionCatchReturningFive()
    {
        var body = ReadMainBody();
        var catchBody = ExtractCatchBody(body, "ArgumentException");

        Assert.That(catchBody, Is.Not.Null, "Main should contain a catch (ArgumentException) block.");
        Assert.That(Regex.IsMatch(catchBody!, @"return\s+5\s*;"), Is.True, "The ArgumentException catch block should return 5.");
    }

    [Test]
    public void Main_ArgumentExceptionCatch_LogsBeforeReturning()
    {
        var body = ReadMainBody();
        var catchBody = ExtractCatchBody(body, "ArgumentException");
        Assert.That(catchBody, Is.Not.Null, "Main should contain a catch (ArgumentException) block.");

        var logIndex = Regex.Match(catchBody!, @"\blogger\s*\.\s*LogError\s*\(").Index;
        var returnIndex = Regex.Match(catchBody!, @"return\s+5\s*;").Index;

        Assert.That(Regex.IsMatch(catchBody!, @"\blogger\s*\.\s*LogError\s*\("), Is.True,
            "The ArgumentException catch block should log via the logger.");
        Assert.That(logIndex, Is.LessThan(returnIndex), "Logging should happen before returning 5.");
    }

    [Test]
    public void Main_ArgumentExceptionCatch_EnclosesSwitchExpression()
    {
        var body = ReadMainBody();
        var tryIndex = Regex.Match(body, @"\btry\s*\{").Index;
        var switchIndex = body.IndexOf("\"assess-code\"", StringComparison.Ordinal);
        var catchIndex = Regex.Match(body, @"catch\s*\(\s*ArgumentException").Index;

        Assert.That(switchIndex, Is.GreaterThan(tryIndex));
        Assert.That(catchIndex, Is.GreaterThan(switchIndex));
    }

    [Test]
    public async Task Main_AssessCodeCommand_WithValidInventory_ReturnsZero()
    {
        var originalDir = Directory.GetCurrentDirectory();
        var temp = Path.Combine(Path.GetTempPath(), "sharpshift-main-" + Path.GetRandomFileName());
        Directory.CreateDirectory(temp);
        File.WriteAllText(Path.Combine(temp, "inventory.json"), TestPaths.SampleInventoryJson);
        Directory.SetCurrentDirectory(temp);
        try
        {
            var result = await Program.Main(["assess-code", temp]);

            Assert.That(result, Is.EqualTo(0));
        }
        finally
        {
            Directory.SetCurrentDirectory(originalDir);
            Directory.Delete(temp, true);
        }
    }

    [Test]
    public void AppSettings_ContainsAnalysisAssessmentFilename()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(TestPaths.AppSettingsPath));

        Assert.That(doc.RootElement.TryGetProperty("AnalysisAssessmentFilename", out var value), Is.True,
            "appsettings.json should define AnalysisAssessmentFilename.");
        Assert.That(value.GetString(), Is.EqualTo("assessment-findings.json"));
    }

    [Test]
    public void AppSettings_ExistingKeysArePreserved()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(TestPaths.AppSettingsPath));

        Assert.That(doc.RootElement.GetProperty("OutputFilename").GetString(), Is.EqualTo("inventory.json"));
        Assert.That(doc.RootElement.GetProperty("AnalysisOutputFilename").GetString(), Is.EqualTo("analysis.json"));
    }
}
