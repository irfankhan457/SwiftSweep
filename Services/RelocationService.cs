using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class RelocationService
    {
        private readonly string _recordsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftSweep", "Relocations");

        public RelocationService() { Directory.CreateDirectory(_recordsFolder); }

        public IList<RelocationRecord> LoadRecords()
        {
            var records = new List<RelocationRecord>();
            foreach (string file in Directory.GetFiles(_recordsFolder, "*.relocation"))
            {
                try { records.Add(ReadRecord(file)); } catch { }
            }
            return records.OrderByDescending(r => r.UpdatedAt).ToList();
        }

        public RelocationRecord Relocate(string sourcePath, string destinationPath, bool allowProtectedSource, string integrationType)
        {
            string source = Normalize(sourcePath);
            string destination = Normalize(destinationPath);
            Validate(source, destination, allowProtectedSource);

            FolderStats sourceStats = Inspect(source, true);
            DriveInfo destinationDrive = new DriveInfo(Path.GetPathRoot(destination));
            if (destinationDrive.AvailableFreeSpace < sourceStats.Bytes + 256L * 1024 * 1024)
                throw new IOException("The destination drive does not have enough free space plus the 256 MB safety margin.");

            string id = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string backup = source + ".swiftsweep-backup-" + id;
            if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("The destination must not already exist.");
            if (Directory.Exists(backup)) throw new IOException("The generated backup path already exists.");

            Directory.CreateDirectory(destination);
            bool sourceMoved = false;
            bool junctionCreated = false;
            try
            {
                CopyTree(source, destination, false);
                FolderStats destinationStats = Inspect(destination, true);
                EnsureMatching(sourceStats, destinationStats, "The copied destination did not match the source.");

                Directory.Move(source, backup);
                sourceMoved = true;
                try { CreateJunction(source, destination); }
                catch
                {
                    if (Directory.Exists(source)) Directory.Delete(source);
                    Directory.Move(backup, source);
                    throw;
                }
                junctionCreated = true;

                if (!IsReparsePoint(source)) throw new IOException("Junction verification failed; the original path is not a reparse point.");
                FolderStats activeStats = Inspect(source, false);
                EnsureMatching(destinationStats, activeStats, "The active junction did not expose the destination data.");

                var record = new RelocationRecord
                {
                    Id = id,
                    SourcePath = source,
                    DestinationPath = destination,
                    BackupPath = backup,
                    Status = "Active",
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now,
                    SizeBytes = sourceStats.Bytes,
                    FileCount = sourceStats.Files,
                    IntegrationType = integrationType ?? "Folder"
                };
                Save(record);
                return record;
            }
            catch
            {
                try
                {
                    if (junctionCreated && Directory.Exists(source) && IsReparsePoint(source)) Directory.Delete(source, false);
                    if (sourceMoved && Directory.Exists(backup) && !Directory.Exists(source)) Directory.Move(backup, source);
                    if (Directory.Exists(destination)) TryDeleteTree(destination);
                }
                catch { }
                throw;
            }
        }

        public void FinalizeRelocation(RelocationRecord record)
        {
            EnsureActiveRecord(record);
            if (!IsReparsePoint(record.SourcePath)) throw new IOException("The active source junction is missing.");
            FolderStats destination = Inspect(record.DestinationPath, true);
            FolderStats active = Inspect(record.SourcePath, false);
            EnsureMatching(destination, active, "Active data verification failed.");
            if (!Directory.Exists(record.BackupPath)) throw new DirectoryNotFoundException("The rollback backup is missing.");
            DeleteTree(record.BackupPath);
            record.Status = "Finalized";
            record.UpdatedAt = DateTime.Now;
            record.SizeBytes = destination.Bytes;
            record.FileCount = destination.Files;
            Save(record);
        }

        public void Rollback(RelocationRecord record)
        {
            EnsureActiveRecord(record);
            if (!IsReparsePoint(record.SourcePath)) throw new IOException("The active source junction is missing.");
            if (!Directory.Exists(record.BackupPath)) throw new DirectoryNotFoundException("The rollback backup is missing.");

            Inspect(record.DestinationPath, true);
            MirrorTree(record.DestinationPath, record.BackupPath);
            FolderStats destination = Inspect(record.DestinationPath, true);
            FolderStats backup = Inspect(record.BackupPath, true);
            EnsureMatching(destination, backup, "Rollback synchronization failed.");

            Directory.Delete(record.SourcePath, false);
            Directory.Move(record.BackupPath, record.SourcePath);
            FolderStats restored = Inspect(record.SourcePath, true);
            EnsureMatching(destination, restored, "Restored source verification failed.");

            record.Status = "Rolled back";
            record.UpdatedAt = DateTime.Now;
            record.SizeBytes = restored.Bytes;
            record.FileCount = restored.Files;
            Save(record);
        }

        public void DeleteQuarantinedDestination(RelocationRecord record)
        {
            if (record.Status != "Rolled back") throw new InvalidOperationException("Only a rolled-back destination copy can be deleted.");
            if (Directory.Exists(record.DestinationPath)) { Inspect(record.DestinationPath, true); DeleteTree(record.DestinationPath); }
            record.Status = "Rollback complete";
            record.UpdatedAt = DateTime.Now;
            Save(record);
        }

        private void Validate(string source, string destination, bool allowProtected)
        {
            if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Source folder does not exist.");
            if (IsReparsePoint(source)) throw new InvalidOperationException("The source is already a junction or symbolic link.");
            if (string.Equals(Path.GetPathRoot(source), source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("A drive root cannot be relocated.");
            if (destination.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Destination cannot be inside the source folder.");
            if (source.StartsWith(destination + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Source cannot be inside the destination folder.");
            if (string.Equals(Path.GetPathRoot(source), Path.GetPathRoot(destination), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Choose a destination on a different drive.");

            string windows = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            string programFiles = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            string programFilesX86 = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            string user = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (source.Equals(windows, StringComparison.OrdinalIgnoreCase) || source.Equals(user, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("This protected root folder cannot be relocated.");
            bool protectedSource = source.StartsWith(windows + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || source.StartsWith(programFiles + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || source.StartsWith(programFilesX86 + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (protectedSource && !allowProtected) throw new InvalidOperationException("Protected application folders must be prepared from the Integrations tab.");
            if (protectedSource && !IsAdministrator()) throw new UnauthorizedAccessException("Administrator access is required for this protected application folder.");
        }

        private static FolderStats Inspect(string root, bool rejectReparsePoints)
        {
            long files = 0, bytes = 0;
            var pending = new Stack<string>(); pending.Push(root);
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                foreach (string file in Directory.GetFiles(current)) { files++; bytes += new FileInfo(file).Length; }
                foreach (string child in Directory.GetDirectories(current))
                {
                    if (IsReparsePoint(child))
                    {
                        if (rejectReparsePoints) throw new InvalidOperationException("Nested junction/symbolic link detected: " + child);
                        continue;
                    }
                    pending.Push(child);
                }
            }
            return new FolderStats { Files = files, Bytes = bytes };
        }

        private static void CopyTree(string source, string destination, bool overwrite)
        {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source))
            {
                string target = Path.Combine(destination, Path.GetFileName(file));
                File.Copy(file, target, overwrite);
                File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(file));
            }
            foreach (string child in Directory.GetDirectories(source))
            {
                if (IsReparsePoint(child)) throw new InvalidOperationException("Nested reparse point detected: " + child);
                CopyTree(child, Path.Combine(destination, Path.GetFileName(child)), overwrite);
            }
        }

        private static void MirrorTree(string source, string destination)
        {
            CopyTree(source, destination, true);
            var sourceFiles = new HashSet<string>(Directory.GetFiles(source, "*", SearchOption.AllDirectories).Select(p => p.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar)), StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.GetFiles(destination, "*", SearchOption.AllDirectories))
            {
                string relative = file.Substring(destination.Length).TrimStart(Path.DirectorySeparatorChar);
                if (!sourceFiles.Contains(relative)) { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); }
            }
            foreach (string directory in Directory.GetDirectories(destination, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length))
            {
                if (Directory.GetFileSystemEntries(directory).Length == 0) Directory.Delete(directory);
            }
        }

        private static void CreateJunction(string junction, string target)
        {
            Directory.CreateDirectory(junction);
            string substituteName = @"\??\" + target;
            byte[] substitute = Encoding.Unicode.GetBytes(substituteName);
            byte[] print = Encoding.Unicode.GetBytes(target);
            int pathBufferLength = substitute.Length + 2 + print.Length + 2;
            byte[] buffer = new byte[16 + pathBufferLength];

            WriteUInt32(buffer, 0, 0xA0000003);
            WriteUInt16(buffer, 4, (ushort)(8 + pathBufferLength));
            WriteUInt16(buffer, 8, 0);
            WriteUInt16(buffer, 10, (ushort)substitute.Length);
            WriteUInt16(buffer, 12, (ushort)(substitute.Length + 2));
            WriteUInt16(buffer, 14, (ushort)print.Length);
            Buffer.BlockCopy(substitute, 0, buffer, 16, substitute.Length);
            Buffer.BlockCopy(print, 0, buffer, 16 + substitute.Length + 2, print.Length);

            using (SafeFileHandle handle = CreateFile(junction, 0x40000000, FileShare.ReadWrite | FileShare.Delete,
                IntPtr.Zero, FileMode.Open, 0x00200000 | 0x02000000, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw new IOException("Could not open the junction directory. Windows error " + Marshal.GetLastWin32Error() + ".");
                int returned;
                if (!DeviceIoControl(handle, 0x000900A4, buffer, buffer.Length, IntPtr.Zero, 0, out returned, IntPtr.Zero))
                    throw new IOException("Could not create the compatibility junction. Windows error " + Marshal.GetLastWin32Error() + ".");
            }
        }

        private static void WriteUInt16(byte[] buffer, int offset, ushort value) { byte[] bytes = BitConverter.GetBytes(value); Buffer.BlockCopy(bytes, 0, buffer, offset, 2); }
        private static void WriteUInt32(byte[] buffer, int offset, uint value) { byte[] bytes = BitConverter.GetBytes(value); Buffer.BlockCopy(bytes, 0, buffer, offset, 4); }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] input, int inputSize, IntPtr output, int outputSize, out int bytesReturned, IntPtr overlapped);

        private static void DeleteTree(string path)
        {
            foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            foreach (string directory in Directory.GetDirectories(path, "*", SearchOption.AllDirectories)) File.SetAttributes(directory, FileAttributes.Directory);
            Directory.Delete(path, true);
        }

        private static void TryDeleteTree(string path) { try { DeleteTree(path); } catch { } }
        private static bool IsReparsePoint(string path) { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        private static bool IsAdministrator() { using (WindowsIdentity identity = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); }
        private static string Normalize(string path) { return Path.GetFullPath(Environment.ExpandEnvironmentVariables((path ?? "").Trim())).TrimEnd(Path.DirectorySeparatorChar); }
        private static void EnsureMatching(FolderStats expected, FolderStats actual, string message) { if (expected.Files != actual.Files || expected.Bytes != actual.Bytes) throw new IOException(message + " Expected " + expected.Files + "/" + expected.Bytes + ", got " + actual.Files + "/" + actual.Bytes + "."); }
        private static void EnsureActiveRecord(RelocationRecord record) { if (record == null || record.Status != "Active") throw new InvalidOperationException("Select an active relocation record."); }

        private void Save(RelocationRecord record)
        {
            string[] lines = {
                "Id=" + Encode(record.Id), "Source=" + Encode(record.SourcePath), "Destination=" + Encode(record.DestinationPath),
                "Backup=" + Encode(record.BackupPath), "Status=" + Encode(record.Status), "Created=" + record.CreatedAt.ToBinary(),
                "Updated=" + record.UpdatedAt.ToBinary(), "Bytes=" + record.SizeBytes, "Files=" + record.FileCount,
                "Integration=" + Encode(record.IntegrationType)
            };
            File.WriteAllLines(Path.Combine(_recordsFolder, record.Id + ".relocation"), lines);
        }

        private static RelocationRecord ReadRecord(string file)
        {
            var data = File.ReadAllLines(file).Select(line => line.Split(new[] { '=' }, 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
            return new RelocationRecord { Id = Decode(data["Id"]), SourcePath = Decode(data["Source"]), DestinationPath = Decode(data["Destination"]), BackupPath = Decode(data["Backup"]), Status = Decode(data["Status"]), CreatedAt = DateTime.FromBinary(long.Parse(data["Created"])), UpdatedAt = DateTime.FromBinary(long.Parse(data["Updated"])), SizeBytes = long.Parse(data["Bytes"]), FileCount = long.Parse(data["Files"]), IntegrationType = Decode(data["Integration"]) };
        }

        private static string Encode(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? "")); }
        private static string Decode(string value) { return Encoding.UTF8.GetString(Convert.FromBase64String(value)); }
        private sealed class FolderStats { public long Files; public long Bytes; }
    }
}
