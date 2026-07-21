namespace SwiftSweep.Models
{
    public sealed class DiagnosticItem
    {
        public string Severity { get; set; }
        public string Title { get; set; }
        public string Evidence { get; set; }
        public string Recommendation { get; set; }
    }
}
