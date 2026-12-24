using Microsoft.Extensions.Logging;
using SharpShift.Inventory.Core.Interfaces;
using SharpShift.Inventory.Core.Models;
using SharpShift.Inventory.DependencyAnalysis;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SharpShift.Inventory.ProjectAnalysis;

/// <summary>
/// Analyzes projects and extracts metadata relevant to inventory and dependencies.
/// </summary>
public static class ProjectAnalyzer
{
    public static async Task<ProjectAnalysisResult?> AnalyzeAsync(
        ILogger logger,
        IList<SolutionInventory> solutions,
        DependencyHealthCheckOptions? dependencyHealthOptions = null,
        CancellationToken cancellationToken = default)
    {
        var results = new ConcurrentBag<ProjectAnalysisResult>()
        {
            {
                new()
                {
                    Dependencies = [],
                    RiskFindings = []
                }
            }
        };

        if (solutions is null || solutions.Count == 0)
        {
            logger.LogWarning("No solutions provided for analysis.");
            return results.FirstOrDefault();
        }

        try
        {
            foreach (var solution in solutions)
            {
                //foreach (var project in solution.Projects)
                //{
                //    var result = await DependencyAnalyzer.AnalyzeAsync(logger, project);
                //}
                var options = new ParallelOptions { MaxDegreeOfParallelism = 10 };

                await Parallel.ForEachAsync(solution.Projects, options, async (project, cancellationToken) =>
                {
                    try
                    {
                        var result = await DependencyAnalyzer.AnalyzeAsync(logger, project);
                        results.Add(result);
                    }
                    catch (Exception ex)
                    {
                        var exceptionMessage = $"Failed to analyze project {project.ProjectPath}. Error: {ex.Message}";
                        logger.LogError(ex, exceptionMessage);
                    }
                });
            }

            var aggregatedResult = new ProjectAnalysisResult
            {
                Dependencies = new Dictionary<string, DependencySummary>(),
                RiskFindings = new List<RiskFinding>()
            };

            foreach (var result in results)
            {
                foreach (var dep in result.Dependencies)
                {
                    if (!aggregatedResult.Dependencies.TryGetValue(dep.Key, out var existingDep))
                    {
                        aggregatedResult.Dependencies.Add(dep.Key, dep.Value);
                    }
                    else
                    {
                        existingDep.TotalInstances += dep.Value.TotalInstances;
                        foreach (var version in dep.Value.Version)
                        {
                            if (existingDep.Version.TryGetValue(version.Key, out var count))
                            {
                                existingDep.Version[version.Key] += version.Value;
                            }
                            else
                            {
                                existingDep.Version[version.Key] = version.Value;
                            }
                        }
                    }
                }
                aggregatedResult.RiskFindings.AddRange(result.RiskFindings);
            }
            var healthAnalyzer = new DependencyHealthAnalyzer(options: dependencyHealthOptions);
            await healthAnalyzer.AnalyzeAsync(logger, aggregatedResult, cancellationToken);

            return aggregatedResult;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Project analysis failed while processing discovered solutions.");
            throw;
        }
    }
}
