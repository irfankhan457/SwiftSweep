using System.Collections.Generic;

namespace SwiftSweep.Models
{
    public sealed class CommunityDefinitionInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Publisher { get; set; }
        public string Path { get; set; }
        public string Status { get; set; }
        public string Error { get; set; }
        public bool IsValid { get; set; }
        public IList<CleanupItem> Items { get; set; } = new List<CleanupItem>();
        public IList<CleanupItem> AutomaticItems { get; set; } = new List<CleanupItem>();
        public int RuleCount { get { return Items == null ? 0 : Items.Count; } }
    }
}
