using System;

namespace SwiftSweep.Models
{
    public sealed class RelocationRecord
    {
        public string Id { get; set; }
        public string SourcePath { get; set; }
        public string DestinationPath { get; set; }
        public string BackupPath { get; set; }
        public string Status { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public long SizeBytes { get; set; }
        public long FileCount { get; set; }
        public string IntegrationType { get; set; }
        public string SizeText { get { return CleanupItem.FormatBytes(SizeBytes); } }
        public string CreatedText { get { return CreatedAt.ToString("yyyy-MM-dd HH:mm"); } }
        public bool CanRollback { get { return Status == "Active"; } }
        public bool CanFinalize { get { return Status == "Active"; } }
        public bool CanDeleteQuarantine { get { return Status == "Rolled back"; } }
    }
}
