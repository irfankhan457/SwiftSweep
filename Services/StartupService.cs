using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class StartupService
    {
        private const string BackupRoot = @"Software\SwiftSweep\DisabledStartup";

        public IList<StartupItem> Scan()
        {
            var items = new List<StartupItem>();
            ReadRegistry(items, RegistryHive.CurrentUser, RegistryView.Default, @"Software\Microsoft\Windows\CurrentVersion\Run", false);
            ReadRegistry(items, RegistryHive.CurrentUser, RegistryView.Default, @"Software\Microsoft\Windows\CurrentVersion\RunOnce", false);
            ReadRegistry(items, RegistryHive.LocalMachine, RegistryView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Run", true);
            ReadRegistry(items, RegistryHive.LocalMachine, RegistryView.Registry32, @"Software\Microsoft\Windows\CurrentVersion\Run", true);
            ReadStartupFolder(items, Environment.GetFolderPath(Environment.SpecialFolder.Startup), false);
            ReadStartupFolder(items, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), true);
            ReadDisabled(items);
            return items.OrderByDescending(i => i.IsEnabled).ThenBy(i => i.Name).ToList();
        }

        public void Disable(StartupItem item)
        {
            if (!item.IsEnabled) return;
            string id = Guid.NewGuid().ToString("N");
            using (RegistryKey backup = Registry.CurrentUser.CreateSubKey(BackupRoot + "\\" + id))
            {
                backup.SetValue("Name", item.Name ?? "");
                backup.SetValue("Command", item.Command ?? "");
                backup.SetValue("Location", item.Location ?? "");
                backup.SetValue("Type", item.Type ?? "");
                backup.SetValue("RequiresAdministrator", item.RequiresAdministrator ? 1 : 0, RegistryValueKind.DWord);
            }

            try
            {
                if (item.Type == "Registry") DeleteRegistryValue(item, id);
                else if (item.Type == "Startup folder") MoveStartupFileToBackup(item, id);
                else throw new InvalidOperationException("Unsupported startup item type.");
            }
            catch
            {
                Registry.CurrentUser.DeleteSubKeyTree(BackupRoot + "\\" + id, false);
                throw;
            }
        }

        public void Restore(StartupItem item)
        {
            if (item.IsEnabled) return;
            using (RegistryKey backup = Registry.CurrentUser.OpenSubKey(BackupRoot + "\\" + item.Id))
            {
                if (backup == null) throw new InvalidOperationException("The startup backup no longer exists.");
                string type = Convert.ToString(backup.GetValue("Type"));
                if (type == "Registry") RestoreRegistryValue(backup);
                else if (type == "Startup folder") RestoreStartupFile(backup);
                else throw new InvalidOperationException("Unsupported startup backup type.");
            }
            Registry.CurrentUser.DeleteSubKeyTree(BackupRoot + "\\" + item.Id, false);
        }

        private static void ReadRegistry(List<StartupItem> items, RegistryHive hive, RegistryView view, string path, bool admin)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(path))
                {
                    if (key == null) return;
                    foreach (string name in key.GetValueNames())
                    {
                        items.Add(new StartupItem
                        {
                            Id = hive + "|" + view + "|" + path + "|" + name,
                            Name = string.IsNullOrEmpty(name) ? "(Default)" : name,
                            Command = Convert.ToString(key.GetValue(name, "", RegistryValueOptions.DoNotExpandEnvironmentNames)),
                            Location = hive + "\\" + path + " [" + view + "]",
                            Type = "Registry",
                            IsEnabled = true,
                            RequiresAdministrator = admin
                        });
                    }
                }
            }
            catch { }
        }

        private static void ReadStartupFolder(List<StartupItem> items, string folder, bool admin)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
            try
            {
                foreach (string file in Directory.GetFiles(folder))
                {
                    items.Add(new StartupItem
                    {
                        Id = file,
                        Name = Path.GetFileNameWithoutExtension(file),
                        Command = file,
                        Location = folder,
                        Type = "Startup folder",
                        IsEnabled = true,
                        RequiresAdministrator = admin
                    });
                }
            }
            catch { }
        }

        private static void ReadDisabled(List<StartupItem> items)
        {
            using (RegistryKey root = Registry.CurrentUser.OpenSubKey(BackupRoot))
            {
                if (root == null) return;
                foreach (string id in root.GetSubKeyNames())
                {
                    using (RegistryKey key = root.OpenSubKey(id))
                    {
                        if (key == null) continue;
                        items.Add(new StartupItem
                        {
                            Id = id,
                            Name = Convert.ToString(key.GetValue("Name")),
                            Command = Convert.ToString(key.GetValue("Command")),
                            Location = Convert.ToString(key.GetValue("Location")),
                            Type = Convert.ToString(key.GetValue("Type")),
                            IsEnabled = false,
                            RequiresAdministrator = Convert.ToInt32(key.GetValue("RequiresAdministrator", 0)) == 1
                        });
                    }
                }
            }
        }

        private static void DeleteRegistryValue(StartupItem item, string backupId)
        {
            string[] parts = item.Id.Split('|');
            RegistryHive hive = (RegistryHive)Enum.Parse(typeof(RegistryHive), parts[0]);
            RegistryView view = (RegistryView)Enum.Parse(typeof(RegistryView), parts[1]);
            string path = parts[2];
            string valueName = parts[3];
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey key = baseKey.OpenSubKey(path, true))
            {
                if (key == null) throw new InvalidOperationException("Startup registry key is unavailable.");
                RegistryValueKind valueKind = key.GetValueKind(valueName);
                using (RegistryKey backup = Registry.CurrentUser.OpenSubKey(BackupRoot + "\\" + backupId, true))
                {
                    if (backup != null) backup.SetValue("ValueKind", valueKind.ToString());
                }
                key.DeleteValue(valueName, false);
            }
            using (RegistryKey backup = Registry.CurrentUser.OpenSubKey(BackupRoot + "\\" + backupId, true))
            {
                if (backup != null)
                {
                    backup.SetValue("Hive", hive.ToString());
                    backup.SetValue("View", view.ToString());
                    backup.SetValue("RegistryPath", path);
                    backup.SetValue("ValueName", valueName);
                }
            }
        }

        private static void RestoreRegistryValue(RegistryKey backup)
        {
            RegistryHive hive = (RegistryHive)Enum.Parse(typeof(RegistryHive), Convert.ToString(backup.GetValue("Hive")));
            RegistryView view = (RegistryView)Enum.Parse(typeof(RegistryView), Convert.ToString(backup.GetValue("View")));
            string path = Convert.ToString(backup.GetValue("RegistryPath"));
            string name = Convert.ToString(backup.GetValue("ValueName"));
            string command = Convert.ToString(backup.GetValue("Command"));
            RegistryValueKind valueKind;
            if (!Enum.TryParse(Convert.ToString(backup.GetValue("ValueKind", "String")), out valueKind)) valueKind = RegistryValueKind.String;
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey key = baseKey.CreateSubKey(path)) key.SetValue(name, command, valueKind);
        }

        private static void MoveStartupFileToBackup(StartupItem item, string id)
        {
            string backupFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftSweep", "DisabledStartup");
            Directory.CreateDirectory(backupFolder);
            string destination = Path.Combine(backupFolder, id + Path.GetExtension(item.Command));
            File.Move(item.Command, destination);
            using (RegistryKey backup = Registry.CurrentUser.OpenSubKey(BackupRoot + "\\" + id, true)) backup.SetValue("BackupFile", destination);
        }

        private static void RestoreStartupFile(RegistryKey backup)
        {
            string source = Convert.ToString(backup.GetValue("BackupFile"));
            string original = Convert.ToString(backup.GetValue("Command"));
            Directory.CreateDirectory(Path.GetDirectoryName(original));
            File.Move(source, original);
        }
    }
}
