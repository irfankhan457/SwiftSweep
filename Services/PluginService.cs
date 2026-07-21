using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SwiftSweep.Models;
using SwiftSweep.Plugins;

namespace SwiftSweep.Services
{
    public sealed class PluginService
    {
        private readonly List<ISwiftSweepPlugin> _loaded = new List<ISwiftSweepPlugin>();
        public IList<ISwiftSweepPlugin> LoadedPlugins { get { return _loaded.AsReadOnly(); } }

        public IList<PluginInfo> Discover()
        {
            _loaded.Clear();
            var results = new List<PluginInfo>();
            foreach (string folder in PluginFolders())
            {
                Directory.CreateDirectory(folder);
                foreach (string file in Directory.GetFiles(folder, "*.dll")) results.Add(LoadOne(file));
            }
            return results.GroupBy(p => p.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(p => p.Name).ToList();
        }

        public IEnumerable<CleanupItem> GetCleanupItems()
        {
            foreach (ISwiftSweepPlugin plugin in _loaded)
            {
                IEnumerable<CleanupItem> items;
                try { items = plugin.GetCleanupItems() ?? Enumerable.Empty<CleanupItem>(); } catch { continue; }
                foreach (CleanupItem item in items.Take(100))
                {
                    CommunityDefinitionService.ValidateSafePath(item.Path);
                    CommunityDefinitionService.ValidatePattern(item.SearchPattern ?? "*");
                    item.IsSelected = false;
                    item.MinimumAgeHours = Math.Max(72, item.MinimumAgeHours);
                    item.Source = "Plugin: " + plugin.Id;
                    yield return item;
                }
            }
        }

        public IEnumerable<DiagnosticItem> GetDiagnostics()
        {
            foreach (ISwiftSweepPlugin plugin in _loaded)
            {
                IEnumerable<DiagnosticItem> items;
                try { items = plugin.GetDiagnostics() ?? Enumerable.Empty<DiagnosticItem>(); } catch { continue; }
                foreach (DiagnosticItem item in items.Take(50)) yield return item;
            }
        }

        private PluginInfo LoadOne(string file)
        {
            SignatureResult signature = SignatureVerifier.Verify(file);
            var info = new PluginInfo { Name = Path.GetFileNameWithoutExtension(file), Path = file, Publisher = signature.Publisher, IsTrusted = signature.IsTrusted };
            if (!signature.IsTrusted) { info.Status = "Blocked: untrusted signature"; info.Description = signature.Error; return info; }
            try
            {
                Assembly assembly = Assembly.LoadFrom(file);
                var types = assembly.GetTypes().Where(t => typeof(ISwiftSweepPlugin).IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null).ToList();
                if (types.Count == 0) throw new InvalidDataException("No ISwiftSweepPlugin implementation found.");
                foreach (Type type in types)
                {
                    var plugin = (ISwiftSweepPlugin)Activator.CreateInstance(type);
                    _loaded.Add(plugin);
                    info.Name = plugin.Name; info.Version = plugin.Version; info.Description = plugin.Description;
                }
                info.Status = "Loaded";
            }
            catch (Exception ex) { info.Status = "Blocked: load error"; info.Description = ex.Message; info.IsTrusted = false; }
            return info;
        }

        private static IEnumerable<string> PluginFolders()
        {
            yield return Path.Combine(Path.GetDirectoryName(typeof(PluginService).Assembly.Location), "Plugins");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftSweep", "Plugins");
        }
    }
}
