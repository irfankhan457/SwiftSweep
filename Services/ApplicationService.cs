using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class ApplicationService
    {
        public IList<ApplicationInfo> Scan()
        {
            var apps = new List<ApplicationInfo>();
            Read(apps, RegistryHive.LocalMachine, RegistryView.Registry64, true);
            Read(apps, RegistryHive.LocalMachine, RegistryView.Registry32, true);
            Read(apps, RegistryHive.CurrentUser, RegistryView.Default, false);
            return apps.Where(a => !string.IsNullOrWhiteSpace(a.Name))
                .GroupBy(a => (a.Name + "|" + a.Version).ToLowerInvariant())
                .Select(g => g.OrderByDescending(a => a.SizeBytes).First())
                .OrderBy(a => a.Name).ToList();
        }

        public void LaunchUninstaller(ApplicationInfo app)
        {
            if (string.IsNullOrWhiteSpace(app.UninstallCommand))
            {
                Process.Start(new ProcessStartInfo("appwiz.cpl") { UseShellExecute = true });
                return;
            }

            string command = Environment.ExpandEnvironmentVariables(app.UninstallCommand.Trim());
            if (command.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0)
                command = command.Replace(" /I", " /X").Replace(" /i", " /X");

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c start \"\" " + command,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }

        private static void Read(List<ApplicationInfo> apps, RegistryHive hive, RegistryView view, bool admin)
        {
            const string path = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey root = baseKey.OpenSubKey(path))
                {
                    if (root == null) return;
                    foreach (string subName in root.GetSubKeyNames())
                    {
                        using (RegistryKey key = root.OpenSubKey(subName))
                        {
                            if (key == null || Convert.ToInt32(key.GetValue("SystemComponent", 0)) == 1) continue;
                            string name = Convert.ToString(key.GetValue("DisplayName"));
                            if (string.IsNullOrWhiteSpace(name)) continue;
                            long sizeKb = 0; long.TryParse(Convert.ToString(key.GetValue("EstimatedSize", 0)), out sizeKb);
                            apps.Add(new ApplicationInfo
                            {
                                Name = name,
                                Version = Convert.ToString(key.GetValue("DisplayVersion")),
                                Publisher = Convert.ToString(key.GetValue("Publisher")),
                                InstallLocation = Convert.ToString(key.GetValue("InstallLocation")),
                                UninstallCommand = Convert.ToString(key.GetValue("UninstallString")),
                                SizeBytes = sizeKb * 1024,
                                RequiresAdministrator = admin
                            });
                        }
                    }
                }
            }
            catch { }
        }
    }
}
