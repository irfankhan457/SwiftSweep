using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class CommunityDefinitionService
    {
        public IList<CommunityDefinitionInfo> LoadAll()
        {
            var results = new List<CommunityDefinitionInfo>();
            foreach (string folder in DefinitionFolders())
            {
                Directory.CreateDirectory(folder);
                foreach (string file in Directory.GetFiles(folder, "*.json")) results.Add(LoadOne(file));
            }
            return results.GroupBy(i => i.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(i => i.Name).ToList();
        }

        public CommunityDefinitionInfo LoadOne(string file)
        {
            var info = new CommunityDefinitionInfo { Path = file, Name = Path.GetFileNameWithoutExtension(file), Status = "Rejected" };
            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 };
                DefinitionDocument document = serializer.Deserialize<DefinitionDocument>(File.ReadAllText(file));
                if (document == null || document.SchemaVersion != 1) throw new InvalidDataException("Only schema version 1 is supported.");
                if (string.IsNullOrWhiteSpace(document.Id) || !Regex.IsMatch(document.Id, "^[a-zA-Z0-9_.-]{3,80}$")) throw new InvalidDataException("Definition id is invalid.");
                if (string.IsNullOrWhiteSpace(document.Name)) throw new InvalidDataException("Definition name is required.");
                if (document.Rules == null || document.Rules.Count == 0 || document.Rules.Count > 50) throw new InvalidDataException("Definitions must contain 1-50 rules.");

                info.Id = document.Id; info.Name = document.Name; info.Publisher = document.Publisher ?? "Community";
                foreach (DefinitionRule rule in document.Rules)
                {
                    string path = ExpandPath(rule.Path);
                    ValidateSafePath(path);
                    ValidatePattern(rule.Pattern);
                    var item = new CleanupItem
                    {
                        Name = string.IsNullOrWhiteSpace(rule.Name) ? document.Name : rule.Name,
                        Category = "Community definition",
                        Path = path,
                        SearchPattern = rule.Pattern,
                        Recursive = rule.Recursive,
                        RequiresAdministrator = rule.RequiresAdministrator,
                        IsDeveloperCache = rule.DeveloperCache,
                        IsSelected = false,
                        MinimumAgeHours = 72,
                        Source = document.Id
                    };
                    info.Items.Add(item);
                    if (rule.AllowAutomatic && !rule.RequiresAdministrator) info.AutomaticItems.Add(item);
                }
                info.IsValid = true; info.Status = "Validated"; info.Error = "";
            }
            catch (Exception ex) { info.IsValid = false; info.Status = "Rejected"; info.Error = ex.Message; }
            return info;
        }

        public static void ValidateSafePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("Rule path is empty.");
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
            string user = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).TrimEnd(Path.DirectorySeparatorChar);
            string local = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)).TrimEnd(Path.DirectorySeparatorChar);
            string roaming = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)).TrimEnd(Path.DirectorySeparatorChar);
            string windows = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd(Path.DirectorySeparatorChar);
            string windowsTemp = Path.Combine(windows, "Temp");
            string programFiles = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)).TrimEnd(Path.DirectorySeparatorChar);
            string programFilesX86 = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)).TrimEnd(Path.DirectorySeparatorChar);
            string[] segments = full.Split(Path.DirectorySeparatorChar);
            string[] blockedSegments = { "credentials", "password", "passwords", "cookies", "login data", "web data", "local state", "wallet", "tokens", "sessions", "profiles", "documents", "desktop", "downloads", "onedrive", "pictures", "videos", "music", "user data", ".ssh", ".gnupg", "settings" };
            if (segments.Any(segment => blockedSegments.Contains(segment, StringComparer.OrdinalIgnoreCase)))
                throw new InvalidDataException("Rule path contains a protected profile or sensitive-data folder: " + full);

            string leaf = Path.GetFileName(full);
            string[] approvedLeaves = { "temp", "tmp", "cache", "caches", "cacheddata", "code cache", "gpucache", "dawncache", "shadercache", "dxcache", "glcache", "crashdumps", "logs", "log", "npm-cache", "repository", "packages" };
            bool exactBuiltIn = CleanupCatalog.Create().Any(item => CleanupCatalog.IsApprovedBuiltIn(item)
                && Path.GetFullPath(item.Path).TrimEnd(Path.DirectorySeparatorChar).Equals(full, StringComparison.OrdinalIgnoreCase));
            bool appCache = (full.StartsWith(local + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || full.StartsWith(roaming + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                && approvedLeaves.Contains(leaf, StringComparer.OrdinalIgnoreCase);
            bool insideWindowsTemp = full.Equals(windowsTemp, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(windowsTemp + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            bool allowed = exactBuiltIn || appCache || insideWindowsTemp;
            if (!allowed || full.Equals(user, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(programFiles + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(programFilesX86 + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Rule path is outside approved cache roots: " + full);
        }

        public static void ValidatePattern(string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern) || pattern.Contains("..") || pattern.Contains("\\") || pattern.Contains("/") || pattern.IndexOfAny(Path.GetInvalidFileNameChars().Where(c => c != '*' && c != '?').ToArray()) >= 0)
                throw new InvalidDataException("Search pattern must be a file-name wildcard without directories.");
        }

        private static string ExpandPath(string path)
        {
            string expanded = Environment.ExpandEnvironmentVariables(path ?? "");
            expanded = expanded.Replace("{UserProfile}", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
                .Replace("{LocalAppData}", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
                .Replace("{AppData}", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData))
                .Replace("{ProgramData}", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData))
                .Replace("{Windows}", Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            return Path.GetFullPath(expanded);
        }

        private static IEnumerable<string> DefinitionFolders()
        {
            yield return Path.Combine(Path.GetDirectoryName(typeof(CommunityDefinitionService).Assembly.Location), "CommunityDefinitions");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftSweep", "CommunityDefinitions");
        }

        private sealed class DefinitionDocument { public int SchemaVersion { get; set; } public string Id { get; set; } public string Name { get; set; } public string Publisher { get; set; } public List<DefinitionRule> Rules { get; set; } }
        private sealed class DefinitionRule { public string Name { get; set; } public string Path { get; set; } public string Pattern { get; set; } = "*"; public bool Recursive { get; set; } = true; public bool RequiresAdministrator { get; set; } public bool DeveloperCache { get; set; } public bool AllowAutomatic { get; set; } }
    }
}
