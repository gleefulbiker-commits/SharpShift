using System.Reflection.Metadata.Ecma335;
using Microsoft.SemanticKernel;
using SharpShift.Inventory.Core.Models;

namespace SharpShift.Inventory.Assessment
{
    public static class CodeAssessor
    {
        public static Func<Kernel, string, Task<List<AssessmentFinding>>> SelectAssessor(string projectType)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(projectType);

            return projectType switch
            {
                ".csproj" => AssessCSharp,
                ".vbproj" => AssessVisualBasic,
                ".fsproj" => AssessFSharp,
                ".vcxproj" => AssessCpp,
                ".sqlproj" => AssessSql,
                _ => AssessNone
            };
        }

        public static IEnumerable<string> GetSourceExtensions(string projectType)
        {
            return projectType switch
            {
                ".csproj" => new[] { ".cs" },
                ".vbproj" => new[] { ".vb" },
                ".fsproj" => new[] { ".fs" },
                ".vcxproj" => new[] { ".c", ".cc", ".cpp", ".cxx", ".h", ".hpp", ".hxx", ".inl", ".ixx", ".cppm" },
                ".sqlproj" => new[] { ".sql" },
                _ => Array.Empty<string>()
            };
        }

        public async static Task<List<AssessmentFinding>> AssessCSharp(Kernel kernel, string fileToAssess)
        {
            var findings = await CodeAssessorRules.AssessForHttpWebRequestAsync(fileToAssess, kernel);
            return findings;
        }

        public async static Task<List<AssessmentFinding>> AssessVisualBasic(Kernel kernel, string fileToAssess)
        {
            var findings = new List<AssessmentFinding>();
            return findings;
        }

        public async static Task<List<AssessmentFinding>> AssessFSharp(Kernel kernel, string fileToAssess)
        {
            var findings = new List<AssessmentFinding>();
            return findings;
        }

        public async static Task<List<AssessmentFinding>> AssessCpp(Kernel kernel, string fileToAssess)
        {
            var findings = new List<AssessmentFinding>();
            return findings;
        }

        public async static Task<List<AssessmentFinding>> AssessSql(Kernel kernel, string fileToAssess)
        {
            var findings = new List<AssessmentFinding>();
            return findings;
        }

        public async static Task<List<AssessmentFinding>> AssessNone(Kernel kernel, string fileToAssess)
        {
            var findings = new List<AssessmentFinding>();
            return findings;
        }
    }
}
