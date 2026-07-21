using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using SwiftSweep.Models;

namespace SwiftSweep.Services
{
    public sealed class UpdateService
    {
        public async Task<UpdateInfo> CheckAsync(string manifestUrl)
        {
            Uri uri = RequireHttps(manifestUrl, "manifest");
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string json;
            using (var client = new WebClient()) { client.Headers.Add(HttpRequestHeader.UserAgent, "SwiftSweep/1.0"); json = await client.DownloadStringTaskAsync(uri); }
            UpdateInfo update = new JavaScriptSerializer().Deserialize<UpdateInfo>(json);
            if (update == null || string.IsNullOrWhiteSpace(update.Version) || string.IsNullOrWhiteSpace(update.DownloadUrl) || string.IsNullOrWhiteSpace(update.Sha256) || string.IsNullOrWhiteSpace(update.Publisher)) throw new InvalidDataException("Update manifest is incomplete.");
            RequireHttps(update.DownloadUrl, "download");
            Version remote; if (!Version.TryParse(update.Version, out remote)) throw new InvalidDataException("Update version is invalid.");
            Version current = typeof(UpdateService).Assembly.GetName().Version;
            update.IsNewer = remote > current;
            update.Status = update.IsNewer ? "Update " + remote + " is available." : "SwiftSweep is up to date (" + current + ").";
            return update;
        }

        public async Task<string> DownloadAndVerifyAsync(UpdateInfo update)
        {
            if (update == null || !update.IsNewer) throw new InvalidOperationException("No newer update is selected.");
            Uri uri = RequireHttps(update.DownloadUrl, "download");
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftSweep", "Updates");
            Directory.CreateDirectory(folder);
            string destination = Path.Combine(folder, "SwiftSweep-Setup-" + update.Version + ".exe");
            string temporary = destination + ".download";
            using (var client = new WebClient()) { client.Headers.Add(HttpRequestHeader.UserAgent, "SwiftSweep/1.0"); await client.DownloadFileTaskAsync(uri, temporary); }
            string actualHash = Sha256(temporary);
            if (!actualHash.Equals(update.Sha256.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)) { File.Delete(temporary); throw new InvalidDataException("Downloaded installer SHA-256 does not match the signed release manifest."); }
            SignatureResult signature = SignatureVerifier.Verify(temporary);
            if (!signature.IsTrusted || signature.Publisher.IndexOf(update.Publisher, StringComparison.OrdinalIgnoreCase) < 0) { File.Delete(temporary); throw new InvalidDataException("Downloaded installer does not have the required trusted Authenticode publisher signature."); }
            if (File.Exists(destination)) File.Delete(destination);
            File.Move(temporary, destination);
            return destination;
        }

        public void LaunchInstaller(string path)
        {
            Process.Start(new ProcessStartInfo { FileName = path, Arguments = "/install", UseShellExecute = true });
        }

        private static Uri RequireHttps(string value, string purpose)
        {
            Uri uri; if (!Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException("Update " + purpose + " URL must use HTTPS."); return uri;
        }

        private static string Sha256(string file)
        {
            using (var algorithm = SHA256.Create()) using (var stream = File.OpenRead(file)) return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "");
        }
    }
}
