namespace SwiftSweep.Models
{
    public sealed class StartupItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Command { get; set; }
        public string Location { get; set; }
        public string Type { get; set; }
        public bool IsEnabled { get; set; }
        public bool RequiresAdministrator { get; set; }
        public string StateText { get { return IsEnabled ? "Enabled" : "Disabled"; } }
        public string AccessText { get { return RequiresAdministrator ? "Administrator" : "Standard"; } }
    }
}
