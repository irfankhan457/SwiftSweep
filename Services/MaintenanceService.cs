using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class MaintenanceService
    {
        private readonly string _root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftSweep");
        private string SettingsPath { get { return Path.Combine(_root, "maintenance.json"); } }
        public string LogPath { get { return Path.Combine(_root, "maintenance.log"); } }

        public MaintenanceSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return new MaintenanceSettings();
                return new JavaScriptSerializer().Deserialize<MaintenanceSettings>(File.ReadAllText(SettingsPath)) ?? new MaintenanceSettings();
            }
            catch { return new MaintenanceSettings(); }
        }

        public void SaveAndApply(MaintenanceSettings settings, string executablePath)
        {
            Validate(settings);
            Directory.CreateDirectory(_root);
            File.WriteAllText(SettingsPath, new JavaScriptSerializer().Serialize(settings));
            var scheduler = new ScheduleService();
            if (settings.Enabled) scheduler.Create(settings.Frequency, settings.Time, executablePath, settings.WeeklyDay);
            else scheduler.Remove();
            AppendLog("Maintenance settings saved. Enabled=" + settings.Enabled + ".");
        }

        public long RunScheduled()
        {
            MaintenanceSettings settings = Load();
            var items = CleanupCatalog.Create().Where(i => i.IsSelected && !i.RequiresAdministrator && !i.IsDeveloperCache).ToList();
            if (settings.IncludeCommunityDefinitions)
            {
                foreach (CommunityDefinitionInfo definition in new CommunityDefinitionService().LoadAll().Where(d => d.IsValid))
                    items.AddRange(definition.AutomaticItems);
            }
            long deleted = new SafeCleaner().Clean(items);
            AppendLog("Scheduled maintenance deleted " + deleted + " bytes from " + items.Count + " validated locations.");
            TrimLog(settings.LogRetentionDays);
            return deleted;
        }

        public string LastLogLine()
        {
            try { return File.Exists(LogPath) ? File.ReadLines(LogPath).LastOrDefault() ?? "No maintenance runs recorded." : "No maintenance runs recorded."; }
            catch { return "Maintenance history unavailable."; }
        }

        private static void Validate(MaintenanceSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            DateTime parsed;
            if (!DateTime.TryParseExact(settings.Time, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsed)) throw new InvalidDataException("Maintenance time must use HH:mm format.");
            if (settings.LogRetentionDays < 7 || settings.LogRetentionDays > 365) throw new InvalidDataException("Log retention must be between 7 and 365 days.");
            if (!string.IsNullOrWhiteSpace(settings.UpdateManifestUrl))
            {
                Uri uri; if (!Uri.TryCreate(settings.UpdateManifestUrl, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException("Update manifest URL must use HTTPS.");
            }
        }

        private void AppendLog(string message)
        {
            Directory.CreateDirectory(_root);
            File.AppendAllText(LogPath, DateTime.Now.ToString("s") + " | " + message + Environment.NewLine);
        }

        private void TrimLog(int retentionDays)
        {
            try
            {
                if (!File.Exists(LogPath)) return;
                DateTime cutoff = DateTime.Now.AddDays(-Math.Max(7, retentionDays));
                string[] kept = File.ReadAllLines(LogPath).Where(line => { DateTime date; return line.Length < 19 || !DateTime.TryParse(line.Substring(0, 19), out date) || date >= cutoff; }).ToArray();
                File.WriteAllLines(LogPath, kept);
            }
            catch { }
        }
    }
}
