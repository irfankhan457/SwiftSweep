using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class SafeCleaner
    {
        private static readonly string[] SensitiveTokens = { "password", "credential", "cookie", "login", "token", "wallet", "session", "secret", "keychain", "authentication", "setting", "config", "profile", "account" };
        private static readonly HashSet<string> SensitiveExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pfx", ".p12", ".pem", ".key", ".kdbx", ".wallet", ".ovpn", ".db", ".sqlite", ".sqlite3"
        };

        public bool IsAdministrator()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        public Process StartElevatedCleanup(IEnumerable<CleanupItem> items)
        {
            var selected = items == null ? new List<CleanupItem>() : items.ToList();
            if (selected.Count == 0 || selected.Any(item => !CleanupCatalog.IsWindowsTemp(item)))
                throw new InvalidOperationException("Only the built-in Windows Temp cleanup can run with Administrator access. External elevated cleanup rules are blocked.");

            return Process.Start(new ProcessStartInfo
            {
                FileName = Process.GetCurrentProcess().MainModule.FileName,
                Arguments = "--elevated-clean windows-temp",
                UseShellExecute = true,
                Verb = "runas"
            });
        }

        public void RestartElevated()
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = Process.GetCurrentProcess().MainModule.FileName,
                UseShellExecute = true,
                Verb = "runas"
            });
        }

        public static int RunElevatedCleanup(string[] args)
        {
            try
            {
                if (args == null || args.Length != 2 || args[0] != "--elevated-clean" || args[1] != "windows-temp") return 2;
                var cleaner = new SafeCleaner();
                if (!cleaner.IsAdministrator()) return 3;
                CleanupItem item = CleanupCatalog.Create().Single(CleanupCatalog.IsWindowsTemp);
                cleaner.Clean(new[] { item });
                return 0;
            }
            catch { return 1; }
        }

        public long Clean(IEnumerable<CleanupItem> items)
        {
            long deleted = 0;
            foreach (CleanupItem item in items)
            {
                ValidateItem(item);
                if (!Directory.Exists(item.Path)) continue;
                deleted += CleanDirectoryContents(item.Path, item.SearchPattern, item.Recursive, item.MinimumAgeHours);
            }
            return deleted;
        }

        public void ValidateItem(CleanupItem item)
        {
            if (item == null) throw new InvalidDataException("Cleanup item is missing.");
            CommunityDefinitionService.ValidatePattern(item.SearchPattern ?? "*");
            if (CleanupCatalog.IsApprovedBuiltIn(item)) { }
            else CommunityDefinitionService.ValidateSafePath(item.Path);

            string full = Path.GetFullPath(item.Path).TrimEnd(Path.DirectorySeparatorChar);
            if (IsDangerousRoot(full)) throw new InvalidDataException("Cleanup root is protected: " + full);
            if (Directory.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Cleanup roots that are links or junctions are blocked: " + full);
            if (item.MinimumAgeHours < 24) item.MinimumAgeHours = 24;
        }

        private static long CleanDirectoryContents(string root, string searchPattern, bool recursive, int minimumAgeHours)
        {
            long deleted = 0;
            var directories = new List<string>();
            IEnumerable<string> files = EnumerateFilesSafely(root, directories, searchPattern, recursive, minimumAgeHours);

            foreach (string file in files)
            {
                try
                {
                    var info = new FileInfo(file);
                    long length = info.Length;
                    info.Delete();
                    deleted += length;
                }
                catch { }
            }

            foreach (string directory in directories.OrderByDescending(p => p.Length))
            {
                try { Directory.Delete(directory, false); } catch { }
            }

            return deleted;
        }

        private static IEnumerable<string> EnumerateFilesSafely(string root, List<string> directories, string searchPattern, bool recursive, int minimumAgeHours)
        {
            var results = new List<string>();
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                try
                {
                    results.AddRange(Directory.EnumerateFiles(current, string.IsNullOrWhiteSpace(searchPattern) ? "*" : searchPattern)
                        .Where(file => IsFileEligible(root, file, minimumAgeHours)));
                    if (!recursive) continue;
                    foreach (string child in Directory.EnumerateDirectories(current))
                    {
                        try
                        {
                            FileAttributes attributes = File.GetAttributes(child);
                            if ((attributes & FileAttributes.ReparsePoint) == 0 && !IsSensitiveName(Path.GetFileName(child)))
                            {
                                pending.Push(child);
                                directories.Add(child);
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return results;
        }

        public static bool IsFileEligible(string root, string file, int minimumAgeHours)
        {
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
                string fullFile = Path.GetFullPath(file);
                if (!fullFile.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;

                FileAttributes attributes = File.GetAttributes(fullFile);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.ReadOnly | FileAttributes.Encrypted)) != 0) return false;
                string relative = fullFile.Substring(fullRoot.Length + 1);
                if (relative.Split(Path.DirectorySeparatorChar).Any(IsSensitiveName)) return false;
                if (SensitiveExtensions.Contains(Path.GetExtension(fullFile))) return false;

                DateTime cutoff = DateTime.UtcNow.AddHours(-Math.Max(24, minimumAgeHours));
                return File.GetLastWriteTimeUtc(fullFile) <= cutoff;
            }
            catch { return false; }
        }

        public static bool IsSensitiveName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string normalized = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            return SensitiveTokens.Any(token => normalized.IndexOf(token, StringComparison.Ordinal) >= 0);
        }

        private static bool IsDangerousRoot(string path)
        {
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
            if (full.Length <= 3) return true;
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd(Path.DirectorySeparatorChar);
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).TrimEnd(Path.DirectorySeparatorChar);
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd(Path.DirectorySeparatorChar);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData).TrimEnd(Path.DirectorySeparatorChar);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData).TrimEnd(Path.DirectorySeparatorChar);
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData).TrimEnd(Path.DirectorySeparatorChar);
            return full.Equals(windows, StringComparison.OrdinalIgnoreCase)
                || full.Equals(programFiles, StringComparison.OrdinalIgnoreCase)
                || full.Equals(user, StringComparison.OrdinalIgnoreCase)
                || full.Equals(local, StringComparison.OrdinalIgnoreCase)
                || full.Equals(roaming, StringComparison.OrdinalIgnoreCase)
                || full.Equals(programData, StringComparison.OrdinalIgnoreCase)
                || full.Equals(Path.Combine(windows, "System32"), StringComparison.OrdinalIgnoreCase);
        }
    }
}
