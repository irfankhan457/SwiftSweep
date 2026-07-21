namespace SwiftSweep.Models
{
    public sealed class MaintenanceSettings
    {
        public bool Enabled { get; set; }
        public string Frequency { get; set; } = "Weekly";
        public string WeeklyDay { get; set; } = "Sunday";
        public string Time { get; set; } = "02:00";
        public bool IncludeCommunityDefinitions { get; set; }
        public bool CheckForUpdates { get; set; } = true;
        public string UpdateManifestUrl { get; set; } = "";
        public int LogRetentionDays { get; set; } = 30;
    }
}
