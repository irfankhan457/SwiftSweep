namespace SwiftSweep.Models
{
    public sealed class PluginInfo
    {
        public string Name { get; set; }
        public string Version { get; set; }
        public string Publisher { get; set; }
        public string Path { get; set; }
        public string Status { get; set; }
        public string Description { get; set; }
        public bool IsTrusted { get; set; }
    }
}
