using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SwiftSweepInstaller
{
    internal static class Program
    {
        internal const string AppName = "SwiftSweep";
        internal const string ReleaseName = "Release 1";
        internal const string Version = "1.0.0";
        internal static string InstallFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName); } }
        internal static string AppPath { get { return Path.Combine(InstallFolder, "SwiftSweep.exe"); } }
        internal static string UninstallerPath { get { return Path.Combine(InstallFolder, "Uninstall.exe"); } }
        internal static string StartMenuFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", AppName); } }
        internal static string StartMenuShortcut { get { return Path.Combine(StartMenuFolder, "SwiftSweep.lnk"); } }
        internal static string DesktopShortcut { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "SwiftSweep.lnk"); } }
        internal static string LegacyShortcut { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", "SwiftSweep.lnk"); } }
        internal static readonly Color Ink = Color.FromArgb(17, 24, 39);
        internal static readonly Color Muted = Color.FromArgb(102, 112, 133);
        internal static readonly Color Mint = Color.FromArgb(126, 225, 177);
        internal static readonly Color MintPale = Color.FromArgb(231, 248, 239);

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                bool uninstall = Array.Exists(args, arg => arg.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));
                Application.Run(uninstall ? (Form)new UninstallForm() : new SetupForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "SwiftSweep Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Environment.ExitCode = 1;
            }
        }

        internal static void Install(bool createDesktopShortcut, Action<int, string> report)
        {
            report(8, "Preparing the installation folder...");
            Directory.CreateDirectory(InstallFolder);

            report(25, "Installing SwiftSweep Release 1...");
            ExtractResource("SwiftSweep.exe", AppPath);
            File.Copy(Application.ExecutablePath, UninstallerPath, true);

            report(50, "Installing safe cleanup definitions...");
            string definitions = Path.Combine(InstallFolder, "CommunityDefinitions");
            Directory.CreateDirectory(definitions);
            ExtractResource("SwiftSweep.vscode-logs.json", Path.Combine(definitions, "vscode-logs.json"));

            report(68, "Creating Start Menu and Desktop shortcuts...");
            Directory.CreateDirectory(StartMenuFolder);
            CreateShortcut(StartMenuShortcut, AppPath, "SwiftSweep — safe Windows cleanup and performance diagnostics");
            if (File.Exists(LegacyShortcut)) File.Delete(LegacyShortcut);
            if (createDesktopShortcut) CreateShortcut(DesktopShortcut, AppPath, "SwiftSweep — Release 1");
            else if (File.Exists(DesktopShortcut)) File.Delete(DesktopShortcut);

            report(86, "Registering SwiftSweep with Windows...");
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SwiftSweep"))
            {
                if (key == null) throw new InvalidOperationException("Windows uninstall registration could not be created.");
                key.SetValue("DisplayName", "SwiftSweep");
                key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", "SwiftSweep");
                key.SetValue("InstallLocation", InstallFolder);
                key.SetValue("DisplayIcon", AppPath + ",0");
                key.SetValue("UninstallString", "\"" + UninstallerPath + "\" /uninstall");
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                key.SetValue("VersionMajor", 1, RegistryValueKind.DWord);
                key.SetValue("VersionMinor", 0, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", Math.Max(1, (int)(new FileInfo(AppPath).Length / 1024)), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            report(100, "SwiftSweep Release 1 is ready.");
        }

        internal static void Uninstall(Action<int, string> report)
        {
            report(15, "Removing application shortcuts...");
            DeleteFileIfPresent(StartMenuShortcut);
            DeleteFileIfPresent(DesktopShortcut);
            DeleteFileIfPresent(LegacyShortcut);
            try { if (Directory.Exists(StartMenuFolder) && Directory.GetFileSystemEntries(StartMenuFolder).Length == 0) Directory.Delete(StartMenuFolder); } catch { }

            report(45, "Removing SwiftSweep program files...");
            DeleteFileIfPresent(AppPath);
            string definitions = Path.Combine(InstallFolder, "CommunityDefinitions");
            try { if (Directory.Exists(definitions)) Directory.Delete(definitions, true); } catch { }

            report(75, "Removing Windows registration...");
            Registry.LocalMachine.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SwiftSweep", false);

            report(100, "SwiftSweep has been uninstalled.");
            MoveFileEx(UninstallerPath, null, 0x4);
            try { if (Directory.Exists(InstallFolder)) MoveFileEx(InstallFolder, null, 0x4); } catch { }
        }

        internal static Image LoadLogo()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SwiftSweep.Icon.png"))
            {
                if (stream == null) return null;
                using (Image image = Image.FromStream(stream)) return new Bitmap(image);
            }
        }

        private static void ExtractResource(string resourceName, string destinationPath)
        {
            using (Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (source == null) throw new InvalidDataException("Installer payload is missing: " + resourceName);
                using (FileStream destination = File.Create(destinationPath)) source.CopyTo(destination);
            }
        }

        private static void DeleteFileIfPresent(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string description)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath));
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(targetPath);
            link.SetDescription(description);
            link.SetWorkingDirectory(Path.GetDirectoryName(targetPath));
            link.SetIconLocation(targetPath, 0);
            ((IPersistFile)link).Save(shortcutPath, true);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool MoveFileEx(string existingFile, string newFile, int flags);
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int maxPath, IntPtr data, uint flags); void GetIDList(out IntPtr idList); void SetIDList(IntPtr idList); void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder name, int maxName); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name); void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder directory, int maxPath); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory); void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder arguments); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments); void GetHotkey(out short hotkey); void SetHotkey(short hotkey); void GetShowCmd(out int show); void SetShowCmd(int show); void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder iconPath, int iconPathLength, out int iconIndex); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex); void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved); void Resolve(IntPtr window, uint flags); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        private interface IPersistFile { void GetClassID(out Guid classId); void IsDirty(); void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode); void Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, bool remember); void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName); void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName); }
    }

    internal abstract class BrandedForm : Form
    {
        protected readonly Panel ContentHost = new Panel();
        protected readonly Button PrimaryButton = NewButton("Next", true);
        protected readonly Button BackButton = NewButton("Back", false);
        protected readonly Button CancelActionButton = NewButton("Cancel", false);
        protected readonly Label HeaderSubtitle = new Label();

        protected BrandedForm(string title, string subtitle)
        {
            Text = title;
            ClientSize = new Size(760, 520);
            MinimumSize = MaximumSize = Size;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 10F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);

            var header = new Panel { Dock = DockStyle.Top, Height = 128, BackColor = Program.Ink };
            var logo = new PictureBox { Location = new Point(26, 21), Size = new Size(86, 86), SizeMode = PictureBoxSizeMode.Zoom, Image = Program.LoadLogo() };
            var heading = NewLabel("SWIFTSWEEP", 24F, FontStyle.Bold, Color.White);
            heading.Location = new Point(132, 29); heading.AutoSize = true;
            HeaderSubtitle.Text = subtitle; HeaderSubtitle.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold); HeaderSubtitle.ForeColor = Program.Mint; HeaderSubtitle.Location = new Point(135, 72); HeaderSubtitle.AutoSize = true;
            var release = NewLabel("RELEASE 1", 9F, FontStyle.Bold, Program.Ink);
            release.BackColor = Program.Mint; release.Padding = new Padding(12, 6, 12, 6); release.AutoSize = true; release.Location = new Point(644, 47);
            header.Controls.AddRange(new Control[] { logo, heading, HeaderSubtitle, release });

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 70, BackColor = Color.FromArgb(246, 248, 250), Padding = new Padding(22, 13, 22, 13) };
            PrimaryButton.Location = new Point(626, 13);
            BackButton.Location = new Point(508, 13);
            CancelActionButton.Location = new Point(22, 13);
            footer.Controls.AddRange(new Control[] { PrimaryButton, BackButton, CancelActionButton });

            ContentHost.Dock = DockStyle.Fill;
            ContentHost.Padding = new Padding(38, 28, 38, 24);
            Controls.Add(ContentHost);
            Controls.Add(footer);
            Controls.Add(header);
        }

        protected void ShowPage(Control page)
        {
            ContentHost.Controls.Clear();
            page.Dock = DockStyle.Fill;
            ContentHost.Controls.Add(page);
        }

        protected static Label NewLabel(string text, float size, FontStyle style, Color color)
        {
            return new Label { Text = text, Font = new Font("Segoe UI", size, style), ForeColor = color, AutoSize = true };
        }

        protected static Button NewButton(string text, bool primary)
        {
            var button = new Button { Text = text, Size = new Size(106, 42), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = new Font("Segoe UI", 10F, FontStyle.Bold) };
            button.FlatAppearance.BorderSize = 1;
            button.BackColor = primary ? Program.Mint : Color.White;
            button.ForeColor = Program.Ink;
            button.FlatAppearance.BorderColor = primary ? Color.FromArgb(76, 190, 133) : Color.FromArgb(210, 216, 224);
            return button;
        }

        protected static Panel Feature(string title, string detail, int top)
        {
            var panel = new Panel { Location = new Point(0, top), Size = new Size(650, 54) };
            var dot = new Label { Text = "✓", Font = new Font("Segoe UI", 12F, FontStyle.Bold), ForeColor = Color.FromArgb(23, 107, 71), BackColor = Program.MintPale, TextAlign = ContentAlignment.MiddleCenter, Location = new Point(0, 6), Size = new Size(34, 34) };
            var name = NewLabel(title, 10.5F, FontStyle.Bold, Program.Ink); name.Location = new Point(48, 2);
            var description = NewLabel(detail, 9F, FontStyle.Regular, Program.Muted); description.Location = new Point(48, 27);
            panel.Controls.AddRange(new Control[] { dot, name, description });
            return panel;
        }
    }

    internal sealed class SetupForm : BrandedForm
    {
        private int _page;
        private readonly CheckBox _desktopShortcut = new CheckBox { Text = "Create a Desktop shortcut", Checked = true, AutoSize = true, Font = new Font("Segoe UI", 10F, FontStyle.Bold) };
        private readonly CheckBox _launch = new CheckBox { Text = "Launch SwiftSweep now", Checked = true, AutoSize = true, Font = new Font("Segoe UI", 10F, FontStyle.Bold) };
        private readonly ProgressBar _progress = new ProgressBar { Minimum = 0, Maximum = 100, Style = ProgressBarStyle.Continuous };
        private readonly Label _progressStatus = NewLabel("Ready to install.", 10F, FontStyle.Regular, Program.Muted);

        internal SetupForm() : base("SwiftSweep Setup — Release 1", "Safe Windows cleanup and performance control")
        {
            PrimaryButton.Click += PrimaryClicked;
            BackButton.Click += (s, e) => { if (_page > 0) { _page--; Render(); } };
            CancelActionButton.Click += (s, e) => Close();
            Render();
        }

        private void Render()
        {
            BackButton.Visible = _page == 1;
            CancelActionButton.Visible = _page < 3;
            PrimaryButton.Enabled = true;
            if (_page == 0) { PrimaryButton.Text = "Next"; ShowWelcome(); }
            else if (_page == 1) { PrimaryButton.Text = "Install"; ShowOptions(); }
            else if (_page == 2) { PrimaryButton.Text = "Installing..."; PrimaryButton.Enabled = false; BackButton.Visible = false; ShowProgress(); }
            else { PrimaryButton.Text = "Finish"; ShowFinish(); }
        }

        private void ShowWelcome()
        {
            var page = new Panel();
            var title = NewLabel("Welcome to SwiftSweep", 22F, FontStyle.Bold, Program.Ink); title.Location = new Point(0, 0);
            var copy = NewLabel("This wizard will install SwiftSweep Release 1 for all users on this PC.", 10.5F, FontStyle.Regular, Program.Muted); copy.Location = new Point(2, 48);
            page.Controls.AddRange(new Control[] { title, copy, Feature("Protected cleanup engine", "Age gates, exact path allowlists and sensitive-data protection.", 94), Feature("Performance toolkit", "Cleaner, startup manager, monitoring, diagnostics and integrations.", 152), Feature("Windows integration", "Start Menu, optional Desktop shortcut and clean uninstall support.", 210) });
            ShowPage(page);
        }

        private void ShowOptions()
        {
            var page = new Panel();
            var title = NewLabel("Installation options", 22F, FontStyle.Bold, Program.Ink); title.Location = new Point(0, 0);
            var caption = NewLabel("SwiftSweep will be installed for all users in the protected Program Files folder.", 10F, FontStyle.Regular, Program.Muted); caption.Location = new Point(2, 48);
            var pathLabel = NewLabel("Install location", 9.5F, FontStyle.Bold, Program.Ink); pathLabel.Location = new Point(2, 98);
            var path = new TextBox { Text = Program.InstallFolder, ReadOnly = true, Location = new Point(2, 126), Size = new Size(646, 34), BackColor = Color.FromArgb(247, 249, 251), ForeColor = Program.Ink, BorderStyle = BorderStyle.FixedSingle };
            _desktopShortcut.Location = new Point(2, 188);
            var note = NewLabel("A Start Menu shortcut and Windows uninstall entry are always created.", 9F, FontStyle.Regular, Program.Muted); note.Location = new Point(25, 222);
            page.Controls.AddRange(new Control[] { title, caption, pathLabel, path, _desktopShortcut, note });
            ShowPage(page);
        }

        private void ShowProgress()
        {
            var page = new Panel();
            var title = NewLabel("Installing SwiftSweep", 22F, FontStyle.Bold, Program.Ink); title.Location = new Point(0, 0);
            var caption = NewLabel("Please keep this window open while Release 1 is configured.", 10F, FontStyle.Regular, Program.Muted); caption.Location = new Point(2, 48);
            _progress.Location = new Point(2, 115); _progress.Size = new Size(646, 18);
            _progressStatus.Location = new Point(2, 151);
            page.Controls.AddRange(new Control[] { title, caption, _progress, _progressStatus });
            ShowPage(page);
        }

        private void ShowFinish()
        {
            var page = new Panel();
            var badge = new Label { Text = "✓", Font = new Font("Segoe UI", 28F, FontStyle.Bold), ForeColor = Color.FromArgb(23, 107, 71), BackColor = Program.MintPale, TextAlign = ContentAlignment.MiddleCenter, Location = new Point(0, 4), Size = new Size(72, 72) };
            var title = NewLabel("Installation complete", 22F, FontStyle.Bold, Program.Ink); title.Location = new Point(94, 5);
            var copy = NewLabel("SwiftSweep Release 1 is installed and ready to use.", 10.5F, FontStyle.Regular, Program.Muted); copy.Location = new Point(97, 49);
            _launch.Location = new Point(2, 125);
            var shortcut = NewLabel("Look for the SW icon on your Desktop or in the Start Menu.", 9.5F, FontStyle.Regular, Program.Muted); shortcut.Location = new Point(25, 161);
            page.Controls.AddRange(new Control[] { badge, title, copy, _launch, shortcut });
            ShowPage(page);
        }

        private void PrimaryClicked(object sender, EventArgs e)
        {
            if (_page == 0) { _page = 1; Render(); return; }
            if (_page == 1)
            {
                _page = 2; Render();
                try
                {
                    Program.Install(_desktopShortcut.Checked, (value, status) => { _progress.Value = value; _progressStatus.Text = status; _progressStatus.Refresh(); Application.DoEvents(); });
                    _page = 3; Render();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Installation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    _page = 1; Render();
                }
                return;
            }
            if (_page == 3)
            {
                if (_launch.Checked && File.Exists(Program.AppPath)) Process.Start(Program.AppPath);
                Close();
            }
        }
    }

    internal sealed class UninstallForm : BrandedForm
    {
        private readonly ProgressBar _progress = new ProgressBar { Minimum = 0, Maximum = 100, Style = ProgressBarStyle.Continuous };
        private readonly Label _status = NewLabel("Ready to uninstall.", 10F, FontStyle.Regular, Program.Muted);

        internal UninstallForm() : base("Uninstall SwiftSweep", "Release 1 removal wizard")
        {
            BackButton.Visible = false;
            PrimaryButton.Text = "Uninstall";
            PrimaryButton.Click += UninstallClicked;
            CancelActionButton.Click += (s, e) => Close();
            var page = new Panel();
            var title = NewLabel("Remove SwiftSweep?", 22F, FontStyle.Bold, Program.Ink); title.Location = new Point(0, 0);
            var copy = NewLabel("The application and shortcuts will be removed. Your plugins, maintenance history and recovery records in Local AppData will be preserved.", 10F, FontStyle.Regular, Program.Muted); copy.Location = new Point(2, 48); copy.MaximumSize = new Size(640, 0);
            _progress.Location = new Point(2, 135); _progress.Size = new Size(646, 18);
            _status.Location = new Point(2, 171);
            page.Controls.AddRange(new Control[] { title, copy, _progress, _status });
            ShowPage(page);
        }

        private void UninstallClicked(object sender, EventArgs e)
        {
            if (MessageBox.Show("Remove SwiftSweep Release 1 from this PC?", "Confirm uninstall", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            PrimaryButton.Enabled = false; CancelActionButton.Enabled = false;
            try
            {
                Program.Uninstall((value, status) => { _progress.Value = value; _status.Text = status; _status.Refresh(); Application.DoEvents(); });
                MessageBox.Show("SwiftSweep was removed successfully. User data was preserved.", "Uninstall complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Uninstall failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                PrimaryButton.Enabled = true; CancelActionButton.Enabled = true;
            }
        }
    }
}
