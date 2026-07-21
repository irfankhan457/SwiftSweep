using System;
using System.Diagnostics;
using System.Globalization;

namespace SwiftSweep.Services
{
    public sealed class ScheduleService
    {
        private const string TaskName = "SwiftSweep User Cleanup";

        public string GetStatus()
        {
            CommandResult result = Run("/Query /TN \"" + TaskName + "\" /FO LIST");
            return result.ExitCode == 0 ? "Scheduled" : "Not scheduled";
        }

        public void Create(string frequency, string time, string executablePath, string weeklyDay)
        {
            DateTime parsed;
            if (!DateTime.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                throw new ArgumentException("Time must use 24-hour HH:mm format, for example 02:00.");

            string day = string.IsNullOrWhiteSpace(weeklyDay) ? "SUN" : weeklyDay.Substring(0, Math.Min(3, weeklyDay.Length)).ToUpperInvariant();
            string schedule = string.Equals(frequency, "Weekly", StringComparison.OrdinalIgnoreCase)
                ? "/SC WEEKLY /D " + day : "/SC DAILY";
            string taskCommand = "\\\"" + executablePath + "\\\" --scheduled-cleanup";
            string arguments = "/Create /TN \"" + TaskName + "\" /TR \"" + taskCommand + "\" "
                + schedule + " /ST " + parsed.ToString("HH:mm") + " /F";
            CommandResult result = Run(arguments);
            if (result.ExitCode != 0) throw new InvalidOperationException(result.Output);
        }

        public void Remove()
        {
            if (GetStatus() == "Not scheduled") return;
            CommandResult result = Run("/Delete /TN \"" + TaskName + "\" /F");
            if (result.ExitCode != 0) throw new InvalidOperationException(result.Output);
        }

        private static CommandResult Run(string arguments)
        {
            using (Process process = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }))
            {
                string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit();
                return new CommandResult { ExitCode = process.ExitCode, Output = output.Trim() };
            }
        }

        private sealed class CommandResult { public int ExitCode; public string Output; }
    }
}
