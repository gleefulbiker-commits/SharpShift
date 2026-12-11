using NUnit.Framework;
using SharpShift.Inventory.Core.Models;
using SharpShift.Inventory.Reporting;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SharpShift.Inventory.Tests;

public class ReportGeneratorTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    [Test]
    public async Task ReportGenerator_MarkdownCombined_WritesFile()
    {
        var root = CreateTempDirectory();
        try
        {
            var inventoryPath = Path.Combine(root, "inventory.json");
            var analysisPath = Path.Combine(root, "analysis.json");
            await File.WriteAllTextAsync(inventoryPath, JsonSerializer.Serialize(CreateSolutions(), JsonOptions));
            await File.WriteAllTextAsync(analysisPath, JsonSerializer.Serialize(CreateAnalysis(), JsonOptions));

            var generator = new ReportGenerator();
            var result = await generator.GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                Format = ReportFormat.Markdown,
                GenerateCombined = true,
                GeneratePerSolution = false,
                BaseFileName = "customer-report"
            });

            var file = Path.Combine(root, "customer-report.md");
            Assert.That(result.GeneratedFiles, Has.Member(file));
            Assert.That(File.Exists(file), Is.True);

            var text = await File.ReadAllTextAsync(file);
            Assert.That(text, Does.Contain("# SharpShift Modernization Report"));
            Assert.That(text, Does.Contain("## Executive Dashboard"));
            Assert.That(text, Does.Contain("Overall Risk:"));
            Assert.That(text, Does.Contain("| Solutions Not In Version Control | 1 |"));
            Assert.That(text, Does.Contain("### Scorecard"));
            Assert.That(text, Does.Contain("## Appendix A: Top Findings"));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_MarkdownPerSolution_WritesExpectedFiles()
    {
        var root = CreateTempDirectory();
        try
        {
            var inventoryPath = Path.Combine(root, "inventory.json");
            var analysisPath = Path.Combine(root, "analysis.json");
            var solutions = CreateSolutions();
            solutions.Add(new SolutionInventory
            {
                SolutionName = "Beta.Solution",
                SolutionPath = @"C:\repos\beta\Beta.Solution.sln",
                Projects =
                [
                    new ProjectInventory
                    {
                        ProjectName = "Beta.Library",
                        ProjectType = "Class Library",
                        Framework = ".NET 10.0",
                        ProjectPath = @"C:\repos\beta\Beta.Library\Beta.Library.csproj"
                    }
                ]
            });

            await File.WriteAllTextAsync(inventoryPath, JsonSerializer.Serialize(solutions, JsonOptions));
            await File.WriteAllTextAsync(analysisPath, JsonSerializer.Serialize(CreateAnalysis(), JsonOptions));

            var generator = new ReportGenerator();
            var result = await generator.GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                Format = ReportFormat.Markdown,
                GenerateCombined = false,
                GeneratePerSolution = true,
                BaseFileName = "customer-report"
            });

            var alphaFile = Path.Combine(root, "customer-report.AlphaSolution.md");
            var betaFile = Path.Combine(root, "customer-report.Beta.Solution.md");
            Assert.That(result.GeneratedFiles, Has.Member(alphaFile));
            Assert.That(result.GeneratedFiles, Has.Member(betaFile));
            Assert.That(File.Exists(alphaFile), Is.True);
            Assert.That(File.Exists(betaFile), Is.True);

            var alphaText = await File.ReadAllTextAsync(alphaFile);
            Assert.That(alphaText, Does.Contain("## Executive Dashboard"));
            Assert.That(alphaText, Does.Contain("Overall Risk:"));
            Assert.That(alphaText, Does.Contain("Solution: AlphaSolution"));
            Assert.That(alphaText, Does.Contain("aggregated at estate level"));
            Assert.That(alphaText, Does.Not.Contain("Beta.Library"));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_PdfFormat_WritesCombinedAndPerSolution()
    {
        var root = CreateTempDirectory();
        try
        {
            var inventoryPath = Path.Combine(root, "inventory.json");
            var analysisPath = Path.Combine(root, "analysis.json");
            File.WriteAllText(inventoryPath, JsonSerializer.Serialize(CreateSolutions(), JsonOptions));
            File.WriteAllText(analysisPath, JsonSerializer.Serialize(CreateAnalysis(), JsonOptions));

            var generator = new ReportGenerator();
            var result = await generator.GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                Format = ReportFormat.Pdf,
                GenerateCombined = true,
                GeneratePerSolution = true
            });
            Assert.That(result.GeneratedFiles, Has.Count.EqualTo(2));
            foreach (var file in result.GeneratedFiles)
            {
                Assert.That(File.Exists(file), Is.True);
                var bytes = await File.ReadAllBytesAsync(file);
                Assert.That(System.Text.Encoding.ASCII.GetString(bytes, 0, 5), Is.EqualTo("%PDF-"));
                Assert.That(bytes.Length, Is.GreaterThan(5000));
                Assert.That(System.Text.RegularExpressions.Regex.Matches(
                    System.Text.Encoding.Latin1.GetString(bytes), @"/Type\s*/Page\b").Count, Is.GreaterThanOrEqualTo(8));
            }
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_MissingAnalysis_StillGeneratesWithWarnings()
    {
        var root = CreateTempDirectory();
        try
        {
            var inventoryPath = Path.Combine(root, "inventory.json");
            await File.WriteAllTextAsync(inventoryPath, JsonSerializer.Serialize(CreateSolutions(), JsonOptions));

            var generator = new ReportGenerator();
            var result = await generator.GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                Format = ReportFormat.Markdown,
                GenerateCombined = true,
                GeneratePerSolution = false,
                AnalysisFileName = "missing-analysis.json"
            });

            Assert.That(result.Warnings.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(result.GeneratedFiles.Count, Is.EqualTo(1));
            Assert.That(File.Exists(result.GeneratedFiles[0]), Is.True);
            var text = await File.ReadAllTextAsync(result.GeneratedFiles[0]);
            Assert.That(text, Does.Contain("Overall Risk: Unavailable"));
            Assert.That(text, Does.Contain("| Package Health | Unavailable |"));
            Assert.That(text, Does.Contain("Risk and dependency analysis is unavailable."));
            Assert.That(text, Does.Contain("Analysis-dependent actions are unavailable."));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_Markdown_FollowsPdfOrderAndPreservesScopeAndValues()
    {
        var root = CreateTempDirectory();
        try
        {
            var solutions = CreateSolutions();
            solutions[0].Projects[0].Framework = ".NET 6.0";
            solutions[0].Projects[0].ProjectName = "Alpha|<Web>";
            solutions[0].Projects.Add(new ProjectInventory { ProjectName = "Alpha.Second", Framework = ".NET 10.0", ProjectType = "Library" });
            solutions.Add(new SolutionInventory
            {
                SolutionName = "Beta",
                RepositoryUrl = "https://example.test/beta",
                Projects = [new ProjectInventory { ProjectName = "Beta.Project", Framework = ".NET 10.0", ProjectType = "Library" }]
            });
            var analysis = new ProjectAnalysisResult
            {
                RiskFindings =
                [
                    new RiskFinding { Category = "Z", Severity = RiskSeverity.Low, Description = "low | value" },
                    new RiskFinding { Category = "Dependency.Vulnerability", Severity = RiskSeverity.High, PackageId = "Pkg", Description = "high" },
                    new RiskFinding { Category = "Dependency.Vulnerability", Severity = RiskSeverity.Critical, PackageId = "Pkg", Description = "critical" },
                    new RiskFinding { Category = "Dependency.Deprecated", Severity = RiskSeverity.Medium, PackageId = "Old", Description = "deprecated" }
                ]
            };
            await File.WriteAllTextAsync(Path.Combine(root, "inventory.json"), JsonSerializer.Serialize(solutions, JsonOptions));
            await File.WriteAllTextAsync(Path.Combine(root, "analysis.json"), JsonSerializer.Serialize(analysis, JsonOptions));
            var result = await new ReportGenerator().GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                BaseFileName = "report",
                Format = ReportFormat.Markdown,
                GenerateCombined = true,
                GeneratePerSolution = true
            });
            Assert.That(result.GeneratedFiles, Has.Count.EqualTo(3));
            var combined = await File.ReadAllTextAsync(Path.Combine(root, "report.md"));
            var sections = new[] { "## Executive Dashboard", "## Action Plan", "## Estate Analysis", "## Appendix A:", "## Appendix B:", "## Appendix C:", "## Appendix D:", "## Appendix E:" };
            var offset = -1;
            foreach (var section in sections)
            {
                var next = combined.IndexOf(section, StringComparison.Ordinal);
                Assert.That(next, Is.GreaterThan(offset), section);
                offset = next;
            }
            Assert.That(combined, Does.Contain("| .NET 10.0 | 2 | 66.7% |"));
            Assert.That(combined, Does.Contain("| .NET 6.0 | 1 | 33.3% |"));
            Assert.That(combined, Does.Contain("- Remediate 2 packages with critical or high-severity vulnerabilities"));
            Assert.That(combined, Does.Contain("- Upgrade 1 out-of-support framework projects"));
            Assert.That(combined, Does.Contain("- Upgrade or remove 1 deprecated packages"));
            Assert.That(combined, Does.Contain("- Add 1 solutions to version control"));
            Assert.That(combined, Does.Contain("Alpha\\|&lt;Web&gt;"));
            Assert.That(combined, Does.Contain("low \\| value"));
            Assert.That(combined.IndexOf("| Dependency.Vulnerability | Critical |", StringComparison.Ordinal),
                Is.LessThan(combined.IndexOf("| Dependency.Vulnerability | High |", StringComparison.Ordinal)));
            Assert.That(combined, Does.Not.Contain("Overall Score:"));
            Assert.That(combined, Does.Not.Contain("| Project | Is SDK Style | Type | Framework | Is Legacy | Path |"));
            var alpha = await File.ReadAllTextAsync(Path.Combine(root, "report.AlphaSolution.md"));
            Assert.That(alpha, Does.Contain("project and solution metrics are scoped to this solution"));
            Assert.That(alpha, Does.Contain("| .NET 10.0 | 1 | 50% |"));
            Assert.That(alpha, Does.Contain("| Risk Findings | 4 |"));
            Assert.That(alpha, Does.Not.Contain("Beta.Project"));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_PdfPerSolution_MissingAnalysisAndEmptyInventory()
    {
        var root = CreateTempDirectory();
        try
        {
            var solutions = CreateSolutions();
            solutions.Add(new SolutionInventory { SolutionName = "Beta", Projects = [new ProjectInventory { ProjectName = "Beta.Project" }] });
            await File.WriteAllTextAsync(Path.Combine(root, "inventory.json"), JsonSerializer.Serialize(solutions, JsonOptions));
            var options = new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "missing.json",
                BaseFileName = "report",
                Format = ReportFormat.Pdf,
                GenerateCombined = true,
                GeneratePerSolution = true
            };
            var generator = new ReportGenerator();
            var result = await generator.GenerateAsync(options);
            Assert.That(result.GeneratedFiles, Has.Count.EqualTo(3));
            Assert.That(result.Warnings, Has.Count.EqualTo(1));
            Assert.That(result.GeneratedFiles, Has.Member(Path.Combine(root, "report.AlphaSolution.pdf")));
            Assert.That(result.GeneratedFiles, Has.Member(Path.Combine(root, "report.Beta.pdf")));
            await File.WriteAllTextAsync(Path.Combine(root, "inventory.json"), "[]");
            options.GenerateCombined = false;
            result = await generator.GenerateAsync(options);
            Assert.That(result.GeneratedFiles, Is.Empty);
            options.GenerateCombined = true;
            result = await generator.GenerateAsync(options);
            Assert.That(result.GeneratedFiles, Has.Count.EqualTo(1));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_Markdown_EmptyAnalysisAndInventoryHaveExplicitEmptyStates()
    {
        var root = CreateTempDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "inventory.json"), "[]");
            await File.WriteAllTextAsync(Path.Combine(root, "analysis.json"), JsonSerializer.Serialize(new ProjectAnalysisResult(), JsonOptions));
            var result = await new ReportGenerator().GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                BaseFileName = "empty",
                Format = ReportFormat.Markdown,
                GenerateCombined = true,
                GeneratePerSolution = true
            });
            Assert.That(result.GeneratedFiles, Has.Count.EqualTo(1));
            var text = await File.ReadAllTextAsync(result.GeneratedFiles[0]);
            Assert.That(text, Does.Contain("### Framework Distribution" + Environment.NewLine + Environment.NewLine + "No data available."));
            Assert.That(text, Does.Contain("No dependency findings available."));
            Assert.That(text, Does.Contain("No dependency analysis data available."));
            Assert.That(text, Does.Contain("No risk findings data available."));
            Assert.That(text, Does.Not.Contain("Analysis-dependent actions are unavailable."));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [TestCase(ReportFormat.Markdown)]
    [TestCase(ReportFormat.Pdf)]
    public void ReportGenerator_Cancelled_DoesNotGenerateFiles(ReportFormat format)
    {
        var root = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(root, "inventory.json"), "[]");
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var options = new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "missing.json",
                BaseFileName = "cancelled",
                Format = format,
                GenerateCombined = true,
                GeneratePerSolution = true
            };
            Assert.CatchAsync<OperationCanceledException>(async () => await new ReportGenerator().GenerateAsync(options, cancellation.Token));
            Assert.That(Directory.GetFiles(root, "cancelled.*"), Is.Empty);
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_ExecutiveRiskDashboard_ComputesWeightedRiskFrameworkAndLegacyCounts()
    {
        var root = CreateTempDirectory();
        try
        {
            var sdkProjectPath = Path.Combine(root, "SdkProject.csproj");
            var legacyProjectPath = Path.Combine(root, "LegacyProject.csproj");

            await File.WriteAllTextAsync(sdkProjectPath, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            await File.WriteAllTextAsync(legacyProjectPath, "<Project><PropertyGroup><TargetFrameworkVersion>v4.8</TargetFrameworkVersion></PropertyGroup></Project>");

            var solutions = new List<SolutionInventory>
            {
                new()
                {
                    SolutionName = "RiskSolution",
                    SolutionPath = Path.Combine(root, "RiskSolution.sln"),
                    Projects =
                    [
                        new ProjectInventory
                        {
                            ProjectName = "SdkProject",
                            Framework = ".NET 7.0",
                            ProjectPath = sdkProjectPath
                        },
                        new ProjectInventory
                        {
                            ProjectName = "LegacyProject",
                            Framework = ".NET 6.0",
                            ProjectPath = legacyProjectPath
                        }
                    ]
                }
            };

            var analysis = new ProjectAnalysisResult
            {
                RiskFindings =
                [
                    new RiskFinding
                    {
                        Category = "Dependency.Vulnerability",
                        Severity = RiskSeverity.High,
                        Description = "High vulnerability",
                        Evidence = "CVE-1"
                    },
                    new RiskFinding
                    {
                        Category = "Dependency.Vulnerability",
                        Severity = RiskSeverity.Low,
                        Description = "Low vulnerability",
                        Evidence = "CVE-2"
                    },
                    new RiskFinding
                    {
                        Category = "Dependency.Deprecated",
                        Severity = RiskSeverity.Medium,
                        Description = "Deprecated package",
                        Evidence = "Pkg"
                    }
                ]
            };

            var inventoryPath = Path.Combine(root, "inventory.json");
            var analysisPath = Path.Combine(root, "analysis.json");
            await File.WriteAllTextAsync(inventoryPath, JsonSerializer.Serialize(solutions, JsonOptions));
            await File.WriteAllTextAsync(analysisPath, JsonSerializer.Serialize(analysis, JsonOptions));

            var generator = new ReportGenerator();
            var result = await generator.GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                Format = ReportFormat.Markdown,
                GenerateCombined = true,
                GeneratePerSolution = false,
                BaseFileName = "risk-dashboard"
            });

            var file = Path.Combine(root, "risk-dashboard.md");
            Assert.That(result.GeneratedFiles, Has.Member(file));

            var text = await File.ReadAllTextAsync(file);
            Assert.That(text, Does.Contain("Overall Risk: Medium"));
            Assert.That(text, Does.Contain("| High | 1 |"));
            Assert.That(text, Does.Contain("| Low | 1 |"));
            Assert.That(text, Does.Contain("- Upgrade 1 out-of-support framework projects"));
            Assert.That(text, Does.Contain("- Upgrade or remove 1 deprecated packages"));
            Assert.That(text, Does.Contain("| Legacy Framework Projects | 0 |"));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_ExecutiveRiskDashboard_HandlesUnknownFrameworkAndMissingProjectPath()
    {
        var root = CreateTempDirectory();
        try
        {
            var solutions = new List<SolutionInventory>
            {
                new()
                {
                    SolutionName = "UnknownSolution",
                    SolutionPath = Path.Combine(root, "UnknownSolution.sln"),
                    Projects =
                    [
                        new ProjectInventory
                        {
                            ProjectName = "UnknownProject",
                            Framework = "CustomFramework",
                            ProjectPath = Path.Combine(root, "missing.csproj")
                        }
                    ]
                }
            };

            var analysis = new ProjectAnalysisResult
            {
                RiskFindings =
                [
                    new RiskFinding
                    {
                        Category = "Dependency.Vulnerability",
                        Severity = RiskSeverity.Critical,
                        Description = "Critical vulnerability",
                        Evidence = "CVE-10"
                    }
                ]
            };

            var inventoryPath = Path.Combine(root, "inventory.json");
            var analysisPath = Path.Combine(root, "analysis.json");
            await File.WriteAllTextAsync(inventoryPath, JsonSerializer.Serialize(solutions, JsonOptions));
            await File.WriteAllTextAsync(analysisPath, JsonSerializer.Serialize(analysis, JsonOptions));

            var generator = new ReportGenerator();
            await generator.GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                Format = ReportFormat.Markdown,
                GenerateCombined = true,
                GeneratePerSolution = false,
                BaseFileName = "unknown-dashboard"
            });

            var text = await File.ReadAllTextAsync(Path.Combine(root, "unknown-dashboard.md"));
            Assert.That(text, Does.Contain("Overall Risk: Critical"));
            Assert.That(text, Does.Contain("| Legacy Framework Projects | 0 |"));
            Assert.That(text, Does.Not.Contain("- Upgrade 1 out-of-support framework projects"));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_TopFindings_DeduplicatesByPackageAndIncludesCvss()
    {
        var root = CreateTempDirectory();
        try
        {
            var projectPath = Path.Combine(root, "Alpha.Web.csproj");
            await File.WriteAllTextAsync(projectPath, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");

            var solutions = new List<SolutionInventory>
            {
                new()
                {
                    SolutionName = "AlphaSolution",
                    SolutionPath = Path.Combine(root, "AlphaSolution.sln"),
                    RepositoryUrl = "https://example.test/alpha",
                    Projects =
                    [
                        new ProjectInventory
                        {
                            ProjectName = "Alpha.Web",
                            Framework = ".NET 10.0",
                            ProjectPath = projectPath,
                            Dependencies =
                            [
                                new DependencyInventory
                                {
                                    Name = "Microsoft.AspNetCore.Authentication.Negotiate",
                                    DependencyType = "Package",
                                    Version = "10.0.0"
                                }
                            ]
                        }
                    ]
                }
            };

            var analysis = new ProjectAnalysisResult
            {
                Dependencies = new Dictionary<string, DependencySummary>
                {
                    ["Microsoft.AspNetCore.Authentication.Negotiate"] = new DependencySummary
                    {
                        Name = "Microsoft.AspNetCore.Authentication.Negotiate",
                        DependencyType = "Package",
                        TotalInstances = 1,
                        Version = new Dictionary<string, int>
                        {
                            ["10.0.0"] = 1
                        }
                    }
                },
                RiskFindings =
                [
                    new RiskFinding
                    {
                        Category = "Dependency.Vulnerability",
                        Severity = RiskSeverity.High,
                        PackageId = "Microsoft.AspNetCore.Authentication.Negotiate",
                        PackageVersion = "10.0.0",
                        AdvisoryId = "CVE-2026-47303",
                        CvssScore = 8.8,
                        Description = "Vulnerability 1"
                    },
                    new RiskFinding
                    {
                        Category = "Dependency.Vulnerability",
                        Severity = RiskSeverity.High,
                        PackageId = "Microsoft.AspNetCore.Authentication.Negotiate",
                        PackageVersion = "10.0.0",
                        AdvisoryId = "CVE-2026-47300",
                        CvssScore = 8.8,
                        Description = "Vulnerability 2"
                    },
                    new RiskFinding
                    {
                        Category = "Dependency.Vulnerability",
                        Severity = RiskSeverity.High,
                        PackageId = "Microsoft.AspNetCore.Authentication.Negotiate",
                        PackageVersion = "9.0.0",
                        AdvisoryId = "CVE-2026-70179",
                        CvssScore = 7.5,
                        Description = "Vulnerability 3"
                    }
                ]
            };

            var inventoryPath = Path.Combine(root, "inventory.json");
            var analysisPath = Path.Combine(root, "analysis.json");
            await File.WriteAllTextAsync(inventoryPath, JsonSerializer.Serialize(solutions, JsonOptions));
            await File.WriteAllTextAsync(analysisPath, JsonSerializer.Serialize(analysis, JsonOptions));

            var generator = new ReportGenerator();
            await generator.GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                Format = ReportFormat.Markdown,
                GenerateCombined = true,
                GeneratePerSolution = false,
                BaseFileName = "top-findings"
            });

            var text = await File.ReadAllTextAsync(Path.Combine(root, "top-findings.md"));
            Assert.That(text, Does.Contain("## Appendix A: Top Findings"));
            Assert.That(text, Does.Contain("### 1. Microsoft.AspNetCore.Authentication.Negotiate"));
            Assert.That(text, Does.Contain("- CVE-2026-47303 (CVSS 8.8)"));
            Assert.That(text, Does.Contain("- 9.0.0"));
            Assert.That(text, Does.Contain("- 10.0.0"));
            Assert.That(text, Does.Contain("### Scorecard"));
            Assert.That(text, Does.Not.Contain("Overall Score:"));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    [Test]
    public async Task ReportGenerator_TopFindings_LimitsOutputToTop10AndRendersPerSolutionScorecard()
    {
        var root = CreateTempDirectory();
        try
        {
            var projectPath = Path.Combine(root, "Alpha.Web.csproj");
            await File.WriteAllTextAsync(projectPath, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");

            var solutions = new List<SolutionInventory>
            {
                new()
                {
                    SolutionName = "AlphaSolution",
                    SolutionPath = Path.Combine(root, "AlphaSolution.sln"),
                    Projects =
                    [
                        new ProjectInventory
                        {
                            ProjectName = "Alpha.Web",
                            Framework = ".NET 10.0",
                            ProjectPath = projectPath,
                            Dependencies =
                            [
                                new DependencyInventory
                                {
                                    Name = "Package.1",
                                    DependencyType = "Package",
                                    Version = "1.0.0"
                                }
                            ]
                        }
                    ]
                }
            };

            var findings = new List<RiskFinding>();
            for (var i = 1; i <= 12; i++)
            {
                findings.Add(new RiskFinding
                {
                    Category = "Dependency.Vulnerability",
                    Severity = RiskSeverity.Medium,
                    PackageId = $"Package.{i}",
                    PackageVersion = "1.0.0",
                    AdvisoryId = $"CVE-2026-{40000 + i}",
                    CvssScore = 6.1,
                    Description = "Synthetic vulnerability"
                });
            }

            var analysis = new ProjectAnalysisResult
            {
                RiskFindings = findings
            };

            var inventoryPath = Path.Combine(root, "inventory.json");
            var analysisPath = Path.Combine(root, "analysis.json");
            await File.WriteAllTextAsync(inventoryPath, JsonSerializer.Serialize(solutions, JsonOptions));
            await File.WriteAllTextAsync(analysisPath, JsonSerializer.Serialize(analysis, JsonOptions));

            var generator = new ReportGenerator();
            await generator.GenerateAsync(new ReportOptions
            {
                InputDirectory = root,
                OutputDirectory = root,
                InventoryFileName = "inventory.json",
                AnalysisFileName = "analysis.json",
                Format = ReportFormat.Markdown,
                GenerateCombined = false,
                GeneratePerSolution = true,
                BaseFileName = "top-findings-per-solution"
            });

            var text = await File.ReadAllTextAsync(Path.Combine(root, "top-findings-per-solution.AlphaSolution.md"));
            Assert.That(text, Does.Contain("## Appendix A: Top Findings"));
            Assert.That(text, Does.Contain("### 10."));
            Assert.That(text, Does.Not.Contain("### 11."));
            Assert.That(text, Does.Contain("### Scorecard"));
            Assert.That(text, Does.Not.Contain("Overall Score:"));
        }
        finally
        {
            DeleteDirectory(root);
        }
    }

    private static List<SolutionInventory> CreateSolutions()
    {
        return
        [
            new SolutionInventory
            {
                SolutionName = "AlphaSolution",
                SolutionPath = @"C:\repos\alpha\AlphaSolution.sln",
                Summary = new Dictionary<string, object>
                {
                    ["projectCount"] = 1
                },
                Projects =
                [
                    new ProjectInventory
                    {
                        ProjectName = "Alpha.Web",
                        ProjectType = "Exe",
                        Framework = ".NET 10.0",
                        ProjectPath = @"C:\repos\alpha\Alpha.Web\Alpha.Web.csproj",
                        Dependencies =
                        [
                            new DependencyInventory
                            {
                                Name = "Newtonsoft.Json",
                                DependencyType = "Package",
                                Version = "13.0.3",
                                Source = "NuGet"
                            }
                        ]
                    }
                ]
            }
        ];
    }

    private static ProjectAnalysisResult CreateAnalysis()
    {
        return new ProjectAnalysisResult
        {
            Dependencies = new Dictionary<string, DependencySummary>
            {
                ["Newtonsoft.Json"] = new DependencySummary
                {
                    Name = "Newtonsoft.Json",
                    DependencyType = "Package",
                    Source = "NuGet",
                    TotalInstances = 1,
                    Version = new Dictionary<string, int>
                    {
                        ["13.0.3"] = 1
                    }
                }
            },
            RiskFindings =
            [
                new RiskFinding
                {
                    Category = "Reflection",
                    Severity = RiskSeverity.Medium,
                    Description = "Uses runtime activation.",
                    Evidence = "Alpha.Web/Program.cs"
                }
            ]
        };
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "SharpShiftTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteDirectory(string path)
    {
        if (!Directory.Exists(path))
            return;

        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch
        {
        }
    }
}
