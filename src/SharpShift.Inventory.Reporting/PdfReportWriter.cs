using Microsoft.Extensions.Options;
using QuestPDF;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SharpShift.Inventory.Core.Models;
using SharpShift.Inventory.Core.Utilities;
using System.ComponentModel;
using System.Data.Common;
using System.Runtime.CompilerServices;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace SharpShift.Inventory.Reporting;

internal sealed class PdfReportWriter : IReportWriter
{
    private const string RedColorHex = "#FF0000";
    private const string YellowColorHex = "#FFFF00";
    private const string OrangeColorHex = "#FFA500";
    private const string GreenColorHex = "#00FF00";
    private const string BlackColorHex = "#000000";
    private const string LightGrayColorHex = "#D3D3D3";


    public ReportFormat Format => ReportFormat.Pdf;

    public Task<IReadOnlyList<string>> WriteCombinedAsync(ReportData data, ReportOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var outputPath = Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.pdf");

        QuestPDF.Settings.License = LicenseType.Evaluation;

        BuildCombinedPdf(data, options, cancellationToken);

        return Task.FromResult<IReadOnlyList<string>>([outputPath]);
    }

    public Task<IReadOnlyList<string>> WritePerSolutionAsync(ReportData data, ReportOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var files = new List<string>();
        foreach (var solution in data.Solutions)
        {
            var safeName = ReportDataUtils.MakeSafeFileName(solution.SolutionName);
            var outputPath = Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.{safeName}.pdf");
            var solutionData = new ReportData { Solutions = [solution], Analysis = data.Analysis };
            BuildCombinedPdf(solutionData, options, cancellationToken, outputPath, true);
            files.Add(outputPath);
        }

        return Task.FromResult<IReadOnlyList<string>>(files);
    }

    private static void BuildCombinedPdf(ReportData data, ReportOptions options, CancellationToken cancellationToken = default, string? destination = null, bool perSolution = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var outputPath = destination ?? Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.pdf");
        var projects = data.Solutions.SelectMany(s => s.Projects).ToList();
        var dashboard = ReportDataUtils.BuildExecutiveRiskAssessmentData(projects, data.Analysis);
        var topFindings = ReportDataUtils.BuildTopFindings(projects, data.Analysis);
        var scorecard = ReportDataUtils.BuildModernizationScorecard(data.Solutions, projects, data.Analysis);

        QuestPDF.Settings.License = LicenseType.Evaluation;

        var document = Document.Create(container =>
        {
            CreateTitlePage(container, data, projects, perSolution);
            CreateExecutiveDashboard(container, data, projects, dashboard, scorecard, perSolution);
            BuildRecommendedPriorities(container, data.Analysis, data.Solutions, projects);
            AddGraphsPage(container, data, projects);
            AddTopFindingsSection(container, data, topFindings, projects);
            AddOutOfSupportFrameworkProjects(container, dashboard);
            AddSolutions(container, data, scorecard);
            AddDependencySummary(container, data);
            AddRiskFindingsDetails(container, data);
        });
        document.GeneratePdf(outputPath);
    }

    private static void CreateTitlePage(
        IDocumentContainer container,
        ReportData data,
        List<ProjectInventory> projects,
        bool perSolution)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(0.5f, Unit.Inch);
            page.MarginTop(1.0f, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));
            page.Header().AlignCenter()
                .Text("SharpShift Modernization Report")
                .SemiBold().FontSize(36).FontColor(Colors.Blue.Medium);
            page.Content()
                .PaddingTop(0.5f, Unit.Inch)
                .Column(x =>
                {
                    x.Item().AlignCenter().Text($"Software Estate Modernization Assessment").FontSize(24);
                    x.Item().AlignCenter().Text($"Created For: My Client").FontSize(24);
                    if (perSolution)
                        x.Item().AlignCenter().Text($"Solution: {data.Solutions[0].SolutionName}").FontSize(18);
                    x.Item().PaddingTop(32).AlignLeft().Text($"{projects.Count} Projects Analyzed | {(data.Analysis is null ? "Unavailable" : data.Analysis.RiskFindings.Count)} Risk Findings | {(data.Analysis is null ? "Unavailable" : data.Analysis.Dependencies.Count)} Unique Dependencies").FontSize(18);
                    x.Item().PaddingTop(20).AlignLeft().Text($"Assessment Date: {DateTimeOffset.UtcNow:yyyy-MM-dd}").FontSize(16);
                    x.Item().PaddingTop(8).AlignLeft().Text($"AuthoredBy: Kerry Loynd").FontSize(16);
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

    private static void CreateExecutiveDashboard(
        IDocumentContainer container,
        ReportData data,
        List<ProjectInventory> projects,
        ReportDataUtils.ExecutiveRiskAssessmentData dashboard,
        ReportDataUtils.ModernizationScorecardData scorecard,
        bool perSolution
        )
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(1, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));

            page.Header()
                .Text("Executive Dashboard")
                .SemiBold().FontSize(18);

            page.Content()
                .PaddingVertical(0.25f, Unit.Inch)
                .Column(column =>
                {
                    column.Item().PaddingTop(16).Text("KPI Cards").SemiBold().FontSize(16);

                    column.Item().PaddingTop(16).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3); // Metric
                            columns.RelativeColumn(2); // Value
                        });

                        table.Header(header =>
                        {
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .PaddingLeft(4)
                                .Text("Metric")
                                .Bold()
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .PaddingLeft(4)
                                .Text("Value")
                                .Bold()
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                        });

                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text("Solutions");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(data.Solutions.Count.ToString());

                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text("Projects");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(projects.Count.ToString());

                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text("Risk Findings");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(data.Analysis is null ? "Unavailable" : data.Analysis.RiskFindings.Count.ToString());


                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text("Vulnerable Packages");
                        var (critical, high, medium, low) = dashboard.Vulnerabilities;
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(data.Analysis is null ? "Unavailable" : (critical + high + medium + low).ToString());
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(16)
                            .Text($"Critical");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(data.Analysis is null ? "Unavailable" : critical.ToString());
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(16)
                            .Text($"High");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(data.Analysis is null ? "Unavailable" : high.ToString());
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(16)
                            .Text($"Medium");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(data.Analysis is null ? "Unavailable" : medium.ToString());
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(16)
                            .Text($"Low");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(data.Analysis is null ? "Unavailable" : low.ToString());

                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .Text("Legacy Framework Projects");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(dashboard.LegacyProjectFiles.ToString());

                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text("Solutions Not In Version Control");
                        table.Cell()
                            .Border(1)
                            .BorderColor(Color.FromHex(BlackColorHex))
                            .PaddingLeft(4)
                            .Text(data.Solutions.Count(s => string.IsNullOrWhiteSpace(s.RepositoryUrl)).ToString());
                    });

                    column.Item().PaddingTop(16).Text(perSolution
                        ? "Note: Analysis findings and dependency metrics are aggregated at estate level and may include findings outside this solution; project and solution metrics are scoped to this solution."
                        : "Note: Analysis findings are currently aggregated at the estate level and may include findings outside any single solution.");

                    if (data.Analysis is null)
                        column.Item().PaddingTop(16).Text("Overall Risk: Unavailable (analysis data is unavailable).").SemiBold().FontSize(16);
                    else
                    {
                        column.Item()
                            .PaddingTop(16)
                            .Text($"Overall Risk: {dashboard.OverallRisk}")
                            .SemiBold()
                            .FontSize(16)
                            .BackgroundColor(Color.FromHex(GetOverallRiskLabelColor(dashboard.WeightedRiskScore)));
                        column.Item()
                            .PaddingTop(12)
                            .Text($"Weighted Risk Score: {dashboard.WeightedRiskScore} (Weighted total is {ReportDataUtils.ComputeWeightedTotal(dashboard.Vulnerabilities)} across {ReportDataUtils.ComputeTotalFindings(dashboard.Vulnerabilities)} findings)");
                    }



                    //column.Item().PaddingTop(12).Text($"Overall Risk: {dashboard.OverallRisk}").SemiBold().FontSize(18);
                    //column.Item().PaddingLeft(8).Text($"- Weighted Risk Score: {dashboard.WeightedRiskScore} (Weighted total is {ReportDataUtils.ComputeWeightedTotal(dashboard.Vulnerabilities)} across {ReportDataUtils.ComputeTotalFindings(dashboard.Vulnerabilities)} findings)");
                    //column.Item().PaddingLeft(8).Text($"- Critical Vulnerabilities: {dashboard.Vulnerabilities.Critical}");
                    //column.Item().PaddingLeft(8).Text($"- High Vulnerabilities: {dashboard.Vulnerabilities.High}");
                    //column.Item().PaddingLeft(8).Text($"- Medium Vulnerabilities: {dashboard.Vulnerabilities.Medium}");
                    //column.Item().PaddingLeft(8).Text($"- Low Vulnerabilities: {dashboard.Vulnerabilities.Low}");
                    //column.Item().PaddingLeft(8).Text($"- Deprecated Packages: {dashboard.DeprecatedPackageFindings}");
                    //column.Item().PaddingLeft(8).Text($"- Out-of-Support Frameworks: {dashboard.OutOfSupportFrameworkProjects.Count()} projects");
                    //column.Item().PaddingLeft(8).Text($"- Legacy Project Files: {dashboard.LegacyProjectFiles} projects");
                    //column.Item().PaddingLeft(8).Text($"- Solutions Not In Version Control: {data.Solutions.Count(s => string.IsNullOrWhiteSpace(s.RepositoryUrl))}");
                    //column.Item().PaddingTop(16).Text("Recommended Priorities").SemiBold().FontSize(16);
                    AddModernizationScorecardSection(column, scorecard, data.Analysis is not null);
                });

            page.Footer()
                .AlignCenter()
                .Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                });
        });

    }

    private static void AddModernizationScorecardSection(ColumnDescriptor column, ReportDataUtils.ModernizationScorecardData scorecard, bool hasAnalysis)
    {
        var scoreItems = new[]
        {
            ("Framework Currency", scorecard.FrameworkCurrency),
            ("Package Health", scorecard.PackageHealth),
            ("Security Posture", scorecard.SecurityPosture),
            ("Dependency Hygiene", scorecard.DependencyHygiene),
            ("Repository Modernity", scorecard.RepositoryModernity)
        };

        column.Item()
            .PaddingTop(16)
            .Text("Scorecard")
            .SemiBold()
            .FontSize(16);
        column.Item().PaddingTop(8).Column(cards =>
        {
            foreach (var (label, score) in scoreItems)
            {
                if (!hasAnalysis && label is "Package Health" or "Security Posture" or "Dependency Hygiene")
                {
                    cards.Item().PaddingBottom(8).Text($"{label}: Unavailable");
                    continue;
                }
                var value = Math.Clamp(score, 0, 100);
                var fillColor = value >= 80 ? "#4CAF50"
                    : value >= 50 ? "#FFC107"
                    : "#F44336";

                cards.Item()
                    .PaddingBottom(8)
                    .Border(1)
                    .BorderColor(Color.FromHex(LightGrayColorHex))
                    .CornerRadius(4)
                    .Padding(8)
                    .Row(row =>
                    {
                        row.RelativeItem(2).Text(label);

                        row.RelativeItem(3)
                            .PaddingLeft(8)
                            .PaddingRight(8)
                            .AlignMiddle()
                            .Row(bar =>
                            {
                                if (value == 0)
                                {
                                    bar.RelativeItem(100)
                                        .Height(10)
                                        .Background(Color.FromHex(fillColor));
                                    return;
                                }

                                if (value > 0)
                                    bar.RelativeItem(value)
                                        .Height(10)
                                        .Background(Color.FromHex(fillColor));

                                if (value < 100)
                                    bar.RelativeItem(100 - value)
                                        .Height(10)
                                        .Background(Color.FromHex(LightGrayColorHex));
                            });

                        row.ConstantItem(60)
                            .AlignRight()
                            .Text($"{value} / 100");
                    });
            }
        });
    }

    private static void AddActionPlan(ColumnDescriptor column, ProjectAnalysisResult analysis, IEnumerable<SolutionInventory> solutions, List<ProjectInventory> projects)
    {

    }

    private static void BuildRecommendedPriorities(IDocumentContainer container, ProjectAnalysisResult? analysis, IEnumerable<SolutionInventory> solutions, List<ProjectInventory> projects)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(1, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));

            page.Header()
                .Text("Action Plan")
                .SemiBold().FontSize(18);

            page.Content()
                .PaddingVertical(0.25f, Unit.Inch)
                .Column(column =>
                {

                    foreach (var group in ReportContent.BuildActionPlan(analysis, solutions, projects))
                    {
                        column.Item().PaddingTop(16).Text(group.Title).SemiBold().FontSize(16);
                        foreach (var item in group.Items)
                            column.Item().PaddingLeft(4).Text(item);
                        if (analysis is null && group.Title != "Strategic (90+ Days)")
                            column.Item().PaddingLeft(4).Text("Analysis-dependent actions are unavailable.");
                    }

                    //if (analysis?.RiskFindings.Count > 0)
                    //{
                    //    var vulnerablePackages = analysis.RiskFindings
                    //        .Where(r => string.Equals(r.Category, "Dependency.Vulnerability", StringComparison.OrdinalIgnoreCase)
                    //                    && r.Severity.Equals(RiskSeverity.Critical))
                    //        .Count();

                    //    if (vulnerablePackages > 0)
                    //    {
                    //        column.Item().PaddingLeft(4).Text($"{recommendationCount}. Address packages with critical vulnerabilities: {vulnerablePackages}");
                    //        recommendationCount++;
                    //    }

                    //    vulnerablePackages = analysis.RiskFindings
                    //        .Where(r => string.Equals(r.Category, "Dependency.Vulnerability", StringComparison.OrdinalIgnoreCase)
                    //                    && r.Severity.Equals(RiskSeverity.High))
                    //        .Count();

                    //    if (vulnerablePackages > 0)
                    //    {
                    //        column.Item().PaddingLeft(4).Text($"{recommendationCount}. Address packages with high vulnerabilities: {vulnerablePackages}");
                    //        recommendationCount++;
                    //    }

                    //    var deprecatedPackages = analysis.RiskFindings
                    //        .Where(r => string.Equals(r.Category, "Dependency.Deprecated", StringComparison.OrdinalIgnoreCase))
                    //        .Count();

                    //    if (deprecatedPackages > 0)
                    //    {
                    //        column.Item().PaddingLeft(4).Text($"{recommendationCount}. Upgrade or remove deprecated packages: {deprecatedPackages}");
                    //        recommendationCount++;
                    //    }
                    //}

                    //var outOfSupportProjects = projects
                    //    .Where(p => ReportDataUtils.ClassifyFrameworkSupportStatus(p.Framework) == FrameworkSupportStatus.OutOfSupport)
                    //    .Count();
                    //if (outOfSupportProjects > 0)
                    //{
                    //    column.Item().PaddingLeft(4).Text($"{recommendationCount}. Upgrade Out-of-Support framework projects: {outOfSupportProjects}");
                    //    recommendationCount++;
                    //}

                    //var solutionsWithoutVersionControl = solutions
                    //    .Where(p => string.IsNullOrWhiteSpace(p.RepositoryUrl))
                    //    .Count();
                    //if (solutionsWithoutVersionControl > 0)
                    //{
                    //    column.Item().PaddingLeft(4).Text($"{recommendationCount}. Add solutions to version control: {solutionsWithoutVersionControl}");
                    //    recommendationCount++;
                    //}
                });
        });
    }

    private static void AddTopFindingsSection(IDocumentContainer container, ReportData data, List<ReportDataUtils.TopFinding> findings, List<ProjectInventory> projects)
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
                        x.Item().PaddingLeft(4).Text(data.Analysis is null ? "Analysis data is unavailable." : "No dependency findings available.");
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

                    //AddFrameworkDistribution(x, data, projects);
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
                                header.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text("Project ")
                                    .Bold()
                                    .FontSize(11)
                                    .BackgroundColor(Color.FromHex(LightGrayColorHex));
                                header.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .AlignCenter()
                                    .Text("Is SDK Style ")
                                    .Bold()
                                    .FontSize(11)
                                    .BackgroundColor(Color.FromHex(LightGrayColorHex));
                                header.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text("Type ")
                                    .Bold()
                                    .FontSize(11)
                                    .BackgroundColor(Color.FromHex(LightGrayColorHex));
                                header.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text("Framework ")
                                    .Bold().FontSize(11)
                                    .BackgroundColor(Color.FromHex(LightGrayColorHex));
                                header.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .AlignCenter()
                                    .Text("Is Legacy ")
                                    .Bold()
                                    .FontSize(11).BackgroundColor(Color.FromHex(LightGrayColorHex));
                                header.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text("Dependencies")
                                    .AlignRight()
                                    .Bold()
                                    .FontSize(11)
                                    .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            });

                            foreach (var project in solution.Projects.OrderBy(p => p.ProjectName, StringComparer.OrdinalIgnoreCase))
                            {
                                table.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text(project.ProjectName)
                                    .FontSize(10);
                                table.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text(project.IsSdkStyle ? "Yes" : "No")
                                    .AlignCenter()
                                    .FontSize(10);
                                table.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text(project.ProjectType)
                                    .FontSize(10);
                                table.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text(project.Framework)
                                    .FontSize(10);
                                table.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text(project.IsLegacyProject ? "Yes" : "No")
                                    .AlignCenter()
                                    .FontSize(10);
                                table.Cell()
                                    .Border(1)
                                    .BorderColor(Color.FromHex(BlackColorHex))
                                    .Text(project.Dependencies.Count.ToString())
                                    .AlignRight()
                                    .FontSize(10);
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
                column.Item()
                    .ShowOnce()
                    .Text("Appendix D: Dependency Summary")
                    .SemiBold()
                    .FontSize(24);

                column.Item().SkipOnce()
                    .Text("Appendix D: Dependency Summary (cont'd)")
                    .SemiBold()
                    .FontSize(24);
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
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text("Name ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .AlignLeft()
                                .Text("Type ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text("Source ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .AlignCenter()
                                .Text("Instances ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .AlignLeft()
                                .Text("Versions ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                        });

                        if(data.Analysis is null || data.Analysis.Dependencies.Count == 0)
                        {
                            table.Cell().ColumnSpan(5).Text(data.Analysis is null ? "Analysis data is unavailable." : "No dependency analysis data available.").FontSize(10);
                            return;
                        }

                        foreach (var dep in data.Analysis!.Dependencies.Values
                                     .OrderByDescending(d => d.TotalInstances)
                                     .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
                        {
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(dep.Name)
                                .FontSize(10);
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(dep.DependencyType)
                                .FontSize(10);
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(dep.Source)
                                .FontSize(10);
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(dep.TotalInstances.ToString())
                                .AlignCenter()
                                .FontSize(10);
                            var versions = dep.Version is null || dep.Version.Count == 0
                                ? string.Empty
                                : string.Join(", ", dep.Version.OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase).Select(v => $"{v.Key} ({v.Value})"));
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(versions)
                                .FontSize(10);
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
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text("Category ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .AlignLeft().Text("Severity ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text("Description ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));
                            header.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .AlignCenter()
                                .Text("Evidence ")
                                .Bold()
                                .FontSize(11)
                                .BackgroundColor(Color.FromHex(LightGrayColorHex));

                        });

                        if (data.Analysis is null || data.Analysis.RiskFindings.Count == 0)
                        {
                            table.Cell().ColumnSpan(4).Text(data.Analysis is null ? "Analysis data is unavailable." : "No risk findings data available.").FontSize(10);
                            return;
                        }

                        foreach (var finding in data.Analysis!.RiskFindings
                                     .OrderByDescending(f => f.Severity)
                                     .ThenBy(f => f.Category, StringComparer.OrdinalIgnoreCase))
                        {
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(finding.Category)
                                .FontSize(10);
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(finding.Severity.ToString())
                                .FontSize(10);
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(finding.Description)
                                .FontSize(10);
                            table.Cell()
                                .Border(1)
                                .BorderColor(Color.FromHex(BlackColorHex))
                                .Text(finding.Evidence)
                                .AlignCenter()
                                .FontSize(10);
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

    private static void AddGraphsPage(
    IDocumentContainer container,
    ReportData data,
    List<ProjectInventory> projects)
    {
        var frameworks = projects
            .GroupBy(p => string.IsNullOrWhiteSpace(p.Framework)
                ? "Unknown"
                : p.Framework)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Label: g.Key, Count: g.Count()))
            .ToList();

        var projectTypes = projects
            .GroupBy(p => string.IsNullOrWhiteSpace(p.ProjectType)
                ? "Unknown"
                : p.ProjectType)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Label: g.Key, Count: g.Count()))
            .ToList();

        container.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(0.5f, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(10));

            page.Header()
                .Text("Estate Analysis")
                .SemiBold()
                .FontSize(20);

            page.Content()
                .PaddingTop(16)
                .Column(column =>
                {
                    column.Spacing(16);

                    AddPieChart(column, "Framework Distribution", frameworks);
                    AddPieChart(column, "Project Type Distribution", projectTypes);

                    if (data.Analysis is null)
                    {
                        column.Item().Text("Risk and dependency analysis is unavailable.");
                    }
                    else
                    {
                        var risks = data.Analysis.RiskFindings
                            .GroupBy(r => r.Severity)
                            .OrderByDescending(g => (int)g.Key)
                            .Select(g => (Label: g.Key.ToString(), Count: g.Count()))
                            .ToList();

                        var dependencies = new List<(string Label, int Count)>
                        {
                        ("Deprecated findings", data.Analysis.RiskFindings.Count(r =>
                            string.Equals(
                                r.Category,
                                "Dependency.Deprecated",
                                StringComparison.OrdinalIgnoreCase))),
                        ("Vulnerability findings", data.Analysis.RiskFindings.Count(r =>
                            string.Equals(
                                r.Category,
                                "Dependency.Vulnerability",
                                StringComparison.OrdinalIgnoreCase)))
                        };

                        AddBarChart(column, "Risk Severity Breakdown", risks, "#F44336");
                        AddBarChart(column, "Dependency Health Summary", dependencies, "#FF9800");
                    }
                });

            page.Footer()
                .AlignCenter()
                .Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                });
        });
    }

    private static void AddBarChart(
    ColumnDescriptor column,
    string title,
    IReadOnlyList<(string Label, int Count)> items,
    string colorHex)
    {
        column.Item().Column(chart =>
        {
            chart.Spacing(4);
            chart.Item().Text(title).SemiBold().FontSize(14);

            if (items.Count == 0)
            {
                chart.Item().Text("No data available.");
                return;
            }

            var maximum = items.Max(item => item.Count);

            foreach (var (label, count) in items)
            {
                chart.Item().Row(row =>
                {
                    row.ConstantItem(150).Text(label);

                    row.RelativeItem()
                        .PaddingHorizontal(8)
                        .AlignMiddle()
                        .Row(bar =>
                        {
                            if (count > 0)
                            {
                                bar.RelativeItem(count)
                                    .Height(10)
                                    .Background(Color.FromHex(colorHex));
                            }

                            if (count < maximum)
                            {
                                bar.RelativeItem(maximum - count)
                                    .Height(10)
                                    .Background(Color.FromHex(LightGrayColorHex));
                            }

                            if (maximum == 0)
                            {
                                bar.RelativeItem()
                                    .Height(10)
                                    .Background(Color.FromHex(LightGrayColorHex));
                            }
                        });

                    row.ConstantItem(35).AlignRight().Text(count.ToString());
                });
            }
        });
    }

    private static void AddPieChart(
    ColumnDescriptor column,
    string title,
    IReadOnlyList<(string Label, int Count)> items)
    {
        if (items.Any(item => item.Count < 0))
            throw new ArgumentOutOfRangeException(nameof(items), "Counts cannot be negative.");

        string[] colors =
        [
            "#2196F3", "#4CAF50", "#FF9800", "#F44336",
        "#9C27B0", "#009688", "#795548", "#607D8B"
        ];

        var total = items.Sum(item => (long)item.Count);

        column.Item().Column(chart =>
        {
            chart.Spacing(8);
            chart.Item().Text(title).SemiBold().FontSize(14);

            if (total == 0)
            {
                chart.Item().Text("No data available.");
                return;
            }

            var svg = BuildPieChartSvg(items, colors, total);

            chart.Item().Row(row =>
            {
                row.ConstantItem(140)
                    .Height(140)
                    .Svg(svg);

                row.RelativeItem()
                    .PaddingLeft(16)
                    .Column(legend =>
                    {
                        legend.Spacing(4);

                        for (var i = 0; i < items.Count; i++)
                        {
                            var (label, count) = items[i];
                            var color = colors[i % colors.Length];
                            var percentage = 100.0 * count / total;

                            legend.Item().Row(entry =>
                            {
                                entry.ConstantItem(10)
                                    .Height(10)
                                    .Background(Color.FromHex(color));

                                entry.RelativeItem()
                                    .PaddingLeft(6)
                                    .Text($"{label}: {count} ({percentage:0.#}%)");
                            });
                        }
                    });
            });
        });
    }

    private static string BuildPieChartSvg(
        IReadOnlyList<(string Label, int Count)> items,
        string[] colors,
        long total)
    {
        const double center = 100;
        const double radius = 95;
        var svg = new System.Text.StringBuilder();

        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 200 200\">");

        var angle = -Math.PI / 2;

        for (var i = 0; i < items.Count; i++)
        {
            var count = items[i].Count;
            if (count == 0)
                continue;

            var color = colors[i % colors.Length];

            // A complete circle needs its own SVG element:
            // an arc with identical start and end points is not drawn.
            if (count == total)
            {
                svg.Append($"<circle cx=\"100\" cy=\"100\" r=\"95\" fill=\"{color}\" />");
                break;
            }

            var sweep = 2 * Math.PI * count / total;
            var endAngle = angle + sweep;
            var x1 = center + radius * Math.Cos(angle);
            var y1 = center + radius * Math.Sin(angle);
            var x2 = center + radius * Math.Cos(endAngle);
            var y2 = center + radius * Math.Sin(endAngle);
            var largeArc = sweep > Math.PI ? 1 : 0;

            svg.Append(FormattableString.Invariant(
    $"<path d=\"M 100 100 L {x1} {y1} A 95 95 0 {largeArc} 1 {x2} {y2} Z\" fill=\"{color}\" />"));

            angle = endAngle;
        }

        svg.Append("</svg>");
        return svg.ToString();
    }

    public static string GetOverallRiskLabelColor(double weightedScore) =>
        weightedScore >= ReportConstants.HighRiskThreshold ? RedColorHex :
        weightedScore >= ReportConstants.MediumRiskThreshold ? YellowColorHex : GreenColorHex;

}
