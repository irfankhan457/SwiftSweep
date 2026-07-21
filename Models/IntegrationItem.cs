namespace SwiftSweep.Models
{
    public sealed class IntegrationItem
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public string CurrentPath { get; set; }
        public string SuggestedPath { get; set; }
        public long SizeBytes { get; set; }
        public string Status { get; set; }
        public string Recommendation { get; set; }
        public bool CanUseRelocationEngine { get; set; }
        public bool RequiresAdministrator { get; set; }
        public bool AllowProtectedSource { get; set; }
        public string SizeText { get { return CleanupItem.FormatBytes(SizeBytes); } }
        public string AccessText { get { return RequiresAdministrator ? "Administrator" : "Standard"; } }
    }
}
