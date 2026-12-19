using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharpShift.Inventory.Cli;
using SharpShift.Inventory.Core.Interfaces;
using SharpShift.Inventory.Core.Models;
using SharpShift.Inventory.Core.Licensing;
using SharpShift.Inventory.Core.Utilities;
using SharpShift.Inventory.Discovery;
using SharpShift.Inventory.ProjectAnalysis;
using SharpShift.Inventory.Reporting;
using SharpShift.Inventory.DependencyAnalysis;
using SharpShift.LoggerMessages;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SharpShift
{
    public static class Program
    {
        private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
        private static readonly IConfigurationRoot _configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: true)
            .Build();

        public static async Task<int> Main(string[] args)
        {
            var services = new ServiceCollection();
            services.AddLogging(builder =>
            {
                builder.SetMinimumLevel(LogLevel.Information);
                builder.AddSimpleConsole(options =>
                {
                    options.SingleLine = true;
                    options.TimestampFormat = "HH:mm:ss ";
                });
            });
            services.AddSingleton<ISolutionDiscoverer, SolutionDiscoverer>();
            using var licenseAuthorizationClient = await CreateLicenseAuthorizationClientAsync();
            if (licenseAuthorizationClient is not null)
                services.AddSingleton<ILicenseAuthorizationClient>(licenseAuthorizationClient);

            using var provider = services.BuildServiceProvider();
            var loggerFactory = provider.GetRequiredService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger("SharpShift.Program");

            try
            {
                if (args.Length < 2)
                {
                    logger.LogWarning("Insufficient arguments provided.");
                    Console.WriteLine("Usage: scan|analyze|report|runall <path> [options]");
                    return 1;
                }

                var defaultInventoryFilename = _configuration["OutputFilename"] ?? "inventory.json";
                var defaultAnalysisFilename = _configuration["AnalysisOutputFilename"] ?? "analysis.json";
                var defaultAssessmentFilename = _configuration["AnalysisAssessmentFilename"] ?? "assessment-findings.json";
                var defaultReportBaseFilename = _configuration["ReportBaseFilename"] ?? "reports";
                Environment.SetEnvironmentVariable("GITHUB_ACCOUNTS", _configuration["GitHubAccounts"] ?? "alemnor");
                var command = args[0].ToLowerInvariant();

                var result = command switch
                {
                    "scan" => await RunScan(args, defaultInventoryFilename, defaultAnalysisFilename, logger, provider, loggerFactory),
                    "analyze" => await RunAnalysis(args, defaultInventoryFilename, defaultAnalysisFilename, logger),
                    "report" => await GenerateReport(args, defaultInventoryFilename, defaultAnalysisFilename, defaultReportBaseFilename, logger),
                    "runall" => await RunAll(args, defaultInventoryFilename, defaultAnalysisFilename, defaultReportBaseFilename, logger, provider, loggerFactory),
                    "assess-code" => await AssessCode(args, defaultInventoryFilename, defaultAssessmentFilename, logger),
                    _ => throw new InvalidOperationException($"Invalid command. '{args[0]}' is not a valid subcommand.")
                };

                return result;
            }
            catch (ArgumentException ex)
            {
                logger.LogError(ex, "Invalid argument.");
                return 5;
            }
            catch (NotImplementedException ex)
            {
                logger.LogError(ex, "Method not yet implemented: {Message}", ex.Message);
                return 4;
            }
            catch (Exception ex)
            {
                logger.LogCritical(ex, "Unhandled exception in program entrypoint.");
                return 3;
            }
        }

        private static async Task<int> RunScan(
            string[] args,
            string defaultInventoryFilename,
            string defaultAnalysisFilename,
            ILogger logger,
            IServiceProvider provider,
            ILoggerFactory loggerFactory)
        {
            var (path, output, _, clean, analyzeCloned, gitUrlsPath, tfvcUrlsPath, _) = ParseArguments(args, defaultInventoryFilename, defaultAnalysisFilename);

            return await ScanRepositories(path, output, clean, analyzeCloned, gitUrlsPath, tfvcUrlsPath, logger, provider, loggerFactory);
        }

        private static async Task<int> RunAnalysis(
            string[] args,
            string defaultOutputFilename,
            string defaultAnalysisFilename,
            ILogger logger)
        {
            var (path, output, analysisOutput, clean, analyzeCloned, gitUrlsPath, tfvcUrlsPath, dependencyHealthOptions) = ParseArguments(args, defaultOutputFilename, defaultAnalysisFilename);

            return await AnalyzeEstate(path, output, analysisOutput, clean, logger, dependencyHealthOptions);
        }

        public static (
            string path,
            string output,
            string analysisOutput,
            bool clean,
            bool analyzeCloned,
            string gitUrlsPath,
            string tfvcUrlsPath,
            DependencyHealthCheckOptions dependencyHealthOptions) ParseArguments(string[] args, string defaultOutputFilename, string defaultAnalysisFilename)
        {
            var path = args[1];
            var output = defaultOutputFilename;
            var analysisOutput = defaultAnalysisFilename;
            var gitUrlsPath = string.Empty;
            var tfvcUrlsPath = string.Empty;
            var clean = false;
            var analyzeCloned = false;
            var enableDependencyHealthChecks = true;
            var nuGetServiceIndexUrl = "https://api.nuget.org/v3/index.json";
            var osvQueryUrl = "https://api.osv.dev/v1/query";
            var dependencyHealthTimeoutSeconds = 10;

            for (int i = 2; i < args.Length; i++)
            {
                var token = args[i];

                Func<int> handler = token switch
                {
                    "--output" when i + 1 < args.Length => () => { output = args[i + 1]; return 1; },
                    "--clean" => () => { clean = true; return 0; },
                    "--analyze-cloned" => () => { analyzeCloned = true; return 0; },
                    "--no-dependency-health" => () => { enableDependencyHealthChecks = false; return 0; },
                    "--nuget-service-index" when i + 1 < args.Length => () => { nuGetServiceIndexUrl = args[i + 1]; return 1; },
                    "--osv-endpoint" when i + 1 < args.Length => () => { osvQueryUrl = args[i + 1]; return 1; },
                    "--git-urls-path" when i + 1 < args.Length => () => { gitUrlsPath = args[i + 1]; return 1; },
                    "--tfvc-urls-path" when i + 1 < args.Length => () => { tfvcUrlsPath = args[i + 1]; return 1; },
                    "--dependency-health-timeout" when i + 1 < args.Length => () =>
                    {
                        if (int.TryParse(args[i + 1], out var seconds) && seconds > 0)
                            dependencyHealthTimeoutSeconds = seconds;
                        return 1;
                    },
                    _ => () => 0,
                };

                i += handler();
            }

            return (
                path,
                output,
                analysisOutput,
                clean,
                analyzeCloned,
                gitUrlsPath,
                tfvcUrlsPath,
                new DependencyHealthCheckOptions
                {
                    EnableChecks = enableDependencyHealthChecks,
                    NuGetServiceIndexUrl = nuGetServiceIndexUrl,
                    OsvQueryUrl = osvQueryUrl,
                    RequestTimeout = TimeSpan.FromSeconds(dependencyHealthTimeoutSeconds)
                });
        }

        public static ReportOptions ParseReportArguments(string[] args, string defaultInventoryFilename, string defaultAnalysisFilename, string defaultReportBaseFilename)
        {
            var options = new ReportOptions
            {
                InventoryFileName = defaultInventoryFilename,
                AnalysisFileName = defaultAnalysisFilename,
                BaseFileName = defaultReportBaseFilename,
                Format = ReportFormat.Markdown,
                GenerateCombined = false,
                GeneratePerSolution = false
            };

            var combinedSpecified = false;
            var perSolutionSpecified = false;

            for (int i = 2; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--inventory" when i + 1 < args.Length:
                        options.InventoryFileName = args[++i];
                        break;
                    case "--analysis" when i + 1 < args.Length:
                        options.AnalysisFileName = args[++i];
                        break;
                    case "--format" when i + 1 < args.Length:
                        var formatValue = args[++i];
                        options.Format = formatValue.Equals("pdf", StringComparison.OrdinalIgnoreCase)
                            ? ReportFormat.Pdf
                            : ReportFormat.Markdown;
                        break;
                    case "--outdir" when i + 1 < args.Length:
                        options.OutputDirectory = args[++i];
                        break;
                    case "--basename" when i + 1 < args.Length:
                        options.BaseFileName = args[++i];
                        break;
                    case "--combined":
                        combinedSpecified = true;
                        options.GenerateCombined = true;
                        if (!perSolutionSpecified)
                            options.GeneratePerSolution = false;
                        break;
                    case "--per-solution":
                        perSolutionSpecified = true;
                        options.GeneratePerSolution = true;
                        if (!combinedSpecified)
                            options.GenerateCombined = false;
                        break;
                }
            }

            if (!combinedSpecified && !perSolutionSpecified)
            {
                options.GenerateCombined = true;
                options.GeneratePerSolution = true;
            }

            return options;
        }

        public static async Task<int> ScanRepositories(
            string path,
            string output,
            bool clean,
            bool analyzeCloned,
            string gitUrlsPath,
            string tfvcUrlsPath,
            ILogger logger,
            IServiceProvider provider,
            ILoggerFactory loggerFactory)
        {
            LogMessages.StartingSolutionScan(logger, path, output);

            var sol = provider.GetRequiredService<ISolutionDiscoverer>();
            var runnerLogger = loggerFactory.CreateLogger("SharpShift.Inventory.Cli.InventoryCliRunner");

            var licenseAuthorizationClient = provider.GetService<ILicenseAuthorizationClient>();
            return await InventoryCliRunner.RunAsync(
                runnerLogger,
                path,
                gitUrlsPath,
                tfvcUrlsPath,
                output,
                sol,
                clean,
                licenseAuthorizationClient);
        }

        public static async Task<int> AnalyzeEstate(
            string path,
            string output,
            string analysisOutput,
            bool clean,
            ILogger logger,
            DependencyHealthCheckOptions dependencyHealthOptions)
        {
            var resolver = new DefaultJsonTypeInfoResolver();
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                TypeInfoResolver = resolver
            };

            LogMessages.StartingAnalysis(logger, path, output);
            var fullyqualifiedOutputPath = Path.Combine(path, output);
            var solutions = InventoryOutputReader.Deserialize(File.ReadAllText(fullyqualifiedOutputPath), options);
            logger.LogInformation(LogMessages.StartingSolutionAnalysis);

            logger.LogInformation(LogMessages.StartingProjectAnalysis);
            var result = await ProjectAnalyzer.AnalyzeAsync(logger, solutions, dependencyHealthOptions);

            logger.LogInformation(LogMessages.StartingDependencyAnalysis);

            var json = JsonSerializer.Serialize(result, options);
            var fullPath = Path.Combine(path, analysisOutput);

            logger.LogInformation(LogMessages.StartingRiskAnalysis);

            File.WriteAllText(fullPath, json);
            LogMessages.WritingInventory(logger, fullPath);

            return 0;
        }

        public static async Task<int> GenerateReport(string[] args, string defaultInventoryFilename, string defaultAnalysisFilename, string defaultReportBaseFilename, ILogger logger)
        {
            var path = args[1];
            var reportOptions = ParseReportArguments(args, defaultInventoryFilename, defaultAnalysisFilename, defaultReportBaseFilename);
            reportOptions.InputDirectory = path;

            if (string.IsNullOrWhiteSpace(reportOptions.OutputDirectory))
                reportOptions.OutputDirectory = path;

            try
            {
                var generator = new ReportGenerator();
                var result = await generator.GenerateAsync(reportOptions);

                foreach (var warning in result.Warnings)
                    logger.LogWarning("{Warning}", warning);

                foreach (var file in result.GeneratedFiles)
                    LogMessages.GeneratingReport(logger, reportOptions.InputDirectory, reportOptions.OutputDirectory);

                return 0;
            }
            catch (NotSupportedException ex)
            {
                logger.LogError(ex, "Report format not supported.");
                return 2;
            }
        }

        public static async Task<int> RunAll(string[] args, string defaultOutputFilename, string defaultAnalysisFilename, string defaultReportBaseFilename, ILogger logger, IServiceProvider provider, ILoggerFactory loggerFactory)
        {
            var scanResult = await RunScan(args, defaultOutputFilename, defaultAnalysisFilename, logger, provider, loggerFactory);
            if (scanResult != 0)
            {
                logger.LogError("Scan command failed with exit code {ExitCode}. Aborting further execution.", scanResult);
                return scanResult;
            }
            var analyzeResult = await RunAnalysis(args, defaultOutputFilename, defaultAnalysisFilename, logger);
            if (analyzeResult != 0)
            {
                logger.LogError("Analyze command failed with exit code {ExitCode}. Aborting further execution.", analyzeResult);
                return analyzeResult;
            }
            var reportResult = await GenerateReport(args, defaultOutputFilename, defaultAnalysisFilename, defaultReportBaseFilename, logger);
            if (reportResult != 0)
            {
                logger.LogError("Report command failed with exit code {ExitCode}.", reportResult);
                return reportResult;
            }
            return 0; // All commands succeeded
        }

        public static async Task<int> AssessCode(
            string[] args,
            string defaultInventoryFilename,
            string defaultAssessmentFilename,
            ILogger logger)
        {
            // Validate inventory filename
            var inventoryFileName = Path.GetFileName(defaultInventoryFilename);
            if (inventoryFileName != "inventory.json")
            {
                throw new ArgumentException("Invalid inventory file", nameof(defaultInventoryFilename));
            }

            // Validate assessment filename
            var assessmentFileName = Path.GetFileName(defaultAssessmentFilename);
            if (assessmentFileName != "assessment-findings.json")
            {
                throw new ArgumentException("Invalid assessment file", nameof(defaultAssessmentFilename));
            }

            // Read inventory file
            var inventoryContent = File.ReadAllText(defaultInventoryFilename);

            // Deserialize using InventoryOutputReader
            var resolver = new DefaultJsonTypeInfoResolver();
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                TypeInfoResolver = resolver
            };
            var _ = InventoryOutputReader.Deserialize(inventoryContent, options);

            return 0;
        }

        private static async Task<LicenseAuthorizationClient?> CreateLicenseAuthorizationClientAsync()
        {
            // Read configuration from configuration file

            var licensePath = _configuration["SHARPSHIFT_LICENSE_FILE"];
            var primaryStatusUrl = _configuration["SHARPSHIFT_LICENSE_STATUS_PRIMARY_URL"];
            var secondaryStatusUrl = _configuration["SHARPSHIFT_LICENSE_STATUS_SECONDARY_URL"];
            var verificationUrl = _configuration["SHARPSHIFT_LICENSE_VERIFICATION_URL"];

            if (string.IsNullOrWhiteSpace(licensePath)
                || !TryCreateBaseUri(primaryStatusUrl, out var primaryStatusUri)
                || !TryCreateBaseUri(secondaryStatusUrl, out var secondaryStatusUri)
                || !TryCreateBaseUri(verificationUrl, out var verificationEndpoint))
            {
                return null;
            }

            System.Security.Cryptography.ECDsa? publicKey;
            try
            {
                publicKey = await LicenseVerifier.LoadEmbeddedPublicKeyAsync();
            }
            catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or ArgumentException)
            {
                Console.Error.WriteLine($"The embedded licensing public key is invalid: {ex.Message}");
                return null;
            }

            if (publicKey is null)
                return null;

            var verifier = new LicenseVerifier(publicKey);
            return new LicenseAuthorizationClient(
                new LicenseAuthorizationOptions(
                    primaryStatusUri,
                    secondaryStatusUri,
                    verificationEndpoint,
                    licensePath,
                    TimeSpan.FromSeconds(3),
                    TimeSpan.FromMinutes(5)),
                verifier,
                ownsVerifier: true);
        }

        private static bool TryCreateBaseUri(string? value, out Uri uri)
        {
            uri = null!;
            if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed)
                || (parsed.Scheme != Uri.UriSchemeHttps && !parsed.IsLoopback))
            {
                return false;
            }

            uri = new Uri(parsed.AbsoluteUri.EndsWith('/') ? parsed.AbsoluteUri : parsed.AbsoluteUri + "/", UriKind.Absolute);
            return true;
        }
    }
}
