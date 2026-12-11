using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Data.SqlClient;
using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private UIElement BuildSyncPage()
    {
        var root = VerticalPage();
        if (_session.Role == UserRole.SuperAdmin)
        {
            root.Children.Add(BuildWorkspaceTabStrip(
                [("sync", "Sync & backup"), ("servers", "SQL servers")],
                _superAdminSyncTab,
                tab =>
                {
                    _superAdminSyncTab = tab;
                    Navigate("sync");
                }));
            if (_superAdminSyncTab == "servers")
            {
                root.Children.Add(BuildServerProfilesContent());
                return root;
            }
        }

        var activeTenants = _session.Role == UserRole.SuperAdmin
            ? _administrationController.GetTenants().Where(x => x.IsActive).ToArray()
            : [];
        if (_session.Role == UserRole.SuperAdmin && activeTenants.Length > 0)
        {
            if (_syncTenantId is null || activeTenants.All(x => x.Id != _syncTenantId))
                _syncTenantId = activeTenants[0].Id;
            var tenantBranches = _administrationController.GetBranches(_syncTenantId).Where(x => x.IsActive).ToArray();
            if (_syncBranchId is null || tenantBranches.All(x => x.Id != _syncBranchId))
                _syncBranchId = tenantBranches.FirstOrDefault()?.Id;
        }

        var selectedTenant = _session.Role == UserRole.SuperAdmin && _syncTenantId is not null
            ? activeTenants.FirstOrDefault(x => x.Id == _syncTenantId) : null;
        var selectedBranches = selectedTenant is null ? [] : _administrationController.GetBranches(selectedTenant.Id).Where(x => x.IsActive).ToArray();
        var selectedBranch = selectedTenant is null ? null : selectedBranches.FirstOrDefault(x => x.Id == _syncBranchId);
        var displayedService = _session.Role == UserRole.SuperAdmin
            ? selectedTenant is null || selectedBranch is null ? null : CreateSyncService(selectedTenant, selectedBranch)
            : _sync;
        var status = displayedService?.GetStatus() ?? new SyncStatus(0, null, null, "No active organization");
        var context = _session.Role == UserRole.SuperAdmin
            ? selectedBranch is null ? "No active organization branch is available." : $"Status for {selectedTenant!.Name} / {selectedBranch.Name} ({selectedTenant.SubscriptionPlanName} plan)."
            : $"Status for {_session.TenantName} / {_session.BranchName}.";
        var canIncrementalSync = _session.Role == UserRole.SuperAdmin
            ? selectedTenant?.SubscriptionFeatures.HasFlag(SubscriptionFeatures.IncrementalSync) == true
            : PageIncluded("incremental-sync");

        async void RunIncrementalSyncClick(object sender, RoutedEventArgs _) => await RunIncrementalSyncAsync((Button)sender);
        async void RunCloudBackupClick(object sender, RoutedEventArgs _) => await RunCloudBackupAsync((Button)sender);
        async void TestCloudSqlClick(object sender, RoutedEventArgs _) => await TestCloudSqlConnectionAsync((Button)sender);
        var cloudConfigured = displayedService?.IsCloudSqlConfigured ?? CloudSqlSettingsStore.Load().IsConfigured;
        var headerActions = new List<UIElement>
        {
            ActionButton("Cloud SQL settings (MonsterASP)", (_, _) => OpenCloudSqlSettingsDialog(), false)
        };
        if (cloudConfigured)
            headerActions.Add(ActionButton("Test cloud SQL", TestCloudSqlClick, false));
        if (canIncrementalSync)
            headerActions.Add(ActionButton("Incremental sync", RunIncrementalSyncClick));
        headerActions.Add(ActionButton("Cloud backup", RunCloudBackupClick));

        root.Children.Add(PageHeader("Sync & backup", $"{context} Local SQL Server stays fast and offline-ready while MonsterASP Cloud SQL stores live cloud backups and synced tables.", headerActions.ToArray()));

        if (_session.Role == UserRole.SuperAdmin && activeTenants.Length > 0)
        {
            var selectorBar = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var orgBox = new ComboBox
            {
                Style = (Style)Application.Current.FindResource("FieldComboBox"),
                Width = 260,
                Height = 36,
                ItemsSource = activeTenants.Select(x => $"{x.Code} · {x.Name} ({x.SubscriptionPlanName})").ToArray(),
                SelectedIndex = Math.Max(0, Array.FindIndex(activeTenants, x => x.Id == _syncTenantId))
            };
            orgBox.SelectionChanged += (_, _) =>
            {
                if (orgBox.SelectedIndex < 0 || orgBox.SelectedIndex >= activeTenants.Length) return;
                var picked = activeTenants[orgBox.SelectedIndex];
                if (picked.Id == _syncTenantId) return;
                _syncTenantId = picked.Id;
                _syncBranchId = _administrationController.GetBranches(picked.Id).FirstOrDefault(x => x.IsActive)?.Id;
                Navigate("sync");
            };

            var orgGroup = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            orgGroup.Children.Add(Text("TARGET ORGANIZATION", 8, Brush("MutedBrush"), FontWeights.SemiBold));
            orgBox.Margin = new Thickness(0, 4, 0, 0);
            orgGroup.Children.Add(orgBox);
            selectorBar.Children.Add(orgGroup);

            var branchBox = new ComboBox
            {
                Style = (Style)Application.Current.FindResource("FieldComboBox"),
                Width = 240,
                Height = 36,
                ItemsSource = selectedBranches.Select(x => $"{x.Code} · {x.Name}").ToArray(),
                SelectedIndex = Math.Max(0, Array.FindIndex(selectedBranches, x => x.Id == _syncBranchId))
            };
            branchBox.SelectionChanged += (_, _) =>
            {
                if (branchBox.SelectedIndex < 0 || branchBox.SelectedIndex >= selectedBranches.Length) return;
                var picked = selectedBranches[branchBox.SelectedIndex];
                if (picked.Id == _syncBranchId) return;
                _syncBranchId = picked.Id;
                Navigate("sync");
            };

            var branchGroup = new StackPanel();
            branchGroup.Children.Add(Text("TARGET BRANCH DATABASE", 8, Brush("MutedBrush"), FontWeights.SemiBold));
            branchBox.Margin = new Thickness(0, 4, 0, 0);
            branchGroup.Children.Add(branchBox);
            selectorBar.Children.Add(branchGroup);

            root.Children.Add(new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush("LineBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 14),
                Child = selectorBar
            });
        }

        root.Children.Add(Metrics(
            MetricCard("sync", status.PendingEvents.ToString(), "Pending events", canIncrementalSync ? "Transactional outbox" : "Full backup plan", Brush("GoldSoftBrush")),
            MetricCard("activity", status.LastIncrementalSyncUtc is null ? "Never" : "Synced", "Last incremental sync", canIncrementalSync ? status.LastIncremental : "Requires Full Clinic", Brush("SageSoftBrush")),
            MetricCard("records", status.LastFullBackupUtc is null ? "Never" : "Protected", "Last cloud backup", status.LastBackup, new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("check", cloudConfigured ? "Hybrid" : "Local", "Storage mode", cloudConfigured ? "Local SQL + MonsterASP Cloud" : "Local SQL + local mirror", Brush("SageSoftBrush"))));
        var destinations = new StackPanel();
        destinations.Children.Add(SectionHeading("Backup & cloud destinations", "Cloud backup saves a local recovery .bak copy first, mirrors it locally, and replicates snapshots + tables to MonsterASP Cloud SQL when configured."));
        destinations.Children.Add(InfoRow("LOCAL", "Local recovery copy (.bak)", displayedService?.LocalBackupTarget ?? "Select an organization and branch", displayedService is null ? "Waiting" : "Ready"));
        destinations.Children.Add(InfoRow("MIRROR", "Local cloud mirror folder", displayedService?.CloudBackupTarget ?? "Select an organization and branch", displayedService is null ? "Waiting" : "Ready"));
        destinations.Children.Add(InfoRow("CLOUD", "MonsterASP Cloud SQL Server", displayedService?.CloudSqlTarget ?? CloudSqlSettingsStore.Load().DisplayTarget, cloudConfigured ? "Connected" : "Configure"));
        var destinationPanel = Panel(destinations);
        destinationPanel.Margin = new Thickness(0, 0, 0, 18);
        root.Children.Add(destinationPanel);
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading("Race-condition protection", "Every write and sync path has an explicit concurrency boundary"));
        panel.Children.Add(InfoRow("TX", "Serializable SQL transaction", "Update locks serialize writers while committed reads remain available", "Enabled"));
        panel.Children.Add(InfoRow("REV", "Optimistic data revision", "Stale sessions reload instead of overwriting newer branch data", "Enabled"));
        panel.Children.Add(InfoRow("OUT", "Transactional outbox", "Local data and incremental sync events commit together", "Enabled"));
        panel.Children.Add(InfoRow("LOCK", "Expiring sync lease", "Only one incremental sync or cloud backup runs per tenant", "Enabled"));
        root.Children.Add(Panel(panel));
        return root;
    }


    private void OpenCloudSqlSettingsDialog()
    {
        if (!RequireSubscribed("sync")) return;
        var current = CloudSqlSettingsStore.Load();
        var dialog = new RecordDialog(this, "MonsterASP Cloud SQL settings",
            "Connect your MonsterASP.NET SQL Server database so Cloud Backup and Incremental Sync replicate your clinic tables to the cloud.",
            [
                new("enabled", "Enable live Cloud SQL sync & backup (MonsterASP.NET)", FieldKind.CheckBox, current.Enabled || !current.IsConfigured, Required: false, SpanColumns: true),
                new("provider", "Cloud provider label", Value: string.IsNullOrWhiteSpace(current.ProviderName) ? "MonsterASP.NET SQL Server" : current.ProviderName),
                new("host", "Server hostname", Value: current.ServerHost, Required: false, Help: "From MonsterASP Databases panel (for example: db12345.public.databaseasp.net)."),
                new("database", "Database name", Value: current.DatabaseName, Required: false, Help: "Your single MonsterASP database name (for example: db12345)."),
                new("username", "SQL login username", Value: current.Username, Required: false, Help: "SQL Authentication username from MonsterASP (for example: db12345)."),
                new("password", current.HasPassword ? "New SQL password" : "SQL password", Value: "", Required: false,
                    Help: current.HasPassword
                        ? "Encrypted locally with Windows DPAPI. Leave blank to keep your saved password."
                        : "Enter your MonsterASP SQL password. Stored encrypted with Windows DPAPI.", SpanColumns: true),
                new("trustCert", "Trust server certificate (recommended for MonsterASP.NET shared SQL Server)", FieldKind.CheckBox, current.TrustServerCertificate, Required: false, SpanColumns: true)
            ],
            confirmLabel: "Save cloud settings",
            validate: values =>
            {
                var enabled = values["enabled"] is true;
                if (!enabled) return null;
                var host = (Convert.ToString(values["host"]) ?? string.Empty).Trim();
                var db = (Convert.ToString(values["database"]) ?? string.Empty).Trim();
                var user = (Convert.ToString(values["username"]) ?? string.Empty).Trim();
                var pwd = (Convert.ToString(values["password"]) ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(host)) return "Enter the MonsterASP server hostname (e.g. db12345.public.databaseasp.net).";
                if (string.IsNullOrWhiteSpace(db)) return "Enter the MonsterASP database name (e.g. db12345).";
                if (string.IsNullOrWhiteSpace(user)) return "Enter the MonsterASP SQL username.";
                if (!current.HasPassword && string.IsNullOrWhiteSpace(pwd)) return "Enter the MonsterASP SQL password.";
                return null;
            });

        if (dialog.ShowModal() != true) return;

        current.Enabled = dialog.Bool("enabled");
        current.ProviderName = dialog.Text("provider");
        current.ServerHost = dialog.Text("host");
        current.DatabaseName = dialog.Text("database");
        current.Username = dialog.Text("username");
        current.UseWindowsAuth = false;
        current.Encrypt = true;
        current.TrustServerCertificate = dialog.Bool("trustCert");

        CloudSqlSettingsStore.Save(current, dialog.Text("password"));
        if (current.IsConfigured)
        {
            var test = CloudSqlSettingsStore.TestConnection(current);
            MessageBox.Show(this,
                test.Success
                    ? $"Cloud SQL settings saved!\n\n{test.Message}\n\nYou can now click Cloud backup or Incremental sync to push your PawCare tables to MonsterASP."
                    : $"Cloud SQL settings were saved, but the connection test reported:\n\n{test.Message}\n\nDouble-check your MonsterASP hostname, database name, username, password, and internet connection.",
                "MonsterASP Cloud SQL", MessageBoxButton.OK, test.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        else
        {
            MessageBox.Show(this, "Cloud SQL sync is disabled. PawCare will continue using your local SQL Server and local mirror folder.", "Cloud SQL settings", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        Navigate("sync");
    }

    private async Task TestCloudSqlConnectionAsync(Button button)
    {
        var original = button.Content;
        try
        {
            button.IsEnabled = false;
            button.Content = "Testing...";
            var settings = CloudSqlSettingsStore.Load();
            var result = await Task.Run(() => CloudSqlSettingsStore.TestConnection(settings));
            MessageBox.Show(this, result.Message, "MonsterASP Cloud SQL connection test", MessageBoxButton.OK,
                result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            button.Content = original;
            button.IsEnabled = true;
        }
    }

    private async Task RunIncrementalSyncAsync(Button button)
    {
        if (!RequireSubscribed("incremental-sync")) return;
        var originalContent = button.Content;
        try
        {
            var service = ResolveSyncService();
            if (service is null) return;
            button.IsEnabled = false;
            button.Content = "Syncing...";
            var result = await Task.Run(service.SyncIncremental);
            var cloudNote = string.IsNullOrWhiteSpace(result.CloudSqlTarget)
                ? string.Empty
                : $"\n\nCloud SQL replicated live to:\n{result.CloudSqlTarget}";
            MessageBox.Show(this, $"Incremental sync completed. {result.EventCount} idempotent event(s) were written to:\n{result.Destination}{cloudNote}", "Sync complete", MessageBoxButton.OK, MessageBoxImage.Information);
            Navigate("sync");
        }
        catch (Exception exception) when (exception is InvalidOperationException or DataConcurrencyException or SqlException or IOException)
        {
            ShowAdministrationError(exception);
        }
        finally
        {
            button.Content = originalContent;
            button.IsEnabled = true;
        }
    }

    private async Task RunCloudBackupAsync(Button button)
    {
        if (!RequireSubscribed("sync")) return;
        var originalContent = button.Content;
        try
        {
            var service = ResolveSyncService();
            if (service is null) return;
            button.IsEnabled = false;
            button.Content = "Backing up...";
            var result = await Task.Run(service.CreateCloudBackup);
            var cloudSqlNote = string.IsNullOrWhiteSpace(result.CloudSqlTarget)
                ? string.Empty
                : $"\n\nLive Cloud SQL snapshot & tables pushed to:\n{result.CloudSqlTarget}";
            MessageBox.Show(this,
                $"Cloud backup completed successfully.\n\nLocal recovery copy:\n{result.LocalDestination}\n\nCloud mirror copy:\n{result.CloudDestination}{cloudSqlNote}",
                "Cloud backup complete", MessageBoxButton.OK, MessageBoxImage.Information);
            Navigate("sync");
        }
        catch (Exception exception) when (exception is InvalidOperationException or DataConcurrencyException or SqlException or IOException)
        {
            ShowAdministrationError(exception);
        }
        finally
        {
            button.Content = originalContent;
            button.IsEnabled = true;
        }
    }

    private CloudSyncService? ResolveSyncService()
    {
        if (_session.Role != UserRole.SuperAdmin) return _sync;
        if ((_syncTenantId is null || _syncBranchId is null || _master.GetTenants().All(x => x.Id != _syncTenantId || !x.IsActive) ||
            _master.GetBranches(_syncTenantId).All(x => x.Id != _syncBranchId || !x.IsActive)) && !ChooseSyncTenant()) return null;
        var tenants = _master.GetTenants();
        var tenant = tenants.First(x => x.Id == _syncTenantId);
        var branch = _master.GetBranches(tenant.Id).First(x => x.Id == _syncBranchId);
        return CreateSyncService(tenant, branch);
    }

    private CloudSyncService CreateSyncService(TenantRecord tenant, BranchRecord branch)
    {
        var store = new ClinicDataStore(branch.DatabasePath, tenant.Id, _session.UserId, _session.Name, App.DatabasePaths, branch.Id);
        store.Load();
        return new CloudSyncService(App.DatabasePaths, store);
    }

    private bool ChooseSyncTenant()
    {
        var labels = _master.GetTenants().Where(x => x.IsActive).ToDictionary(x => $"{x.Code} · {x.Name}", x => x);
        if (labels.Count == 0) return false;
        var selected = labels.FirstOrDefault(x => x.Value.Id == _syncTenantId).Key ?? labels.Keys.First();
        var dialog = new RecordDialog(this, "Choose organization", "Select the branch for status, sync, and backup.",
            [new("tenant", "Organization", FieldKind.Choice, selected, labels.Keys.ToArray())], "Select");
        if (dialog.ShowModal() != true) return false;
        _syncTenantId = labels[dialog.Text("tenant")].Id;
        var branches = _master.GetBranches(_syncTenantId).Where(x => x.IsActive).ToArray();
        if (branches.Length == 0) return false;
        if (branches.Length == 1) _syncBranchId = branches[0].Id;
        else
        {
            var choices = branches.ToDictionary(x => $"{x.Code} · {x.Name}", x => x);
            var branchDialog = new RecordDialog(this, "Choose branch", "Select the branch database to sync or back up.",
                [new("branch", "Branch", FieldKind.Choice, choices.Keys.First(), choices.Keys.ToArray())], "Select");
            if (branchDialog.ShowModal() != true) return false;
            _syncBranchId = choices[branchDialog.Text("branch")].Id;
        }
        Navigate("sync");
        return true;
    }

}
