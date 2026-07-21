using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class DiagnosticsService
    {
        public IList<DiagnosticItem> Run(ResourceSnapshot snapshot)
        {
            var results = new List<DiagnosticItem>();
            string systemRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            var drive = new DriveInfo(systemRoot);
            double freePercent = drive.TotalSize == 0 ? 0 : drive.AvailableFreeSpace * 100d / drive.TotalSize;

            if (freePercent < 10) Add(results, "Critical", "System drive is critically full", CleanupItem.FormatBytes(drive.AvailableFreeSpace) + " free (" + freePercent.ToString("0") + "%).", "Free at least 15-20% using Cleaner or verified relocation.");
            else if (freePercent < 20) Add(results, "Warning", "System drive has limited headroom", CleanupItem.FormatBytes(drive.AvailableFreeSpace) + " free (" + freePercent.ToString("0") + "%).", "Keep 15-20% free for Windows Update, temporary work, and pagefile growth.");
            else Add(results, "Healthy", "System drive headroom is healthy", CleanupItem.FormatBytes(drive.AvailableFreeSpace) + " free (" + freePercent.ToString("0") + "%).", "No aggressive disk cleanup is required.");

            if (snapshot.MemoryPercent >= 90) Add(results, "Critical", "Memory pressure is very high", snapshot.MemoryPercent.ToString("0") + "% physical memory in use.", "Close the largest memory consumers or reduce concurrent IDE/container workloads. Do not use RAM-cleaner placebo tools.");
            else if (snapshot.MemoryPercent >= 80) Add(results, "Warning", "Memory pressure is elevated", snapshot.MemoryPercent.ToString("0") + "% physical memory in use.", "Review the top memory processes and reduce background workloads.");
            else Add(results, "Healthy", "Memory pressure is normal", snapshot.MemoryPercent.ToString("0") + "% physical memory in use.", "No memory intervention is needed.");

            if (snapshot.CpuPercent >= 90) Add(results, "Warning", "CPU is saturated", snapshot.CpuPercent.ToString("0") + "% total CPU utilization.", "Inspect the top CPU process. If sustained, pause builds, scans, encoding, or container workloads.");
            else Add(results, "Healthy", "CPU has available capacity", snapshot.CpuPercent.ToString("0") + "% total CPU utilization.", "No CPU optimization is currently required.");

            int enabledStartup = new StartupService().Scan().Count(i => i.IsEnabled);
            if (enabledStartup > 20) Add(results, "Warning", "Many startup entries are enabled", enabledStartup + " enabled entries detected.", "Use Startup Manager to disable only applications you recognize and do not need at sign-in.");
            else Add(results, "Healthy", "Startup load is controlled", enabledStartup + " enabled entries detected.", "Keep startup changes selective and reversible.");

            string temp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
            long tempBytes = GetSize(temp);
            if (tempBytes >= 2L * 1024 * 1024 * 1024) Add(results, "Warning", "Temporary files are accumulating", CleanupItem.FormatBytes(tempBytes) + " in the user Temp folder.", "Run Cleaner after closing browsers, editors, and installers.");
            else Add(results, "Healthy", "Temporary-file level is reasonable", CleanupItem.FormatBytes(tempBytes) + " in the user Temp folder.", "Routine scheduled cleanup is sufficient.");

            ResourceProcess top = snapshot.Processes.OrderByDescending(p => p.CpuPercent).FirstOrDefault();
            if (top != null && top.CpuPercent >= 25) Add(results, "Info", "Current top CPU process: " + top.Name, top.CpuText + " CPU and " + top.MemoryText + " memory (PID " + top.Id + ").", "Confirm the process is doing expected work before ending or changing it.");
            return results;
        }

        private static void Add(List<DiagnosticItem> list, string severity, string title, string evidence, string recommendation) { list.Add(new DiagnosticItem { Severity = severity, Title = title, Evidence = evidence, Recommendation = recommendation }); }
        private static long GetSize(string root)
        {
            if (!Directory.Exists(root)) return 0;
            long total = 0; var pending = new Stack<string>(); pending.Push(root);
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                try
                {
                    foreach (string file in Directory.GetFiles(current)) { try { total += new FileInfo(file).Length; } catch { } }
                    foreach (string child in Directory.GetDirectories(current))
                        if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) pending.Push(child);
                }
                catch { }
            }
            return total;
        }
    }
}
