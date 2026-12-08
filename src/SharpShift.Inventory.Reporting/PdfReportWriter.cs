using Microsoft.Extensions.Options;
using QuestPDF;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SharpShift.Inventory.Core.Models;
using SharpShift.Inventory.Core.Utilities;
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
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(12));
            page.Header()
                .Text("SharpShift Modernization Report")
                .SemiBold().FontSize(36).FontColor(Colors.Blue.Medium);
            page.Content()
                .PaddingVertical(0.5f, Unit.Inch)
                .Column(x =>
                {
                    x.Spacing(0.25f);
                    x.Item().Text($"Generated: {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
                    x.Spacing(0.25f);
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
                    AddTopFindingsSection(column, ReportDataUtils.BuildTopFindings(projects, data.Analysis));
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

    public static void AddTopFindingsSection(ColumnDescriptor column, List<ReportDataUtils.TopFinding> findings)
    {
        column.Item().PaddingTop(16).Text("Top Findings").SemiBold().FontSize(18);

        if (findings.Count == 0)
        {
            column.Item().PaddingLeft(4).Text("No dependency findings available.");
            return;
        }

        for (var i = 0; i < findings.Count; i++)
        {
            var finding = findings[i];
            column.Item().PaddingLeft(4).Text($"{i + 1}. {finding.PackageId}").SemiBold().FontSize(16);
            column.Item().PaddingLeft(4).Text($"Affected Projects: {finding.AffectedProjects}");
            column.Item().PaddingLeft(4).Text(string.Empty);
            column.Item().PaddingLeft(4).Text("Affected Versions:");
            if (finding.AffectedVersions.Count == 0)
                column.Item().PaddingLeft(4).Text("- Unknown");
            else
            {
                foreach (var version in finding.AffectedVersions)
                    column.Item().PaddingLeft(4).Text($"- {version}");
            }

            column.Item().PaddingLeft(4).Text(string.Empty);
            column.Item().PaddingLeft(4).Text("Advisories:");
            if (finding.Advisories.Count == 0)
                column.Item().PaddingLeft(4).Text("- None");
            else
            {
                foreach (var advisory in finding.Advisories)
                {
                    var cvss = advisory.CvssScore.HasValue ? $" (CVSS {advisory.CvssScore.Value:0.0})" : string.Empty;
                    column.Item().PaddingLeft(4).Text($"- {advisory.AdvisoryId}{cvss}");
                }
            }

            column.Item().PaddingLeft(4).Text(string.Empty);
            column.Item().PaddingLeft(4).Text("Categories:");
            foreach (var category in finding.Categories)
                column.Item().PaddingLeft(4).Text($"- {category.Category}: {category.Count}");

            column.Item().PaddingLeft(4).Text(string.Empty);
            column.Item().PaddingLeft(4).Text("Recommendation:");
            column.Item().PaddingLeft(4).Text(finding.Recommendation);
            column.Item().PaddingLeft(4).Text(string.Empty);
        }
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
