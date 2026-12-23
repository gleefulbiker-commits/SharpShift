namespace SharpShift.Inventory.Core.Models
{
    /// <summary>
    /// Represents a finding identified during an assessment.
    /// </summary>
    public class AssessmentFinding
    {
        /// <summary>
        /// Category of the finding.
        /// </summary>
        public string Category { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the identifier of the rule associated with the finding
        /// </summary>
        public string RuleId { get; set; } = string.Empty;

        /// <summary>
        /// Name of the file in which the finding was identified.
        /// </summary>
        public string FilePath { get; set; } = string.Empty;

        /// <summary>
        /// Line number on which the finding was located.
        /// </summary>
        public int LineNumber { get; set; }
    }
}
