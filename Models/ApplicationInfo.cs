namespace SwiftSweep.Models
{
    public sealed class ApplicationInfo
    {
        public string Name { get; set; }
        public string Version { get; set; }
        public string Publisher { get; set; }
        public string InstallLocation { get; set; }
        public string UninstallCommand { get; set; }
        public long SizeBytes { get; set; }
        public bool RequiresAdministrator { get; set; }
        public string SizeText { get { return SizeBytes > 0 ? CleanupItem.FormatBytes(SizeBytes) : "Unknown"; } }
        public string AccessText { get { return RequiresAdministrator ? "Administrator" : "Standard"; } }
    }
}
