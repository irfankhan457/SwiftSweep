namespace SwiftSweep.Models
{
    public sealed class UpdateInfo
    {
        public string Version { get; set; }
        public string DownloadUrl { get; set; }
        public string Sha256 { get; set; }
        public string Publisher { get; set; }
        public string ReleaseNotesUrl { get; set; }
        public bool Mandatory { get; set; }
        public bool IsNewer { get; set; }
        public string Status { get; set; }
    }
}
