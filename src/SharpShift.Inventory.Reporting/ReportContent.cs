using SharpShift.Inventory.Core.Models;
using SharpShift.Inventory.Core.Utilities;

namespace SharpShift.Inventory.Reporting;

internal static class ReportContent
{
    internal sealed record ActionGroup(string Title, IReadOnlyList<string> Items);

    internal static IReadOnlyList<ActionGroup> BuildActionPlan(
        ProjectAnalysisResult? analysis,
        IEnumerable<SolutionInventory> solutions,
        IReadOnlyList<ProjectInventory> projects)
    {
        var immediate = new List<string>();
        var nearTerm = new List<string>();
        var strategic = new List<string>();

        var vulnerable = analysis?.RiskFindings.Count(r =>
            string.Equals(r.Category, "Dependency.Vulnerability", StringComparison.OrdinalIgnoreCase)
            && r.Severity is RiskSeverity.Critical or RiskSeverity.High) ?? 0;
        if (vulnerable > 0)
            immediate.Add($"Remediate {vulnerable} packages with critical or high-severity vulnerabilities");

        var unsupported = projects.Count(p =>
            ReportDataUtils.ClassifyFrameworkSupportStatus(p.Framework) == FrameworkSupportStatus.OutOfSupport);
        if (unsupported > 0)
            nearTerm.Add($"Upgrade {unsupported} out-of-support framework projects");

        var deprecated = analysis?.RiskFindings.Count(r =>
            string.Equals(r.Category, "Dependency.Deprecated", StringComparison.OrdinalIgnoreCase)) ?? 0;
        if (deprecated > 0)
            nearTerm.Add($"Upgrade or remove {deprecated} deprecated packages");

        var uncontrolled = solutions.Count(s => string.IsNullOrWhiteSpace(s.RepositoryUrl));
        if (uncontrolled > 0)
            strategic.Add($"Add {uncontrolled} solutions to version control");

        return
        [
            new("Immediate (0-30 Days)", immediate),
            new("Near Term (30-90 Days)", nearTerm),
            new("Strategic (90+ Days)", strategic)
        ];
    }
}
