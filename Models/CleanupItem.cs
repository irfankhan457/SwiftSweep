using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SwiftSweep.Models
{
    public sealed class CleanupItem : INotifyPropertyChanged
    {
        private bool _isSelected;

        public string Name { get; set; }
        public string Category { get; set; }
        public string Path { get; set; }
        public long SizeBytes { get; set; }
        public bool RequiresAdministrator { get; set; }
        public bool IsDeveloperCache { get; set; }
        public string SearchPattern { get; set; } = "*";
        public bool Recursive { get; set; } = true;
        public string Source { get; set; } = "Built-in";
        public int MinimumAgeHours { get; set; } = 24;

        public bool IsSelected
        {
            get { return _isSelected; }
            set { _isSelected = value; OnPropertyChanged(); }
        }

        public string SizeText { get { return FormatBytes(SizeBytes); } }
        public string AccessText { get { return RequiresAdministrator ? "Administrator (manual)" : "Standard"; } }
        public string SafetyText
        {
            get
            {
                if (MinimumAgeHours >= 24) return "Older than " + Math.Max(1, MinimumAgeHours / 24) + " day(s)";
                return "Older than " + Math.Max(1, MinimumAgeHours) + " hour(s)";
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / (1024d * 1024 * 1024)).ToString("0.00") + " GB";
            if (bytes >= 1024L * 1024) return (bytes / (1024d * 1024)).ToString("0.0") + " MB";
            if (bytes >= 1024L) return (bytes / 1024d).ToString("0.0") + " KB";
            return bytes + " B";
        }
    }
}
