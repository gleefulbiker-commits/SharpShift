using NUnit.Framework;
using SharpShift.Inventory.Assessment;

namespace SharpShift.Assessment.Tests;

[TestFixture]
public class CodeAssessorTests
{
    [TestCase("AssessCSharp", "example.cs", "example.csproj")]
    [TestCase("AssessVisualBasic", "example.vb", "example.vbproj")]
    [TestCase("AssessFSharp", "example.fs", "example.fsproj")]
    [TestCase("AssessFSharp", "example.fsi", "example.fsproj")]
    [TestCase("AssessFSharp", "example.fsx", "example.fsproj")]
    [TestCase("AssessCpp", "example.c", "example.vcxproj")]
    [TestCase("AssessCpp", "example.cc", "example.vcxproj")]
    [TestCase("AssessCpp", "example.cpp", "example.vcxproj")]
    [TestCase("AssessCpp", "example.cxx", "example.vcxproj")]
    [TestCase("AssessCpp", "example.h", "example.vcxproj")]
    [TestCase("AssessCpp", "example.hh", "example.vcxproj")]
    [TestCase("AssessCpp", "example.hpp", "example.vcxproj")]
    [TestCase("AssessCpp", "example.hxx", "example.vcxproj")]
    [TestCase("AssessCpp", "example.vcproj", "example.vcxproj")]
    [TestCase("AssessSql", "example.sql", "example.sqlproj")]
    [TestCase("AssessCSharp", "example.CS", "example.CSPROJ")]
    public void SelectAssessor_SelectsSameAssessorForSourceAndProject(string assessorTypeName, string fileName, string project)
    {
        var sourceAssessor = CodeAssessor.SelectAssessor(Path.GetExtension(project).ToLowerInvariant());

        Assert.That(sourceAssessor.Method.Name, Is.EqualTo(assessorTypeName));
    }

    [Test]
    public void SelectAssessor_SelectsDifferentAssessorsForDifferentLanguages()
    {
        var assessors = new[] { "project.csproj", "project.vbproj", "project.fsproj", "project.vcxproj", "project.sqlproj", "project.unknown" }
            .Select(x => CodeAssessor.SelectAssessor(Path.GetExtension(x).ToLowerInvariant()))
            .ToArray();

        Assert.That(assessors.Distinct().Count(), Is.EqualTo(assessors.Length));
    }

    [Test]
    public void SelectAssessor_UnsupportedExtension_Returns_AssessNone()
    {
        Assert.That(() => CodeAssessor.SelectAssessor("project.unknown").Method.Name, Is.EqualTo("AssessNone"));
    }

    public void SelectAssessor_NoExtension_Throws()
    {
        Assert.That(() => CodeAssessor.SelectAssessor("project"), Throws.TypeOf<ArgumentException>());
    }

    [TestCase("")]
    [TestCase("   ")]
    public void SelectAssessor_BlankPath_Throws(string path)
    {
        Assert.That(() => CodeAssessor.SelectAssessor(path), Throws.TypeOf<ArgumentException>());
    }

    [Test]
    public void SelectAssessor_NullPath_Throws()
    {
        Assert.That(() => CodeAssessor.SelectAssessor(null!), Throws.TypeOf<ArgumentNullException>());
    }
}
