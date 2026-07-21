using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class ResourceSnapshot
    {
        public double CpuPercent { get; set; }
        public double MemoryPercent { get; set; }
        public long MemoryUsedBytes { get; set; }
        public long MemoryTotalBytes { get; set; }
        public long SystemDriveFreeBytes { get; set; }
        public int ProcessCount { get; set; }
        public IList<ResourceProcess> Processes { get; set; }
    }

    public sealed class ResourceMonitorService
    {
        private ulong _previousIdle;
        private ulong _previousKernel;
        private ulong _previousUser;
        private DateTime _previousSample = DateTime.UtcNow;
        private readonly Dictionary<int, TimeSpan> _previousProcessTimes = new Dictionary<int, TimeSpan>();

        public ResourceSnapshot Capture()
        {
            double cpu = ReadCpu();
            var memory = new MemoryStatusEx();
            memory.Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
            GlobalMemoryStatusEx(ref memory);

            DateTime now = DateTime.UtcNow;
            double elapsedMs = Math.Max(1, (now - _previousSample).TotalMilliseconds);
            var nextTimes = new Dictionary<int, TimeSpan>();
            var rows = new List<ResourceProcess>();

            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    TimeSpan total = process.TotalProcessorTime;
                    nextTimes[process.Id] = total;
                    TimeSpan previous;
                    double processCpu = _previousProcessTimes.TryGetValue(process.Id, out previous)
                        ? Math.Max(0, (total - previous).TotalMilliseconds / elapsedMs / Environment.ProcessorCount * 100d)
                        : 0;
                    rows.Add(new ResourceProcess
                    {
                        Name = process.ProcessName,
                        Id = process.Id,
                        CpuPercent = Math.Min(100, processCpu),
                        MemoryBytes = process.WorkingSet64
                    });
                }
                catch { }
                finally { process.Dispose(); }
            }

            _previousSample = now;
            _previousProcessTimes.Clear();
            foreach (var pair in nextTimes) _previousProcessTimes[pair.Key] = pair.Value;

            string root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            return new ResourceSnapshot
            {
                CpuPercent = cpu,
                MemoryPercent = memory.MemoryLoad,
                MemoryTotalBytes = (long)memory.TotalPhysical,
                MemoryUsedBytes = (long)(memory.TotalPhysical - memory.AvailablePhysical),
                SystemDriveFreeBytes = new DriveInfo(root).AvailableFreeSpace,
                ProcessCount = rows.Count,
                Processes = rows.OrderByDescending(p => p.CpuPercent).ThenByDescending(p => p.MemoryBytes).Take(12).ToList()
            };
        }

        private double ReadCpu()
        {
            FileTime idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return 0;
            ulong idleValue = ToUInt64(idle), kernelValue = ToUInt64(kernel), userValue = ToUInt64(user);
            bool firstSample = _previousKernel == 0 && _previousUser == 0;
            ulong idleDelta = idleValue - _previousIdle;
            ulong totalDelta = (kernelValue - _previousKernel) + (userValue - _previousUser);
            _previousIdle = idleValue; _previousKernel = kernelValue; _previousUser = userValue;
            if (firstSample || totalDelta == 0) return 0;
            return Math.Max(0, Math.Min(100, (1d - idleDelta / (double)totalDelta) * 100d));
        }

        private static ulong ToUInt64(FileTime value) { return ((ulong)value.High << 32) | value.Low; }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileTime { public uint Low; public uint High; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhysical;
            public ulong AvailablePhysical;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
    }
}
