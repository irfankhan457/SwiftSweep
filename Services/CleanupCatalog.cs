using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public static class CleanupCatalog
    {
        public static IEnumerable<CleanupItem> Create()
        {
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            yield return Item("User temporary files", "Temporary files", Path.Combine(local, "Temp"), true, false, false, 48);
            yield return Item("Windows temporary files", "Temporary files", Path.Combine(windows, "Temp"), false, true, false, 168);
            yield return Item("Crash dumps", "Diagnostics", Path.Combine(local, "CrashDumps"), true, false, false, 72);
            yield return Item("DirectX shader cache", "Graphics cache", Path.Combine(local, "D3DSCache"), true, false, false, 72);
            yield return Item("NVIDIA shader cache", "Graphics cache", Path.Combine(local, "NVIDIA", "DXCache"), true, false, false, 72);
            yield return Item("npm cache", "Developer cache", ResolveNpmCache(local), false, false, true, 24);
            yield return Item("Maven repository", "Developer cache", Path.Combine(user, ".m2", "repository"), false, false, true, 24);
            yield return Item("Gradle caches", "Developer cache", ResolveGradleCache(user), false, false, true, 24);
            yield return Item("NuGet packages", "Developer cache", Path.Combine(user, ".nuget", "packages"), false, false, true, 24);
            yield return Item("pip cache", "Developer cache", Path.Combine(local, "pip", "Cache"), false, false, true, 24);
            yield return Item("VS Code cache", "Developer cache", Path.Combine(roaming, "Code", "Cache"), false, false, true, 24);
            yield return Item("VS Code cached data", "Developer cache", Path.Combine(roaming, "Code", "CachedData"), false, false, true, 24);
        }

        private static CleanupItem Item(string name, string category, string path, bool selected, bool admin, bool developer, int minimumAgeHours)
        {
            return new CleanupItem
            {
                Name = name,
                Category = category,
                Path = path,
                IsSelected = selected,
                RequiresAdministrator = admin,
                IsDeveloperCache = developer,
                MinimumAgeHours = minimumAgeHours
            };
        }

        public static bool IsApprovedBuiltIn(CleanupItem item)
        {
            if (item == null || !string.Equals(item.Source, "Built-in", StringComparison.Ordinal)) return false;
            string path;
            try { path = Path.GetFullPath(item.Path).TrimEnd(Path.DirectorySeparatorChar); }
            catch { return false; }
            return Create().Any(approved =>
            {
                string approvedPath = Path.GetFullPath(approved.Path).TrimEnd(Path.DirectorySeparatorChar);
                return path.Equals(approvedPath, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(item.Name, approved.Name, StringComparison.Ordinal)
                    && item.RequiresAdministrator == approved.RequiresAdministrator
                    && HasSafeBuiltInShape(approved, approvedPath);
            });
        }

        private static bool HasSafeBuiltInShape(CleanupItem item, string fullPath)
        {
            if (!item.IsDeveloperCache) return true;
            string user = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).TrimEnd(Path.DirectorySeparatorChar);
            string local = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)).TrimEnd(Path.DirectorySeparatorChar);
            if (item.Name == "npm cache")
            {
                string parent = Path.GetFileName(Path.GetDirectoryName(fullPath));
                return fullPath.StartsWith(local + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(parent, "DevCaches", StringComparison.OrdinalIgnoreCase);
            }
            if (item.Name == "Gradle caches")
            {
                string parent = Path.GetFileName(Path.GetDirectoryName(fullPath));
                string grandParent = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(fullPath)));
                return fullPath.StartsWith(Path.Combine(user, ".gradle") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || (string.Equals(parent, "Gradle", StringComparison.OrdinalIgnoreCase) && string.Equals(grandParent, "DevCaches", StringComparison.OrdinalIgnoreCase));
            }
            return true;
        }

        public static bool IsWindowsTemp(CleanupItem item)
        {
            if (!IsApprovedBuiltIn(item)) return false;
            string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");
            return Path.GetFullPath(item.Path).TrimEnd(Path.DirectorySeparatorChar)
                .Equals(Path.GetFullPath(expected).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }

        private static string ResolveNpmCache(string local)
        {
            string configured = Environment.GetEnvironmentVariable("npm_config_cache");
            return string.IsNullOrWhiteSpace(configured) ? Path.Combine(local, "npm-cache") : configured;
        }

        private static string ResolveGradleCache(string user)
        {
            string configured = Environment.GetEnvironmentVariable("GRADLE_USER_HOME");
            return string.IsNullOrWhiteSpace(configured) ? Path.Combine(user, ".gradle", "caches") : Path.Combine(configured, "caches");
        }
    }
}
