using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class IntegrationService
    {
        public IList<IntegrationItem> Scan()
        {
            var items = new List<IntegrationItem>();
            AddDocker(items);
            AddUnity(items);
            AddWsl(items);
            return items.OrderBy(i => i.Type).ThenBy(i => i.Name).ToList();
        }

        private static void AddDocker(List<IntegrationItem> items)
        {
            string source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Docker", "wsl");
            if (!Directory.Exists(source)) return;
            bool linked = IsReparsePoint(source);
            string actual = linked ? ResolveFinalPath(source) : source;
            bool running = Process.GetProcesses().Any(p => p.ProcessName.IndexOf("docker", StringComparison.OrdinalIgnoreCase) >= 0);
            items.Add(new IntegrationItem
            {
                Name = "Docker Desktop WSL data",
                Type = "Docker",
                CurrentPath = actual,
                SuggestedPath = @"D:\DockerData\wsl",
                SizeBytes = GetSize(actual),
                Status = linked ? "Relocated (compatibility junction active)" : (running ? "Docker is running" : "Ready for safe relocation"),
                Recommendation = linked ? "Docker data is already outside C:. No action is required." : (running ? "Quit Docker Desktop before preparing relocation." : "Relocate the complete WSL data folder as one verified transaction."),
                CanUseRelocationEngine = !linked && !running,
                RequiresAdministrator = false,
                AllowProtectedSource = false
            });
        }

        private static void AddUnity(List<IntegrationItem> items)
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Unity", "Hub", "Editor");
            if (!Directory.Exists(root)) return;
            bool running = Process.GetProcesses().Any(p => p.ProcessName.IndexOf("Unity", StringComparison.OrdinalIgnoreCase) >= 0);
            foreach (string version in Directory.GetDirectories(root))
            {
                bool linked = IsReparsePoint(version);
                string actual = linked ? ResolveFinalPath(version) : version;
                string name = Path.GetFileName(version);
                items.Add(new IntegrationItem
                {
                    Name = "Unity Editor " + name,
                    Type = "Unity",
                    CurrentPath = actual,
                    SuggestedPath = Path.Combine(@"D:\Unity\Hub\Editor", name),
                    SizeBytes = GetSize(actual),
                    Status = linked ? "Relocated (compatibility junction active)" : (running ? "Unity/Hub is running" : "Requires Administrator access"),
                    Recommendation = linked ? "This editor version is already outside C:." : (running ? "Close Unity Editor and Unity Hub first." : "Run SwiftSweep as Administrator, then prepare this integration."),
                    CanUseRelocationEngine = !linked && !running,
                    RequiresAdministrator = true,
                    AllowProtectedSource = true
                });
            }
        }

        private static void AddWsl(List<IntegrationItem> items)
        {
            using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss"))
            {
                if (root == null) return;
                foreach (string subName in root.GetSubKeyNames())
                {
                    using (RegistryKey key = root.OpenSubKey(subName))
                    {
                        string name = Convert.ToString(key.GetValue("DistributionName"));
                        string basePath = Environment.ExpandEnvironmentVariables(Convert.ToString(key.GetValue("BasePath")) ?? "");
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(basePath)) continue;
                        items.Add(new IntegrationItem
                        {
                            Name = name,
                            Type = "WSL",
                            CurrentPath = basePath,
                            SuggestedPath = Path.Combine(@"D:\WSL", Sanitize(name)),
                            SizeBytes = Directory.Exists(basePath) ? GetSize(basePath) : 0,
                            Status = "Managed by WSL",
                            Recommendation = "Use WSL's managed move command: wsl --manage \"" + name + "\" --move \"" + Path.Combine(@"D:\WSL", Sanitize(name)) + "\". Generic folder relocation is intentionally disabled.",
                            CanUseRelocationEngine = false,
                            RequiresAdministrator = false,
                            AllowProtectedSource = false
                        });
                    }
                }
            }
        }

        private static long GetSize(string root)
        {
            long total = 0; var pending = new Stack<string>(); pending.Push(root);
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                try
                {
                    foreach (string file in Directory.GetFiles(current)) { try { total += new FileInfo(file).Length; } catch { } }
                    foreach (string child in Directory.GetDirectories(current)) if (!IsReparsePoint(child)) pending.Push(child);
                }
                catch { }
            }
            return total;
        }

        private static bool IsReparsePoint(string path) { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        private static string Sanitize(string value) { foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_'); return value; }

        private static string ResolveFinalPath(string path)
        {
            using (SafeFileHandle handle = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0x02000000, IntPtr.Zero))
            {
                if (handle.IsInvalid) return path;
                var buffer = new System.Text.StringBuilder(1024);
                uint length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0) return path;
                string result = buffer.ToString();
                return result.StartsWith(@"\\?\") ? result.Substring(4) : result;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, System.Text.StringBuilder path, uint length, uint flags);
    }
}
