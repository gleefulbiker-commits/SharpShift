using SharpShift.Inventory.Core.Models;
using SharpShift.Inventory.Core.Utilities;

namespace SharpShift.Inventory.Reporting;

internal sealed class MarkdownReportWriter : IReportWriter
{
    public ReportFormat Format => ReportFormat.Markdown;

    public async Task<IReadOnlyList<string>> WriteCombinedAsync(ReportData data, ReportOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var path = Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.md");
        await File.WriteAllTextAsync(path, BuildMarkdown(data, false), cancellationToken);
        return [path];
    }

    public async Task<IReadOnlyList<string>> WritePerSolutionAsync(ReportData data, ReportOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var files = new List<string>();
        foreach (var solution in data.Solutions)
        {
            var path = Path.Combine(options.OutputDirectory, $"{options.BaseFileName}.{ReportDataUtils.MakeSafeFileName(solution.SolutionName)}.md");
            var solutionData = new ReportData { Solutions = [solution], Analysis = data.Analysis };
            await File.WriteAllTextAsync(path, BuildMarkdown(solutionData, true), cancellationToken);
            files.Add(path);
        }
        return files;
    }

    private static string BuildMarkdown(ReportData data, bool perSolution)
    {
        var projects = data.Solutions.SelectMany(s => s.Projects).ToList();
        var dashboard = ReportDataUtils.BuildExecutiveRiskAssessmentData(projects, data.Analysis);
        var scorecard = ReportDataUtils.BuildModernizationScorecard(data.Solutions, projects, data.Analysis);
        var findings = ReportDataUtils.BuildTopFindings(projects, data.Analysis);
        var lines = new List<string>
        {
            "# SharpShift Modernization Report",
            "",
            "Software Estate Modernization Assessment",
            "",
            "Created For: My Client",
            "",
            $"{projects.Count} Projects Analyzed | {(data.Analysis is null ? "Unavailable" : data.Analysis.RiskFindings.Count)} Risk Findings | {(data.Analysis is null ? "Unavailable" : data.Analysis.Dependencies.Count)} Unique Dependencies",
            "",
            $"Assessment Date: {DateTimeOffset.UtcNow:yyyy-MM-dd}",
            "",
            "AuthoredBy: Kerry Loynd",
            "",
            "## Executive Dashboard",
            "",
            "### KPI Cards",
            "",
            "| Metric | Value |",
            "|---|---:|",
            $"| Solutions | {data.Solutions.Count} |",
            $"| Projects | {projects.Count} |",
            $"| Risk Findings | {(data.Analysis is null ? "Unavailable" : data.Analysis.RiskFindings.Count)} |",
            $"| Vulnerable Packages | {(data.Analysis is null ? "Unavailable" : dashboard.Vulnerabilities.Critical + dashboard.Vulnerabilities.High + dashboard.Vulnerabilities.Medium + dashboard.Vulnerabilities.Low)} |",
            $"| Critical | {(data.Analysis is null ? "Unavailable" : dashboard.Vulnerabilities.Critical)} |",
            $"| High | {(data.Analysis is null ? "Unavailable" : dashboard.Vulnerabilities.High)} |",
            $"| Medium | {(data.Analysis is null ? "Unavailable" : dashboard.Vulnerabilities.Medium)} |",
            $"| Low | {(data.Analysis is null ? "Unavailable" : dashboard.Vulnerabilities.Low)} |",
            $"| Legacy Framework Projects | {dashboard.LegacyProjectFiles} |",
            $"| Solutions Not In Version Control | {data.Solutions.Count(s => string.IsNullOrWhiteSpace(s.RepositoryUrl))} |",
            "",
            perSolution
                ? "Note: Analysis findings and dependency metrics are aggregated at estate level and may include findings outside this solution; project and solution metrics are scoped to this solution."
                : "Note: Analysis findings are currently aggregated at the estate level and may include findings outside any single solution.",
            ""
        };

        if (perSolution)
            lines.InsertRange(6, [$"Solution: {Escape(data.Solutions[0].SolutionName)}", ""]);

        if (data.Analysis is null)
            lines.Add("Overall Risk: Unavailable (analysis data is unavailable).");
        else
        {
            lines.Add($"Overall Risk: {dashboard.OverallRisk}");
            lines.Add($"Weighted Risk Score: {dashboard.WeightedRiskScore} (Weighted total is {ReportDataUtils.ComputeWeightedTotal(dashboard.Vulnerabilities)} across {ReportDataUtils.ComputeTotalFindings(dashboard.Vulnerabilities)} findings)");
        }

        lines.AddRange(["", "### Scorecard", "", "| Area | Score |", "|---|---:|"]);
        lines.Add($"| Framework Currency | {scorecard.FrameworkCurrency} / 100 |");
        lines.Add($"| Package Health | {(data.Analysis is null ? "Unavailable" : $"{scorecard.PackageHealth} / 100")} |");
        lines.Add($"| Security Posture | {(data.Analysis is null ? "Unavailable" : $"{scorecard.SecurityPosture} / 100")} |");
        lines.Add($"| Dependency Hygiene | {(data.Analysis is null ? "Unavailable" : $"{scorecard.DependencyHygiene} / 100")} |");
        lines.Add($"| Repository Modernity | {scorecard.RepositoryModernity} / 100 |");

        lines.AddRange(["", "## Action Plan", ""]);
        foreach (var group in ReportContent.BuildActionPlan(data.Analysis, data.Solutions, projects))
        {
            lines.Add($"### {group.Title}");
            lines.Add("");
            foreach (var item in group.Items)
                lines.Add($"- {Escape(item)}");
            if (data.Analysis is null && group.Title != "Strategic (90+ Days)")
                lines.Add("- Analysis-dependent actions are unavailable.");
            lines.Add("");
        }

        lines.AddRange(["## Estate Analysis", ""]);
        AddDistribution(lines, "Framework Distribution", projects.Select(p => p.Framework));
        AddDistribution(lines, "Project Type Distribution", projects.Select(p => p.ProjectType));
        if (data.Analysis is null)
            lines.AddRange(["Risk and dependency analysis is unavailable.", ""]);
        else
        {
            lines.AddRange(["### Risk Severity Breakdown", ""]);
            var riskGroups = data.Analysis.RiskFindings.GroupBy(r => r.Severity).OrderByDescending(g => (int)g.Key).ToList();
            if (riskGroups.Count == 0)
                lines.Add("No data available.");
            else
            {
                lines.AddRange(["| Severity | Count |", "|---|---:|"]);
                foreach (var group in riskGroups)
                    lines.Add($"| {Escape(group.Key.ToString())} | {group.Count()} |");
            }
            lines.AddRange(["", "### Dependency Health Summary", "", "| Finding | Count |", "|---|---:|"]);
            lines.Add($"| Deprecated findings | {data.Analysis.RiskFindings.Count(r => string.Equals(r.Category, "Dependency.Deprecated", StringComparison.OrdinalIgnoreCase))} |");
            lines.Add($"| Vulnerability findings | {data.Analysis.RiskFindings.Count(r => string.Equals(r.Category, "Dependency.Vulnerability", StringComparison.OrdinalIgnoreCase))} |");
            lines.Add("");
        }

        lines.AddRange(["## Appendix A: Top Findings", ""]);
        if (data.Analysis is null)
            lines.Add("Analysis data is unavailable.");
        else if (findings.Count == 0)
            lines.Add("No dependency findings available.");
        else
        {
            for (var i = 0; i < findings.Count; i++)
            {
                var finding = findings[i];
                lines.Add($"### {i + 1}. {Escape(finding.PackageId)}");
                lines.Add("");
                lines.Add($"Affected Projects: {finding.AffectedProjects}");
                lines.AddRange(["", "Affected Versions:"]);
                if (finding.AffectedVersions.Count == 0)
                    lines.Add("- Unknown");
                foreach (var version in finding.AffectedVersions)
                    lines.Add($"- {Escape(version)}");
                lines.AddRange(["", "Advisories:"]);
                if (finding.Advisories.Count == 0)
                    lines.Add("- None");
                foreach (var advisory in finding.Advisories)
                    lines.Add($"- {Escape(advisory.AdvisoryId)}{(advisory.CvssScore.HasValue ? $" (CVSS {advisory.CvssScore.Value:0.0})" : "")}");
                lines.AddRange(["", "Categories:"]);
                foreach (var category in finding.Categories)
                    lines.Add($"- {Escape(category.Category)}: {category.Count}");
                lines.AddRange(["", "Recommendation:", Escape(finding.Recommendation), ""]);
            }
        }

        lines.AddRange(["", "## Appendix B: Out-of-Support Framework Projects", ""]);
        foreach (var project in dashboard.OutOfSupportFrameworkProjects.OrderBy(p => p.ProjectName, StringComparer.OrdinalIgnoreCase))
            lines.Add($"- {Escape(project.ProjectName)} ({Escape(project.Framework)})");

        lines.AddRange(["", "## Appendix C: All Inventoried Solutions", ""]);
        foreach (var solution in data.Solutions.OrderBy(s => s.SolutionName, StringComparer.OrdinalIgnoreCase))
        {
            lines.Add($"### {Escape(solution.SolutionName)}");
            lines.AddRange(["", $"- Path: {Escape(solution.SolutionPath)}", $"- Projects: {solution.Projects.Count}"]);
            if (solution.Summary.Count > 0)
            {
                lines.Add("- Summary:");
                foreach (var entry in solution.Summary.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
                    lines.Add($"  - {Escape(entry.Key)}: {Escape(entry.Value?.ToString())}");
            }
            lines.AddRange(["", "| Project | Is SDK Style | Type | Framework | Is Legacy | Dependencies |", "|---|---|---|---|---|---:|"]);
            foreach (var project in solution.Projects.OrderBy(p => p.ProjectName, StringComparer.OrdinalIgnoreCase))
                lines.Add($"| {Escape(project.ProjectName)} | {(project.IsSdkStyle ? "Yes" : "No")} | {Escape(project.ProjectType)} | {Escape(project.Framework)} | {(project.IsLegacyProject ? "Yes" : "No")} | {project.Dependencies.Count} |");
            lines.Add("");
        }

        lines.AddRange(["## Appendix D: Dependency Summary", ""]);
        if (data.Analysis is null)
            lines.Add("Analysis data is unavailable.");
        else if (data.Analysis.Dependencies.Count == 0)
            lines.Add("No dependency analysis data available.");
        else
        {
            lines.AddRange(["| Name | Type | Source | Instances | Versions |", "|---|---|---|---:|---|"]);
            foreach (var dep in data.Analysis.Dependencies.Values.OrderByDescending(d => d.TotalInstances).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                var versions = dep.Version is null ? "" : string.Join(", ", dep.Version.OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase).Select(v => $"{v.Key} ({v.Value})"));
                lines.Add($"| {Escape(dep.Name)} | {Escape(dep.DependencyType)} | {Escape(dep.Source)} | {dep.TotalInstances} | {Escape(versions)} |");
            }
        }

        lines.AddRange(["", "## Appendix E: Risk Findings Details", ""]);
        if (data.Analysis is null)
            lines.Add("Analysis data is unavailable.");
        else if (data.Analysis.RiskFindings.Count == 0)
            lines.Add("No risk findings data available.");
        else
        {
            lines.AddRange(["| Category | Severity | Description | Evidence |", "|---|---|---|---|"]);
            foreach (var finding in data.Analysis.RiskFindings.OrderByDescending(f => f.Severity).ThenBy(f => f.Category, StringComparer.OrdinalIgnoreCase))
                lines.Add($"| {Escape(finding.Category)} | {Escape(finding.Severity.ToString())} | {Escape(finding.Description)} | {Escape(finding.Evidence)} |");
        }
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static void AddDistribution(List<string> lines, string title, IEnumerable<string?> values)
    {
        var groups = values.GroupBy(value => string.IsNullOrWhiteSpace(value) ? "Unknown" : value)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var total = groups.Sum(g => g.Count());
        lines.AddRange([$"### {title}", ""]);
        if (total == 0)
            lines.Add("No data available.");
        else
        {
            lines.AddRange(["| Category | Count | Percentage |", "|---|---:|---:|"]);
            foreach (var group in groups)
                lines.Add($"| {Escape(group.Key)} | {group.Count()} | {100.0 * group.Count() / total:0.#}% |");
        }
        lines.Add("");
    }

    private static string Escape(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : value.Trim()
            .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
            .Replace("\\", "\\\\").Replace("|", "\\|").Replace("*", "\\*")
            .Replace("_", "\\_").Replace("`", "\\`").Replace("[", "\\[")
            .Replace("]", "\\]").Replace("#", "\\#").Replace("\r", " ").Replace("\n", " ");
}
