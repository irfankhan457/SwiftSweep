using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Microsoft.Win32;
using SwiftSweep.Models;
using SwiftSweep.Services;

namespace SwiftSweep
{
    public partial class MainWindow : Window
    {
        public ObservableCollection<CleanupItem> Items { get; } = new ObservableCollection<CleanupItem>();
        public ObservableCollection<StartupItem> StartupItems { get; } = new ObservableCollection<StartupItem>();
        public ObservableCollection<ApplicationInfo> Applications { get; } = new ObservableCollection<ApplicationInfo>();
        public ObservableCollection<ResourceProcess> ResourceProcesses { get; } = new ObservableCollection<ResourceProcess>();
        public ObservableCollection<RelocationRecord> Relocations { get; } = new ObservableCollection<RelocationRecord>();
        public ObservableCollection<IntegrationItem> Integrations { get; } = new ObservableCollection<IntegrationItem>();
        public ObservableCollection<DiagnosticItem> Diagnostics { get; } = new ObservableCollection<DiagnosticItem>();
        public ObservableCollection<PluginInfo> Plugins { get; } = new ObservableCollection<PluginInfo>();
        public ObservableCollection<CommunityDefinitionInfo> CommunityDefinitions { get; } = new ObservableCollection<CommunityDefinitionInfo>();

        private readonly DiskScanner _scanner = new DiskScanner();
        private readonly SafeCleaner _cleaner = new SafeCleaner();
        private readonly StartupService _startupService = new StartupService();
        private readonly ApplicationService _applicationService = new ApplicationService();
        private readonly ResourceMonitorService _resourceMonitor = new ResourceMonitorService();
        private readonly ScheduleService _scheduleService = new ScheduleService();
        private readonly RelocationService _relocationService = new RelocationService();
        private readonly IntegrationService _integrationService = new IntegrationService();
        private readonly DiagnosticsService _diagnosticsService = new DiagnosticsService();
        private readonly PluginService _pluginService = new PluginService();
        private readonly CommunityDefinitionService _definitionService = new CommunityDefinitionService();
        private readonly MaintenanceService _maintenanceService = new MaintenanceService();
        private readonly UpdateService _updateService = new UpdateService();
        private readonly DispatcherTimer _monitorTimer;
        private long _freeBefore;
        private bool _monitorBusy;
        private IntegrationItem _preparedIntegration;
        private UpdateInfo _availableUpdate;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = this;
            _monitorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _monitorTimer.Tick += async (s, e) => await RefreshMonitor();
            Loaded += MainWindow_Loaded;
            Closed += (s, e) => _monitorTimer.Stop();
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _monitorTimer.Start();
            ScheduleStatusText.Text = _scheduleService.GetStatus();
            await RefreshMonitor();
            await LoadStartupItems();
            await LoadApplications();
            LoadRelocations();
            await LoadExtensions();
            LoadMaintenanceSettings();
        }

        private async void AnalyzeButton_Click(object sender, RoutedEventArgs e)
        {
            SetWorking(true, "Scanning safe cleanup locations...");
            Items.Clear();
            _freeBefore = GetSystemDriveFreeSpace();
            BeforeText.Text = CleanupItem.FormatBytes(_freeBefore);
            try
            {
                var candidates = CleanupCatalog.Create().ToList();
                foreach (CommunityDefinitionInfo definition in CommunityDefinitions.Where(d => d.IsValid)) candidates.AddRange(definition.Items);
                candidates.AddRange(_pluginService.GetCleanupItems());
                await Task.Run(() =>
                {
                    foreach (CleanupItem item in candidates)
                    {
                        try { _cleaner.ValidateItem(item); _scanner.Scan(item, CancellationToken.None); }
                        catch { item.SizeBytes = 0; item.IsSelected = false; }
                    }
                });
                foreach (CleanupItem item in candidates.Where(i => i.SizeBytes > 0).OrderByDescending(i => i.SizeBytes)) Items.Add(item);
                FoundText.Text = CleanupItem.FormatBytes(Items.Sum(i => i.SizeBytes));
                StatusText.Text = Items.Count == 0 ? "No cleanable files were found." : Items.Count + " locations found. Review the list before cleaning.";
                CleanButton.IsEnabled = Items.Count > 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Analysis failed", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusText.Text = "Analysis could not be completed.";
            }
            finally { SetWorking(false, null); }
        }

        private async void CleanButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = Items.Where(i => i.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Select at least one item to clean.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                foreach (CleanupItem item in selected) _cleaner.ValidateItem(item);
            }
            catch (Exception ex)
            {
                MessageBox.Show("SwiftSweep blocked this selection before deletion.\n\n" + ex.Message, "Unsafe cleanup selection blocked", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            long eligibleBytes = selected.Sum(item => item.SizeBytes);
            int adminCount = selected.Count(item => item.RequiresAdministrator);
            string itemNames = string.Join("\n", selected.Take(7).Select(item => "• " + item.Name + " — " + item.SafetyText));
            if (selected.Count > 7) itemNames += "\n• …and " + (selected.Count - 7) + " more";
            string confirmation = "Clean " + selected.Count + " selected location(s) (up to " + CleanupItem.FormatBytes(eligibleBytes) + ")?\n\n"
                + itemNames + "\n\nSafety protections:\n"
                + "• Only exact approved temporary/cache roots are allowed.\n"
                + "• Recent, locked, read-only, system, encrypted and linked files are skipped.\n"
                + "• Password, credential, cookie, login, token, wallet and key files are blocked.\n"
                + "• Application settings and personal profile folders are never cleanup targets."
                + (adminCount > 0 ? "\n\n" + adminCount + " Administrator item(s) will run as a background cleanup job; this window will remain open." : "");
            if (selected.Any(item => item.IsDeveloperCache)) confirmation += "\n\nDeveloper caches may need to download dependencies again.";
            if (MessageBox.Show(confirmation, "Confirm protected cleanup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            SetWorking(true, "Cleaning selected locations...");
            try
            {
                long eligibleBefore = selected.Sum(item => item.SizeBytes);
                long locallyDeleted = 0;
                var administratorItems = selected.Where(item => item.RequiresAdministrator).ToList();
                var standardItems = selected.Where(item => !item.RequiresAdministrator).ToList();

                if (administratorItems.Count > 0 && !_cleaner.IsAdministrator())
                {
                    StatusText.Text = "Waiting for Administrator approval. SwiftSweep will stay open...";
                    Process elevatedProcess;
                    try { elevatedProcess = _cleaner.StartElevatedCleanup(administratorItems); }
                    catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
                    {
                        MessageBox.Show("Administrator approval was cancelled. No standard cleanup was started.", "Cleanup cancelled", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                    if (elevatedProcess == null) throw new InvalidOperationException("Administrator cleanup could not be started.");
                    await Task.Run(() => elevatedProcess.WaitForExit());
                    if (elevatedProcess.ExitCode != 0) throw new InvalidOperationException("The protected Windows Temp cleanup did not complete. No unsafe fallback was attempted.");
                    StatusText.Text = "Administrator cleanup completed. Finishing standard locations...";
                    if (standardItems.Count > 0) locallyDeleted = await Task.Run(() => _cleaner.Clean(standardItems));
                }
                else
                {
                    locallyDeleted = await Task.Run(() => _cleaner.Clean(selected));
                }

                long freeAfter = GetSystemDriveFreeSpace();
                await Task.Run(() => { foreach (CleanupItem item in selected) _scanner.Scan(item, CancellationToken.None); });
                long eligibleAfter = selected.Sum(item => item.SizeBytes);
                long deleted = Math.Max(locallyDeleted, Math.Max(0, eligibleBefore - eligibleAfter));
                CleanedText.Text = CleanupItem.FormatBytes(deleted);
                StatusText.Text = "Protected cleanup completed. C: free: " + CleanupItem.FormatBytes(freeAfter) + " (change: " + SignedBytes(freeAfter - _freeBefore) + ").";
                ResultsGrid.Items.Refresh();
                FoundText.Text = CleanupItem.FormatBytes(Items.Sum(i => i.SizeBytes));
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Cleanup failed", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { SetWorking(false, null); }
        }

        private async void RefreshStartup_Click(object sender, RoutedEventArgs e) { await LoadStartupItems(); }

        private async Task LoadStartupItems()
        {
            StartupStatusText.Text = "Reading startup locations...";
            var rows = await Task.Run(() => _startupService.Scan());
            StartupItems.Clear();
            foreach (StartupItem item in rows) StartupItems.Add(item);
            StartupStatusText.Text = rows.Count + " startup entries found. Disabled entries can be restored.";
        }

        private async void ToggleStartup_Click(object sender, RoutedEventArgs e)
        {
            var item = StartupGrid.SelectedItem as StartupItem;
            if (item == null) { MessageBox.Show("Select a startup entry first.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (item.RequiresAdministrator && !_cleaner.IsAdministrator())
            {
                if (MessageBox.Show("This startup entry requires Administrator access. Restart elevated?", "Administrator access", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    try { _cleaner.RestartElevated(); Application.Current.Shutdown(); } catch { }
                }
                return;
            }
            string verb = item.IsEnabled ? "disable" : "restore";
            if (MessageBox.Show("" + char.ToUpper(verb[0]) + verb.Substring(1) + " '" + item.Name + "'?", "Confirm startup change", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                if (item.IsEnabled) _startupService.Disable(item); else _startupService.Restore(item);
                await LoadStartupItems();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Startup change failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private async Task RefreshMonitor()
        {
            if (_monitorBusy) return;
            _monitorBusy = true;
            try
            {
                ResourceSnapshot snapshot = await Task.Run(() => _resourceMonitor.Capture());
                CpuText.Text = snapshot.CpuPercent.ToString("0") + "%"; CpuBar.Value = snapshot.CpuPercent;
                MemoryText.Text = snapshot.MemoryPercent.ToString("0") + "%"; MemoryBar.Value = snapshot.MemoryPercent;
                MonitorDiskText.Text = CleanupItem.FormatBytes(snapshot.SystemDriveFreeBytes);
                ProcessCountText.Text = snapshot.ProcessCount.ToString();
                ResourceProcesses.Clear(); foreach (ResourceProcess process in snapshot.Processes) ResourceProcesses.Add(process);
            }
            catch { }
            finally { _monitorBusy = false; }
        }

        private async void RefreshApplications_Click(object sender, RoutedEventArgs e) { await LoadApplications(); }

        private async Task LoadApplications()
        {
            ApplicationsStatusText.Text = "Reading installed applications...";
            var rows = await Task.Run(() => _applicationService.Scan());
            Applications.Clear(); foreach (ApplicationInfo app in rows) Applications.Add(app);
            ApplicationsStatusText.Text = rows.Count + " installed applications found.";
            ApplyApplicationFilter();
        }

        private void AppSearchBox_TextChanged(object sender, TextChangedEventArgs e) { ApplyApplicationFilter(); }

        private void ApplyApplicationFilter()
        {
            if (ApplicationsGrid == null || AppSearchBox == null) return;
            ICollectionView view = CollectionViewSource.GetDefaultView(Applications);
            string query = AppSearchBox.Text.Trim();
            view.Filter = value =>
            {
                var app = value as ApplicationInfo;
                return app != null && (query.Length == 0 || (app.Name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 || (app.Publisher ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            };
        }

        private void UninstallSelected_Click(object sender, RoutedEventArgs e)
        {
            var app = ApplicationsGrid.SelectedItem as ApplicationInfo;
            if (app == null) { MessageBox.Show("Select an application first.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show("Launch the official uninstaller for '" + app.Name + "'? SwiftSweep will not delete application folders directly.", "Confirm uninstall", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try { _applicationService.LaunchUninstaller(app); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Could not launch uninstaller", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void SaveSchedule_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var selected = FrequencyBox.SelectedItem as ComboBoxItem;
                string frequency = selected == null ? "Daily" : Convert.ToString(selected.Content);
                var selectedDay = WeeklyDayBox.SelectedItem as ComboBoxItem;
                string weeklyDay = selectedDay == null ? "Sunday" : Convert.ToString(selectedDay.Content);
                _scheduleService.Create(frequency, ScheduleTimeBox.Text.Trim(), Process.GetCurrentProcess().MainModule.FileName, weeklyDay);
                ScheduleStatusText.Text = _scheduleService.GetStatus() + " — " + frequency + (frequency == "Weekly" ? " on " + weeklyDay : "") + " at " + ScheduleTimeBox.Text.Trim();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Schedule failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void RemoveSchedule_Click(object sender, RoutedEventArgs e)
        {
            try { _scheduleService.Remove(); ScheduleStatusText.Text = _scheduleService.GetStatus(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Could not remove schedule", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void BrowseSource_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose the folder to relocate", ShowNewFolderButton = false })
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) RelocationSourceBox.Text = dialog.SelectedPath;
            }
            _preparedIntegration = null;
        }

        private void BrowseDestination_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose the destination parent folder", ShowNewFolderButton = true })
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string source = RelocationSourceBox.Text.Trim();
                    string leaf = string.IsNullOrWhiteSpace(source) ? "RelocatedData" : Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar));
                    RelocationDestinationBox.Text = Path.Combine(dialog.SelectedPath, leaf);
                }
            }
        }

        private async void Relocate_Click(object sender, RoutedEventArgs e)
        {
            string source = RelocationSourceBox.Text.Trim();
            string destination = RelocationDestinationBox.Text.Trim();
            if (source.Length == 0 || destination.Length == 0) { MessageBox.Show("Choose both source and destination paths.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information); return; }

            bool integrationMatches = _preparedIntegration != null && PathsEqual(source, _preparedIntegration.CurrentPath);
            bool allowProtected = integrationMatches && _preparedIntegration.AllowProtectedSource;
            string type = integrationMatches ? _preparedIntegration.Type : "Folder";
            if (integrationMatches && _preparedIntegration.RequiresAdministrator && !_cleaner.IsAdministrator())
            {
                MessageBox.Show("This integration is under a protected application folder. Restart SwiftSweep as Administrator, return to Integrations, and prepare it again.", "Administrator required", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (integrationMatches)
            {
                IntegrationItem current = (await Task.Run(() => _integrationService.Scan())).FirstOrDefault(i => i.Type == _preparedIntegration.Type && i.Name == _preparedIntegration.Name);
                if (current == null || !current.CanUseRelocationEngine) { MessageBox.Show(current == null ? "The integration is no longer available." : current.Recommendation, "Integration is not ready", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            }

            string message = "Relocate this folder as a verified transaction?\n\nSource: " + source + "\nDestination: " + destination + "\n\nThe original data will remain quarantined until you click Finalize.";
            if (MessageBox.Show(message, "Confirm safe relocation", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            RelocationStatusText.Text = "Copying and verifying. Do not close SwiftSweep...";
            try
            {
                RelocationRecord record = await Task.Run(() => _relocationService.Relocate(source, destination, allowProtected, type));
                LoadRelocations();
                RelocationStatusText.Text = "Relocation active. Verified backup retained at " + record.BackupPath;
                _preparedIntegration = null;
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Relocation failed safely", MessageBoxButton.OK, MessageBoxImage.Error); RelocationStatusText.Text = "Relocation was not completed. SwiftSweep attempted automatic source restoration."; }
        }

        private void RefreshRelocations_Click(object sender, RoutedEventArgs e) { LoadRelocations(); }

        private void LoadRelocations()
        {
            Relocations.Clear(); foreach (RelocationRecord record in _relocationService.LoadRecords()) Relocations.Add(record);
        }

        private async void RollbackRelocation_Click(object sender, RoutedEventArgs e)
        {
            RelocationRecord record = RelocationGrid.SelectedItem as RelocationRecord;
            if (record == null || !record.CanRollback) { MessageBox.Show("Select an active relocation.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show("Rollback will synchronize current destination data back to the original folder. The destination copy will remain quarantined until you delete it.", "Confirm rollback", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            RelocationStatusText.Text = "Synchronizing and restoring the original path...";
            try { await Task.Run(() => _relocationService.Rollback(record)); LoadRelocations(); RelocationStatusText.Text = "Rollback verified. Destination copy remains quarantined."; }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Rollback failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private async void FinalizeRelocation_Click(object sender, RoutedEventArgs e)
        {
            RelocationRecord record = RelocationGrid.SelectedItem as RelocationRecord;
            if (record == null || !record.CanFinalize) { MessageBox.Show("Select an active relocation.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show("Finalize permanently deletes the original quarantined backup after one last verification. This removes the one-click rollback copy. Continue?", "Permanently finalize", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            RelocationStatusText.Text = "Verifying active data before deleting quarantine...";
            try { await Task.Run(() => _relocationService.FinalizeRelocation(record)); LoadRelocations(); RelocationStatusText.Text = "Finalized. The destination remains active through the compatibility junction."; }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Finalize failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private async void DeleteQuarantine_Click(object sender, RoutedEventArgs e)
        {
            RelocationRecord record = RelocationGrid.SelectedItem as RelocationRecord;
            if (record == null || !record.CanDeleteQuarantine) { MessageBox.Show("Select a rolled-back relocation with a quarantined destination copy.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show("Permanently delete the quarantined destination copy? The restored original folder will not be changed.", "Delete quarantine", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try { await Task.Run(() => _relocationService.DeleteQuarantinedDestination(record)); LoadRelocations(); RelocationStatusText.Text = "Quarantined destination deleted."; }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Quarantine deletion failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private async void RefreshIntegrations_Click(object sender, RoutedEventArgs e) { await LoadIntegrations(); }

        private async Task LoadIntegrations()
        {
            IntegrationStatusText.Text = "Inspecting Docker, WSL and Unity storage...";
            var rows = await Task.Run(() => _integrationService.Scan());
            Integrations.Clear(); foreach (IntegrationItem item in rows) Integrations.Add(item);
            IntegrationStatusText.Text = rows.Count + " integration storage locations found.";
        }

        private void PrepareIntegration_Click(object sender, RoutedEventArgs e)
        {
            IntegrationItem item = IntegrationsGrid.SelectedItem as IntegrationItem;
            if (item == null) { MessageBox.Show("Select an integration first.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (!item.CanUseRelocationEngine) { MessageBox.Show(item.Recommendation, item.Name, MessageBoxButton.OK, MessageBoxImage.Information); return; }
            _preparedIntegration = item;
            RelocationSourceBox.Text = item.CurrentPath;
            RelocationDestinationBox.Text = item.SuggestedPath;
            MainTabs.SelectedItem = RelocateTab;
            RelocationStatusText.Text = item.Name + " prepared. Review both paths before starting.";
        }

        private async void RunDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            DiagnosticsStatusText.Text = "Sampling current system state...";
            try
            {
                var results = await Task.Run(() =>
                {
                    var monitor = new ResourceMonitorService(); monitor.Capture(); Thread.Sleep(1200);
                    var findings = _diagnosticsService.Run(monitor.Capture()).ToList();
                    findings.AddRange(_pluginService.GetDiagnostics());
                    return findings;
                });
                Diagnostics.Clear(); foreach (DiagnosticItem item in results) Diagnostics.Add(item);
                int warnings = results.Count(i => i.Severity == "Warning" || i.Severity == "Critical");
                DiagnosticsStatusText.Text = results.Count + " findings generated; " + warnings + " require attention.";
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Diagnostics failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private async void RefreshExtensions_Click(object sender, RoutedEventArgs e) { await LoadExtensions(); }

        private async Task LoadExtensions()
        {
            PluginStatusText.Text = "Verifying plugin signatures...";
            var pluginRows = await Task.Run(() => _pluginService.Discover());
            var definitionRows = await Task.Run(() => _definitionService.LoadAll());
            Plugins.Clear(); foreach (PluginInfo plugin in pluginRows) Plugins.Add(plugin);
            CommunityDefinitions.Clear(); foreach (CommunityDefinitionInfo definition in definitionRows) CommunityDefinitions.Add(definition);
            PluginStatusText.Text = pluginRows.Count(p => p.IsTrusted) + " trusted plugin(s) loaded; " + pluginRows.Count(p => !p.IsTrusted) + " blocked.";
            DefinitionStatusText.Text = definitionRows.Count(d => d.IsValid) + " validated definition(s); " + definitionRows.Count(d => !d.IsValid) + " rejected.";
            string executable = Process.GetCurrentProcess().MainModule.FileName;
            SignatureResult signature = SignatureVerifier.Verify(executable);
            BuildSignatureText.Text = signature.IsTrusted ? "Current build signature: trusted — " + signature.Publisher : "Current build signature: development/unsigned — production updater installers will still require a trusted signature.";
        }

        private void OpenPluginFolder_Click(object sender, RoutedEventArgs e)
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftSweep", "Plugins");
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + folder + "\"", UseShellExecute = true });
        }

        private async void ImportDefinition_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "SwiftSweep cleanup definition (*.json)|*.json", Multiselect = false, CheckFileExists = true };
            if (dialog.ShowDialog() != true) return;
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftSweep", "CommunityDefinitions");
                Directory.CreateDirectory(folder);
                string destination = Path.Combine(folder, Path.GetFileName(dialog.FileName));
                File.Copy(dialog.FileName, destination, true);
                CommunityDefinitionInfo result = _definitionService.LoadOne(destination);
                if (!result.IsValid) MessageBox.Show("The definition was imported but rejected by validation:\n" + result.Error, "Definition rejected", MessageBoxButton.OK, MessageBoxImage.Warning);
                await LoadExtensions();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Definition import failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void LoadMaintenanceSettings()
        {
            MaintenanceSettings settings = _maintenanceService.Load();
            MaintenanceEnabledBox.IsChecked = settings.Enabled;
            MaintenanceCommunityBox.IsChecked = settings.IncludeCommunityDefinitions;
            SelectComboValue(MaintenanceFrequencyBox, settings.Frequency);
            SelectComboValue(MaintenanceDayBox, settings.WeeklyDay);
            MaintenanceTimeBox.Text = settings.Time;
            MaintenanceRetentionBox.Text = settings.LogRetentionDays.ToString();
            UpdateManifestBox.Text = settings.UpdateManifestUrl ?? "";
            MaintenanceStatusText.Text = _maintenanceService.LastLogLine();
        }

        private void SaveMaintenance_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                int retention; if (!int.TryParse(MaintenanceRetentionBox.Text.Trim(), out retention)) throw new InvalidDataException("Log retention must be a number.");
                var settings = new MaintenanceSettings
                {
                    Enabled = MaintenanceEnabledBox.IsChecked == true,
                    IncludeCommunityDefinitions = MaintenanceCommunityBox.IsChecked == true,
                    Frequency = ComboValue(MaintenanceFrequencyBox, "Weekly"),
                    WeeklyDay = ComboValue(MaintenanceDayBox, "Sunday"),
                    Time = MaintenanceTimeBox.Text.Trim(),
                    LogRetentionDays = retention,
                    CheckForUpdates = true,
                    UpdateManifestUrl = UpdateManifestBox.Text.Trim()
                };
                _maintenanceService.SaveAndApply(settings, Process.GetCurrentProcess().MainModule.FileName);
                MaintenanceStatusText.Text = settings.Enabled ? "Automatic maintenance scheduled. " + _maintenanceService.LastLogLine() : "Automatic maintenance disabled. " + _maintenanceService.LastLogLine();
                ScheduleStatusText.Text = _scheduleService.GetStatus();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Maintenance settings failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            string url = UpdateManifestBox.Text.Trim();
            if (url.Length == 0) { MessageBox.Show("Enter the HTTPS update manifest URL supplied by the release publisher.", "SwiftSweep", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            UpdateStatusText.Text = "Downloading and validating update metadata...";
            InstallUpdateButton.IsEnabled = false;
            try
            {
                _availableUpdate = await _updateService.CheckAsync(url);
                UpdateStatusText.Text = _availableUpdate.Status;
                InstallUpdateButton.IsEnabled = _availableUpdate.IsNewer;
            }
            catch (Exception ex) { _availableUpdate = null; UpdateStatusText.Text = "Update check failed: " + ex.Message; }
        }

        private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (_availableUpdate == null || !_availableUpdate.IsNewer) return;
            if (MessageBox.Show("Download update " + _availableUpdate.Version + " and install it only if SHA-256 and trusted publisher signature both verify?", "Verified update", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            InstallUpdateButton.IsEnabled = false; UpdateStatusText.Text = "Downloading signed installer...";
            try
            {
                string installer = await _updateService.DownloadAndVerifyAsync(_availableUpdate);
                UpdateStatusText.Text = "Verified installer ready: " + installer;
                _updateService.LaunchInstaller(installer);
            }
            catch (Exception ex) { UpdateStatusText.Text = "Update rejected: " + ex.Message; InstallUpdateButton.IsEnabled = true; }
        }

        private static string ComboValue(ComboBox box, string fallback)
        {
            ComboBoxItem item = box.SelectedItem as ComboBoxItem; return item == null ? fallback : Convert.ToString(item.Content);
        }

        private static void SelectComboValue(ComboBox box, string value)
        {
            foreach (object candidate in box.Items)
            {
                ComboBoxItem item = candidate as ComboBoxItem;
                if (item != null && string.Equals(Convert.ToString(item.Content), value, StringComparison.OrdinalIgnoreCase)) { box.SelectedItem = item; return; }
            }
        }

        private static bool PathsEqual(string left, string right)
        {
            try { return string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private void SetWorking(bool working, string status)
        {
            AnalyzeButton.IsEnabled = !working; CleanButton.IsEnabled = !working && Items.Count > 0;
            WorkProgress.Visibility = working ? Visibility.Visible : Visibility.Collapsed; WorkProgress.IsIndeterminate = working;
            if (!string.IsNullOrEmpty(status)) StatusText.Text = status;
        }

        private static long GetSystemDriveFreeSpace()
        {
            string root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            return new DriveInfo(root).AvailableFreeSpace;
        }

        private static string SignedBytes(long value) { return (value >= 0 ? "+" : "-") + CleanupItem.FormatBytes(Math.Abs(value)); }
    }
}
