namespace SwiftSweep.Models
{
    public sealed class ResourceProcess
    {
        public string Name { get; set; }
        public int Id { get; set; }
        public double CpuPercent { get; set; }
        public long MemoryBytes { get; set; }
        public string CpuText { get { return CpuPercent.ToString("0.0") + "%"; } }
        public string MemoryText { get { return CleanupItem.FormatBytes(MemoryBytes); } }
    }
}
