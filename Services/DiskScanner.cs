using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class DiskScanner
    {
        public void Scan(CleanupItem item, CancellationToken token)
        {
            item.SizeBytes = GetDirectorySize(item.Path, item.SearchPattern, item.Recursive, item.MinimumAgeHours, token);
        }

        private static long GetDirectorySize(string root, string itemPattern, bool recursive, int minimumAgeHours, CancellationToken token)
        {
            if (!Directory.Exists(root)) return 0;

            long total = 0;
            var pending = new Stack<string>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string current = pending.Pop();

                try
                {
                    foreach (string file in Directory.EnumerateFiles(current, string.IsNullOrWhiteSpace(itemPattern) ? "*" : itemPattern))
                    {
                        token.ThrowIfCancellationRequested();
                        try { if (SafeCleaner.IsFileEligible(root, file, minimumAgeHours)) total += new FileInfo(file).Length; } catch { }
                    }

                    if (!recursive) continue;
                    foreach (string directory in Directory.EnumerateDirectories(current))
                    {
                        try
                        {
                            var attributes = File.GetAttributes(directory);
                            if ((attributes & FileAttributes.ReparsePoint) == 0 && !SafeCleaner.IsSensitiveName(Path.GetFileName(directory))) pending.Push(directory);
                        }
                        catch { }
                    }
                }
                catch { }
            }

            return total;
        }
    }
}
