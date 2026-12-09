using Microsoft.Extensions.Options;
using QuestPDF;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SharpShift.Inventory.Core.Models;
using SharpShift.Inventory.Core.Utilities;
using System.Data.Common;
using System.Runtime.CompilerServices;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace SharpShift.Inventory.Reporting;

internal sealed class PdfReportWriter : IReportWriter
{
 
    public ReportFormat Format => ReportFormat.Pdf;

    public async Task<IReadOnlyList<string>> WriteCombinedAsync(ReportData data, ReportOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);

        var outputPath = Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.pdf");

        QuestPDF.Settings.License = LicenseType.Evaluation;

        _ = await BuildCombinedPdf(data, options, cancellationToken);

        return [outputPath];
    }

    public async Task<IReadOnlyList<string>> WritePerSolutionAsync(ReportData data, ReportOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);

        var files = new List<string>();
        foreach (var solution in data.Solutions)
        {
            var safeName = ReportDataUtils.MakeSafeFileName(solution.SolutionName);
            var outputPath = Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.{safeName}.pdf");
            QuestPDF.Settings.License = LicenseType.Evaluation;

            Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(20));

                    page.Header()
                        .Text("Hello PDF!")
                        .SemiBold().FontSize(36).FontColor(Colors.Blue.Medium);

                    page.Content()
                        .PaddingVertical(1, Unit.Centimetre)
                        .Column(x =>
                        {
                            x.Spacing(20);

                            x.Item().Text(Placeholders.LoremIpsum());
                            x.Item().Image(Placeholders.Image(200, 100));
                        });

                    page.Footer()
                        .AlignCenter()
                        .Text(x =>
                        {
                            x.Span("Page ");
                            x.CurrentPageNumber();
                        });
                });
            })
            .GeneratePdf(outputPath);
        }

        return files;
    }

    private static async Task<Document> BuildCombinedPdf(ReportData data, ReportOptions options, CancellationToken cancellationToken = default)
    {
        var outputPath = Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.pdf");
        var projects = data.Solutions.SelectMany(s => s.Projects).ToList();
        var dashboard = ReportDataUtils.BuildExecutiveRiskAssessmentData(projects, data.Analysis);
        var topFindings = ReportDataUtils.BuildTopFindings(projects, data.Analysis);
        var scorecard = ReportDataUtils.BuildModernizationScorecard(data.Solutions, projects, data.Analysis);

        QuestPDF.Settings.License = LicenseType.Evaluation;

        var document = Document.Create(async container =>
        {
            await CreateTitlePage(container, data);
            await CreateExecutiveSummary(container, data, projects, dashboard, scorecard);
            await AddTopFindingsSection(container, data, topFindings, projects);
            AddOutOfSupportFrameworkProjects(container, dashboard);
            AddSolutions(container, data, scorecard);
            AddDependencySummary(container, data);
            AddRiskFindingsDetails(container, data);
        });
        document.GeneratePdf(outputPath);

        return document;
    }

    private static async Task<IDocumentContainer> CreateTitlePage(IDocumentContainer container, ReportData data)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(0.5f, Unit.Inch);
            page.MarginTop(1.0f, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));
            page.Header()
                .Text("SharpShift Modernization Report")
                .SemiBold().FontSize(36).FontColor(Colors.Blue.Medium);
            page.Content()
                .PaddingTop(0.5f, Unit.Inch)
                .Column(x =>
                {
                    x.Item().Text($"Created For: My Client").FontSize(18);
                    x.Item().PaddingTop(8).Text($"By: Kerry Loynd").FontSize(18);
                    x.Item().PaddingTop(8).Text($"Generated On: {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
                });
            page.Footer()
                .AlignCenter()
                .Text(x =>
                {
                    x.Span("Page ");
                    x.CurrentPageNumber();
                });
        });

        return container;
    }

    private static async Task<IDocumentContainer> CreateExecutiveSummary(
        IDocumentContainer container,
        ReportData data,
        List<ProjectInventory> projects,
        ReportDataUtils.ExecutiveRiskAssessmentData dashboard,
        ReportDataUtils.ModernizationScorecardData scorecard
        )
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(1, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));

            page.Header()
                .Text("Executive Summary")
                .SemiBold().FontSize(18);

            page.Content()
                .PaddingVertical(0.25f, Unit.Inch)
                .Column(column =>
                {
                    column.Item().PaddingLeft(8).Text($"- Solutions: {data.Solutions.Count}");
                    column.Item().PaddingLeft(8).Text($"- Projects: {projects.Count}");
                    column.Item().PaddingLeft(8).Text($"- Unique dependencies: {data.Analysis?.Dependencies.Count ?? 0}");
                    column.Item().PaddingLeft(8).Text($"- Dependency instances: {data.Analysis?.Dependencies.Values.Sum(d => d.TotalInstances) ?? 0}");
                    column.Item().PaddingLeft(8).Text($"- Risk findings: {data.Analysis?.RiskFindings.Count ?? 0}");
                    column.Item().Text("Note: Analysis findings are currently aggregated at estate level and may include findings outside any single solution.");
                    column.Item().PaddingTop(12).Text($"Overall Risk: {dashboard.OverallRisk}").SemiBold().FontSize(18);
                    column.Item().PaddingLeft(8).Text($"- Weighted Risk Score: {dashboard.WeightedRiskScore} (Weighted total is {ReportDataUtils.ComputeWeightedTotal(dashboard.Vulnerabilities)} across {ReportDataUtils.ComputeTotalFindings(dashboard.Vulnerabilities)} findings)");
                    column.Item().PaddingLeft(8).Text($"- Critical Vulnerabilities: {dashboard.Vulnerabilities.Critical}");
                    column.Item().PaddingLeft(8).Text($"- High Vulnerabilities: {dashboard.Vulnerabilities.High}");
                    column.Item().PaddingLeft(8).Text($"- Medium Vulnerabilities: {dashboard.Vulnerabilities.Medium}");
                    column.Item().PaddingLeft(8).Text($"- Low Vulnerabilities: {dashboard.Vulnerabilities.Low}");
                    column.Item().PaddingLeft(8).Text($"- Deprecated Packages: {dashboard.DeprecatedPackageFindings}");
                    column.Item().PaddingLeft(8).Text($"- Out-of-Support Frameworks: {dashboard.OutOfSupportFrameworkProjects.Count()} projects");
                    column.Item().PaddingLeft(8).Text($"- Legacy Project Files: {dashboard.LegacyProjectFiles} projects");
                    column.Item().PaddingLeft(8).Text($"- Solutions Not In Version Control: {data.Solutions.Count(s => string.IsNullOrWhiteSpace(s.RepositoryUrl))}");
                    column.Item().PaddingTop(16).Text("Recommended Priorities").SemiBold().FontSize(16);
                    BuildRecommendedPriorities(column, data.Analysis ?? new(), data.Solutions, projects);
                    AddModernizationScorecardSection(column, scorecard);
                });

            page.Footer()
                .AlignCenter()
                .Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                });
        });

        return container;
    }

    private static void AddModernizationScorecardSection(ColumnDescriptor column, ReportDataUtils.ModernizationScorecardData scorecard)
    {
        column.Item().PaddingTop(16).Text("Modernization Scorecard").SemiBold().FontSize(18);
        column.Item().Text("The Modernization Scorecard provides a high-level overview of the health and modernization status of the analyzed solutions and projects. Each area is scored on a scale from 0 to 100, with higher scores indicating better health and modernization practices.");

        column.Item().PaddingTop(16).Text($"Overall Score: {scorecard.OverallScore} / 100").FontSize(16);
        column.Item().PaddingTop(12).LineHorizontal(1f);

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(2); // Area
                columns.RelativeColumn(1); // Score
                columns.RelativeColumn(1); // Empty
            });

            table.Header(header =>
            {
                header.Cell().Text("Area").Bold().BackgroundColor(Color.FromHex("#D3D3D3"));
                header.Cell().AlignRight().Text("Score").Bold().BackgroundColor(Color.FromHex("#D3D3D3"));
            });

            table.Cell().Text("Framework Currency");
            table.Cell().PaddingLeft(4).AlignRight().Text(scorecard.FrameworkCurrency.ToString());
            table.Cell().Text(string.Empty);

            table.Cell().Text("Package Health");
            table.Cell().PaddingLeft(4).AlignRight().Text(scorecard.PackageHealth.ToString());
            table.Cell().Text(string.Empty);

            table.Cell().Text("Security Posture");
            table.Cell().PaddingLeft(4).AlignRight().Text(scorecard.SecurityPosture.ToString());
            table.Cell().Text(string.Empty);

            table.Cell().Text("Dependency Hygiene");
            table.Cell().PaddingLeft(4).AlignRight().Text(scorecard.DependencyHygiene.ToString());
            table.Cell().Text(string.Empty);

            table.Cell().Text("Repository Modernity");
            table.Cell().PaddingLeft(4).AlignRight().Text(scorecard.RepositoryModernity.ToString());
            table.Cell().Text(string.Empty);
        });
    }

    private static void BuildRecommendedPriorities(ColumnDescriptor column, ProjectAnalysisResult analysis, IEnumerable<SolutionInventory> solutions, List<ProjectInventory> projects)
    {
        int recommendationCount = 1;

        if (analysis?.RiskFindings.Count > 0)
        {
            var vulnerablePackages = analysis.RiskFindings
                .Where(r => string.Equals(r.Category, "Dependency.Vulnerability", StringComparison.OrdinalIgnoreCase)
                            && r.Severity.Equals(RiskSeverity.Critical))
                .Count();

            if (vulnerablePackages > 0)
            {
                column.Item().PaddingLeft(4).Text($"{recommendationCount}. Address packages with critical vulnerabilities: {vulnerablePackages}");
                recommendationCount++;
            }

            vulnerablePackages = analysis.RiskFindings
                .Where(r => string.Equals(r.Category, "Dependency.Vulnerability", StringComparison.OrdinalIgnoreCase)
                            && r.Severity.Equals(RiskSeverity.High))
                .Count();

            if (vulnerablePackages > 0)
            {
                column.Item().PaddingLeft(4).Text($"{recommendationCount}. Address packages with high vulnerabilities: {vulnerablePackages}");
                recommendationCount++;
            }

            var deprecatedPackages = analysis.RiskFindings
                .Where(r => string.Equals(r.Category, "Dependency.Deprecated", StringComparison.OrdinalIgnoreCase))
                .Count();

            if (deprecatedPackages > 0)
            {
                column.Item().PaddingLeft(4).Text($"{recommendationCount}. Upgrade or remove deprecated packages: {deprecatedPackages}");
                recommendationCount++;
            }
        }

        var outOfSupportProjects = projects
            .Where(p => ReportDataUtils.ClassifyFrameworkSupportStatus(p.Framework) == FrameworkSupportStatus.OutOfSupport)
            .Count();
        if (outOfSupportProjects > 0)
        {
            column.Item().PaddingLeft(4).Text($"{recommendationCount}. Upgrade Out-of-Support framework projects: {outOfSupportProjects}");
            recommendationCount++;
        }

        var solutionsWithoutVersionControl = solutions
            .Where(p => string.IsNullOrWhiteSpace(p.RepositoryUrl))
            .Count();
        if (solutionsWithoutVersionControl > 0)
        {
            column.Item().PaddingLeft(4).Text($"{recommendationCount}. Add solutions to version control: {solutionsWithoutVersionControl}");
            recommendationCount++;
        }
    }

    public static async Task AddTopFindingsSection(IDocumentContainer container, ReportData data, List<ReportDataUtils.TopFinding> findings, List<ProjectInventory> projects)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(1, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));
            page.Header()
                .Text("Appendix A: Top Findings")
                .SemiBold().FontSize(24);
            page.Content()
                .PaddingVertical(0.25f, Unit.Inch)
                .Column(x =>
                {
                    if (findings.Count == 0)
                    {
                        x.Item().PaddingLeft(4).Text("No dependency findings available.");
                        return;
                    }

                    for (var i = 0; i < findings.Count; i++)
                    {
                        var finding = findings[i];
                        x.Item().PaddingLeft(4).Text($"{i + 1}. {finding.PackageId}").SemiBold().FontSize(16);
                        x.Item().PaddingLeft(4).Text($"Affected Projects: {finding.AffectedProjects}");
                        x.Item().PaddingLeft(4).Text(string.Empty);
                        x.Item().PaddingLeft(4).Text("Affected Versions:");
                        if (finding.AffectedVersions.Count == 0)
                            x.Item().PaddingLeft(4).Text("- Unknown");
                        else
                        {
                            foreach (var version in finding.AffectedVersions)
                                x.Item().PaddingLeft(4).Text($"- {version}");
                        }

                        x.Item().PaddingLeft(4).Text(string.Empty);
                        x.Item().PaddingLeft(4).Text("Advisories:");
                        if (finding.Advisories.Count == 0)
                            x.Item().PaddingLeft(4).Text("- None");
                        else
                        {
                            foreach (var advisory in finding.Advisories)
                            {
                                var cvss = advisory.CvssScore.HasValue ? $" (CVSS {advisory.CvssScore.Value:0.0})" : string.Empty;
                                x.Item().PaddingLeft(4).Text($"- {advisory.AdvisoryId}{cvss}");
                            }
                        }

                        x.Item().PaddingLeft(4).Text(string.Empty);
                        x.Item().PaddingLeft(4).Text("Categories:");
                        foreach (var category in finding.Categories)
                            x.Item().PaddingLeft(4).Text($"- {category.Category}: {category.Count}");

                        x.Item().PaddingLeft(4).Text(string.Empty);
                        x.Item().PaddingLeft(4).Text("Recommendation:");
                        x.Item().PaddingLeft(4).Text(finding.Recommendation);
                        x.Item().PaddingLeft(4).Text(string.Empty);
                    }

                    AddFrameworkDistribution(x, data, projects);
                });
            page.Footer()
                .AlignCenter()
                .Text(x =>
                {
                    x.Span("Page ");
                    x.CurrentPageNumber();
                });
        });
    }

    private static void AddFrameworkDistribution(ColumnDescriptor column, ReportData data, List<ProjectInventory> projects)
    {
        column.Item().PaddingTop(16).PaddingBottom(16).Text("Framework Distribution").SemiBold().FontSize(18);
        foreach (var group in projects
                     .GroupBy(p => string.IsNullOrWhiteSpace(p.Framework) ? "Unknown" : p.Framework)
                     .OrderByDescending(g => g.Count())
                     .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            column.Item().PaddingLeft(4).Text($"- {group.Key}: {group.Count()}");
        }
        column.Item().PaddingTop(16).PaddingBottom(16).Text("Project Type Distribution").SemiBold().FontSize(18);
        foreach (var group in projects
                     .GroupBy(p => string.IsNullOrWhiteSpace(p.ProjectType) ? "Unknown" : p.ProjectType)
                     .OrderByDescending(g => g.Count())
                     .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            column.Item().PaddingLeft(4).Text($"- {group.Key}: {group.Count()}");
        }
        column.Item().PaddingTop(16).PaddingBottom(16).Text("Risk Severity Breakdown").SemiBold().FontSize(18);
        if (data.Analysis?.RiskFindings.Count > 0)
        {
            foreach (var group in data.Analysis.RiskFindings
                         .GroupBy(r => r.Severity)
                         .OrderByDescending(g => (int)g.Key))
            {
                column.Item().PaddingLeft(4).Text($"- {group.Key}: {group.Count()}");
            }
        }
        else
        {
            column.Item().PaddingLeft(4).Text("- No risk findings available.");
        }
        column.Item().PaddingTop(16).PaddingBottom(16).Text("Dependency Health Summary").SemiBold().FontSize(18);
        var deprecatedCount = data.Analysis?.RiskFindings.Count(r =>
            string.Equals(r.Category, "Dependency.Deprecated", StringComparison.OrdinalIgnoreCase)) ?? 0;
        var vulnerableCount = data.Analysis?.RiskFindings.Count(r =>
            string.Equals(r.Category, "Dependency.Vulnerability", StringComparison.OrdinalIgnoreCase)) ?? 0;
        column.Item().PaddingLeft(4).Text($"- Deprecated package findings: {deprecatedCount}");
        column.Item().PaddingLeft(4).Text($"- Vulnerability findings: {vulnerableCount}");
        column.Item().PaddingLeft(4).Text(string.Empty);
    }

    private static void AddOutOfSupportFrameworkProjects(IDocumentContainer container, ReportDataUtils.ExecutiveRiskAssessmentData dashboard)
    {
        container.Page(page => 
        {
            page.Size(PageSizes.Letter);
            page.Margin(1, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));
            page.Header()
                .Text("Appendix B: Out-of-Support Framework Projects")
                .SemiBold().FontSize(24);
            page.Content()
                .PaddingVertical(0.25f, Unit.Inch)
                .Column(column => 
                    {
                        foreach (var project in dashboard.OutOfSupportFrameworkProjects.OrderBy(p => p.ProjectName, StringComparer.OrdinalIgnoreCase))
                        {
                            column.Item().Text($"- {project.ProjectName} ({project.Framework})");
                        }
                    });
        });
    }

    private static void AddSolutions(IDocumentContainer container, ReportData data, ReportDataUtils.ModernizationScorecardData scorecard)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter.Landscape());
            page.Margin(0.5f, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));
            page.Header().Column(column =>
            {
                column.Item().ShowOnce()
                    .Text("Appendix C: All Inventoried Solutions")
                    .SemiBold().FontSize(24);

                column.Item().SkipOnce()
                    .Text("Appendix C: All Inventoried Solutions (cont'd)")
                    .SemiBold().FontSize(24);
            }); 
            page.Content()
                .PaddingVertical(0.25f, Unit.Inch)
                .Column(column =>
                {
                    foreach (var solution in data.Solutions.OrderBy(n => n.SolutionName, StringComparer.OrdinalIgnoreCase))
                    {
                        column.Item().PaddingVertical(16).Text($"{solution.SolutionName}").SemiBold().FontSize(16);
                        column.Item().PaddingLeft(4).Text($"- Path: {solution.SolutionPath}");
                        column.Item().PaddingLeft(4).Text($"- Projects: {solution.Projects.Count}");
                        if (solution.Summary.Count > 0)
                        {
                            column.Item().PaddingLeft(4).Text("- Summary:");
                            foreach (var kvp in solution.Summary.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                            {
                                column.Item().PaddingLeft(8).Text($"  - {kvp.Key}: {kvp.Value}");
                            }
                        }

                        column.Item().PaddingTop(12).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(1.0f); // Project
                                columns.RelativeColumn(0.75f); // Is SDK Style
                                columns.RelativeColumn(1.25f); // Type
                                columns.RelativeColumn(1.25f); // Framework
                                columns.RelativeColumn(0.75f); // Is Legacy
                                columns.RelativeColumn(1.25f); // Dependencies
                            });

                            table.Header(header =>
                            {
                                header.Cell().Text("Project ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                                header.Cell().AlignCenter().Text("Is SDK Style ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                                header.Cell().Text("Type ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                                header.Cell().Text("Framework ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                                header.Cell().AlignCenter().Text("Is Legacy ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                                header.Cell().Text("Dependencies").AlignRight().Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                            });

                            foreach (var project in solution.Projects.OrderBy(p => p.ProjectName, StringComparer.OrdinalIgnoreCase))
                            {
                                table.Cell().Text(project.ProjectName).FontSize(10);
                                table.Cell().Text(project.IsSdkStyle ? "Yes" : "No").AlignCenter().FontSize(10);
                                table.Cell().Text(project.ProjectType).FontSize(10);
                                table.Cell().Text(project.Framework).FontSize(10);
                                table.Cell().Text(project.IsLegacyProject ? "Yes" : "No").AlignCenter().FontSize(10);
                                table.Cell().Text(project.Dependencies.Count.ToString()).AlignRight().FontSize(10);
                            }
                        });
                    }
                });
            page.Footer()
                .AlignCenter()
                .Text(x =>
                {
                    x.Span("Page ");
                    x.CurrentPageNumber();
                });

        });
    }

    private static void AddDependencySummary(IDocumentContainer container, ReportData data)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter.Landscape());
            page.Margin(0.4f, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));
            page.Header().Column(column =>
            {
                column.Item().ShowOnce()
                    .Text("Appendix D: Dependency Summary")
                    .SemiBold().FontSize(24);

                column.Item().SkipOnce()
                    .Text("Appendix D: Dependency Summary (cont'd)")
                    .SemiBold().FontSize(24);
            });

            page.Content()
                .PaddingVertical(0.25f, Unit.Inch)
                .Column(column =>
                {
                    column.Item().PaddingTop(12).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3.0f);  // Name
                            columns.RelativeColumn(0.75f); // Type
                            columns.RelativeColumn(3.0f);  // Source
                            columns.RelativeColumn(1.0f);  // Instances
                            columns.RelativeColumn(1.25f); // Versions
                        });

                        table.Header(header =>
                        {
                            header.Cell().Text("Name ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                            header.Cell().AlignLeft().Text("Type ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                            header.Cell().Text("Source ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                            header.Cell().AlignCenter().Text("Instances ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                            header.Cell().AlignLeft().Text("Versions ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));

                        });

                        if(data.Analysis?.Dependencies.Count == 0)
                        {
                            table.Cell().ColumnSpan(5).Text("No dependency analysis data available.").FontSize(10);
                            return;
                        }

                        foreach (var dep in data.Analysis!.Dependencies.Values
                                     .OrderByDescending(d => d.TotalInstances)
                                     .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
                        {
                            table.Cell().Text(dep.Name).FontSize(10);
                            table.Cell().Text(dep.DependencyType).FontSize(10);
                            table.Cell().Text(dep.Source).FontSize(10);
                            table.Cell().Text(dep.TotalInstances.ToString()).AlignCenter().FontSize(10);
                            var versions = dep.Version is null || dep.Version.Count == 0
                                ? string.Empty
                                : string.Join(", ", dep.Version.OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase).Select(v => $"{v.Key} ({v.Value})"));
                            table.Cell().Text(versions).FontSize(10);
                        }
                    });
                });
            page.Footer()
                .AlignCenter()
                .Text(x =>
                {
                    x.Span("Page ");
                    x.CurrentPageNumber();
                });
        });
    }

    private static void AddRiskFindingsDetails(IDocumentContainer container, ReportData data)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter.Landscape());
            page.Margin(0.4f, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));
            page.Header().Column(column =>
            {
                column.Item().ShowOnce()
                    .Text("Appendix E: Risk Findings Details")
                    .SemiBold().FontSize(24);

                column.Item().SkipOnce()
                    .Text("Appendix E: Risk Findings Details (cont'd)")
                    .SemiBold().FontSize(24);
            });

            page.Content()
                .PaddingVertical(0.25f, Unit.Inch)
                .Column(column =>
                {
                    column.Item().PaddingTop(12).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(1.5f);  // Category
                            columns.RelativeColumn(1.0f);  // Severity  
                            columns.RelativeColumn(3.0f); // Description
                            columns.RelativeColumn(3.0f);  // Evidence
                        });

                        table.Header(header =>
                        {
                            header.Cell().Text("Category ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                            header.Cell().AlignLeft().Text("Severity ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                            header.Cell().Text("Description ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));
                            header.Cell().AlignCenter().Text("Evidence ").Bold().FontSize(11).BackgroundColor(Color.FromHex("#D3D3D3"));

                        });

                        if (data.Analysis?.RiskFindings.Count == 0)
                        {
                            table.Cell().ColumnSpan(4).Text("No risk findings data available.").FontSize(10);
                            return;
                        }

                        foreach (var finding in data.Analysis!.RiskFindings
                                     .OrderByDescending(f => f.Severity)
                                     .ThenBy(f => f.Category, StringComparer.OrdinalIgnoreCase))
                        {
                            table.Cell().Text(finding.Category).FontSize(10);
                            table.Cell().Text(finding.Severity.ToString()).FontSize(10);
                            table.Cell().Text(finding.Description).FontSize(10);
                            table.Cell().Text(finding.Evidence).AlignCenter().FontSize(10);
                        }
                    });
                });
            page.Footer()
                .AlignCenter()
                .Text(x =>
                {
                    x.Span("Page ");
                    x.CurrentPageNumber();
                });
        });
        //lines.Add("## Risk Findings Details");
        //lines.Add(string.Empty);
        //if (data.Analysis?.RiskFindings.Count > 0)
        //{
        //    lines.Add("| Category | Severity | Description | Evidence |");
        //    lines.Add("|---|---|---|---|");
        //    foreach (var finding in data.Analysis.RiskFindings)
        //    {
        //        lines.Add($"| {Escape(finding.Category)} | {Escape(finding.Severity.ToString())} | {Escape(finding.Description)} | {Escape(finding.Evidence)} |");
        //    }
        //}
        //else
        //{
        //    lines.Add("No risk findings available.");
        //}
    }

    private static async Task<Document> BuildPerSolutionPdf(ReportData data, ReportOptions options, string solutionName, CancellationToken cancellationToken = default)
    {
        var safeName = ReportDataUtils.MakeSafeFileName(solutionName);
        var outputPath = Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.{safeName}.pdf");
        QuestPDF.Settings.License = LicenseType.Evaluation;
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(2, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(12));
                page.Header()
                    .Text($"SharpShift Modernization Report - {solutionName}")
                    .SemiBold().FontSize(36).FontColor(Colors.Blue.Medium);
                page.Content()
                    .PaddingVertical((float)0.5, Unit.Inch)
                    .Column(x =>
                    {
                        x.Spacing((float)0.25);
                        x.Item().Text($"Generated: {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
                        x.Spacing((float)0.25);
                    });
                page.Footer()
                    .AlignCenter()
                    .Text(x =>
                    {
                        x.Span("Page ");
                        x.CurrentPageNumber();
                    });
            });
        });
        document.GeneratePdf(outputPath);
        return document;
    }
}
