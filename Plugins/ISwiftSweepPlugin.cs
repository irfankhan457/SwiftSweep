using System.Collections.Generic;
using SwiftSweep.Models;

namespace SwiftSweep.Plugins
{
    public interface ISwiftSweepPlugin
    {
        string Id { get; }
        string Name { get; }
        string Version { get; }
        string Description { get; }
        IEnumerable<CleanupItem> GetCleanupItems();
        IEnumerable<DiagnosticItem> GetDiagnostics();
    }
}
