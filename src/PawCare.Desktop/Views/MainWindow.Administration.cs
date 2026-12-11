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
    private Border BuildWorkspaceTabStrip(IReadOnlyList<(string Key, string Label)> tabs, string activeKey, Action<string> onSelect)
    {
        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            var isActive = string.Equals(tab.Key, activeKey, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                Content = tab.Label,
                Style = (Style)Application.Current.FindResource("OutlineButton"),
                MinWidth = 148,
                Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                Background = isActive ? Brush("GoldBrush") : Brushes.White,
                BorderBrush = isActive ? Brush("GoldBrush") : Brush("LineBrush"),
                Foreground = Brush("ForestDarkBrush")
            };
            btn.Click += (_, _) => onSelect(tab.Key);
            strip.Children.Add(btn);
        }
        return new Border
        {
            Background = Brush("SagePaleBrush"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 18),
            Child = strip
        };
    }

    private UIElement BuildServerSettingsPage() => BuildServerProfilesContent();

    private UIElement BuildServerProfilesContent()
    {
        var servers = App.Servers.ToArray();
        var table = Table(servers,
            Column("PROFILE", nameof(ServerProfile.Name), 190),
            Column("SQL INSTANCE", nameof(ServerProfile.Instance), 270),
            Column("DATABASE PREFIX", nameof(ServerProfile.DatabasePrefix), 170));
        void SwitchServer()
        {
            if (table.SelectedItem is not ServerProfile selected)
            {
                ShowSelectionRequired("server profile");
                return;
            }
            try
            {
                _master = App.OpenMaster(selected);
                _administrationServer = selected;
                SidebarRole.Text = $"{_session.Title} · {_administrationServer.Name}";
                _syncTenantId = null;
                _syncBranchId = null;
                Navigate("dashboard");
            }
            catch (Exception exception) when (exception is SqlException or InvalidOperationException or UnauthorizedAccessException or IOException)
            {
                ShowAdministrationError(exception);
            }
        }
        table.MouseDoubleClick += (_, _) => SwitchServer();
        var panel = new StackPanel();
        panel.Children.Add(PageHeader("SQL server profiles",
            $"Active target: {_administrationServer.Name} ({_administrationServer.Instance}). Switch profiles to manage another master database.",
            ActionButton("Open selected server", (_, _) => SwitchServer())));
        panel.Children.Add(Panel(table, new Thickness(0)));
        return panel;
    }

    private UIElement BuildStaffPage()
    {
        var accounts = _administrationController.GetBranchStaff(_session.TenantId);
        var table = Table(accounts,
            Column("USERNAME", nameof(StaffAccountRecord.Username), 150), Column("STAFF MEMBER", nameof(StaffAccountRecord.FullName), 210),
            Column("ROLE", nameof(StaffAccountRecord.RoleLabel), 150), Column("ORGANIZATION", nameof(StaffAccountRecord.TenantName), 220),
            Column("STATUS", nameof(StaffAccountRecord.Status), 100));
        table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is StaffAccountRecord record) OpenStaffDialog(record); };
        var root = VerticalPage();
        root.Children.Add(PageHeader("Staff & roles", "Create staff accounts and assign operational roles within this branch only.",
            ActionButton("Edit selected", (_, _) => { if (table.SelectedItem is StaffAccountRecord record) OpenStaffDialog(record); else ShowSelectionRequired("staff account"); }, false),
            ActionButton("Toggle access", (_, _) => { if (table.SelectedItem is StaffAccountRecord record) ToggleAccount(record); else ShowSelectionRequired("staff account"); }, false),
            ActionButton("＋ Add staff", (_, _) => OpenStaffDialog())));
        root.Children.Add(Metrics(
            MetricCard("staff", accounts.Count.ToString(), "Branch staff", "All roles", Brush("SageSoftBrush")),
            MetricCard("clients", accounts.Count(x => x.Role == UserRole.Receptionist).ToString(), "Receptionists", "Front desk", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("reports", accounts.Count(x => x.Role == UserRole.Manager).ToString(), "Managers", "Operations", Brush("GoldSoftBrush")),
            MetricCard("medical", accounts.Count(x => x.Role == UserRole.Veterinarian).ToString(), "Veterinarians", "Clinical care", Brush("SageSoftBrush"))));
        var search = new TextBox { ToolTip = "Search username, staff member, role or organization" };
        var view = ResetView(accounts);
        search.TextChanged += (_, _) => { var term = search.Text.Trim(); view.Filter = item => item is StaffAccountRecord record && (string.IsNullOrEmpty(term) || Contains(record.Username, term) || Contains(record.FullName, term) || Contains(record.RoleLabel, term)); };
        root.Children.Add(Toolbar(search));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildBranchesPage()
    {
        if (_session.Role == UserRole.SuperAdmin) return BuildPlatformBranchesPage();

        var tenant = _master.GetTenant(_session.TenantId);
        var branches = _master.GetBranches(_session.TenantId).ToArray();
        var table = Table(branches,
            Column("CODE", nameof(BranchRecord.Code), 120), Column("BRANCH", nameof(BranchRecord.Name), 220),
            Column("DATABASE", nameof(BranchRecord.DatabasePath), 360), Column("STATUS", nameof(BranchRecord.Status), 110));
        table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is BranchRecord branch) OpenBranchDialog(branch); };
        var root = VerticalPage();
        root.Children.Add(PageHeader("Branches", $"{_session.TenantName} uses {branches.Count(x => x.IsActive)} of {tenant.MaxBranches} branches on the {tenant.SubscriptionPlanName} plan.",
            ActionButton("Switch selected", (_, _) => { if (table.SelectedItem is BranchRecord branch) SwitchBranch(branch); else ShowSelectionRequired("branch"); }, false),
            ActionButton("Edit selected", (_, _) => { if (table.SelectedItem is BranchRecord branch) OpenBranchDialog(branch); else ShowSelectionRequired("branch"); }, false),
            ActionButton("＋ Add branch", (_, _) => OpenBranchDialog())));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildPlatformBranchesPage() => BuildPlatformBranchesContent();

    private UIElement BuildPlatformBranchesContent()
    {
        var tenants = _administrationController.GetTenants().ToArray();
        var branches = tenants
            .SelectMany(tenant => _administrationController.GetBranches(tenant.Id)
                .Select(branch => new BranchDirectoryRecord { Tenant = tenant, Branch = branch }))
            .ToArray();
        var branchingTenants = tenants
            .Where(x => x.SubscriptionFeatures.HasFlag(SubscriptionFeatures.Branching))
            .ToArray();
        var remainingCapacity = branchingTenants.Sum(tenant =>
            Math.Max(0, tenant.MaxBranches - branches.Count(x => x.TenantId == tenant.Id && x.Branch.IsActive)));
        var table = Table(branches,
            Column("ORGANIZATION", nameof(BranchDirectoryRecord.Organization), 220),
            Column("PLAN", nameof(BranchDirectoryRecord.Plan), 140),
            Column("CODE", nameof(BranchDirectoryRecord.Code), 85),
            Column("BRANCH", nameof(BranchDirectoryRecord.Name), 185),
            Column("DATABASE", nameof(BranchDirectoryRecord.DatabasePath), 240),
            Column("TYPE", nameof(BranchDirectoryRecord.Type), 90),
            Column("STATUS", nameof(BranchDirectoryRecord.Status), 90));
        table.MouseDoubleClick += (_, _) =>
        {
            if (table.SelectedItem is BranchDirectoryRecord record)
                OpenBranchDialog(record.Branch, record.TenantId);
        };

        var root = VerticalPage();
        root.Children.Add(PageHeader("Tenant branches",
            $"Manage isolated branch databases on {_administrationServer.Name}. Only organizations on a branching-enabled plan can add branches.",
            ActionButton("Edit selected", (_, _) =>
            {
                if (table.SelectedItem is BranchDirectoryRecord record) OpenBranchDialog(record.Branch, record.TenantId);
                else ShowSelectionRequired("branch");
            }, false),
            ActionButton("＋ Add branch", (_, _) => OpenBranchDialog())));
        root.Children.Add(Metrics(
            MetricCard("organization", branches.Length.ToString(), "Total branches", "Across all tenants", Brush("SageSoftBrush")),
            MetricCard("check", branches.Count(x => x.Branch.IsActive).ToString(), "Active branches", "Isolated SQL databases", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("reports", branchingTenants.Length.ToString(), "Branch-enabled orgs", "Full Clinic or equivalent", Brush("GoldSoftBrush")),
            MetricCard("calendar", remainingCapacity.ToString(), "Available branch slots", "Remaining capacity", new SolidColorBrush(Color.FromRgb(248, 233, 231)))));

        var search = new TextBox { ToolTip = "Search organization, branch code, name, or database" };
        var orgFilter = ChoiceFilter(new[] { "All organizations" }.Concat(tenants.Select(x => x.Name).Distinct()));
        var statusFilter = ChoiceFilter(["All statuses", "Active", "Inactive"]);
        statusFilter.Tag = "STATUS";
        var view = ResetView(branches);
        void Apply()
        {
            var term = search.Text.Trim();
            var org = orgFilter.SelectedItem?.ToString();
            var status = statusFilter.SelectedItem?.ToString();
            view.Filter = item => item is BranchDirectoryRecord r
                && (string.IsNullOrEmpty(term) || Contains(r.Organization, term) || Contains(r.Code, term) || Contains(r.Name, term) || Contains(r.DatabasePath, term))
                && (org == "All organizations" || r.Tenant.Name == org)
                && (status == "All statuses" || r.Status == status);
        }
        search.TextChanged += (_, _) => Apply();
        orgFilter.SelectionChanged += (_, _) => Apply();
        statusFilter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, orgFilter, statusFilter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private void OpenBranchDialog(BranchRecord? existing = null, string? targetTenantId = null)
    {
        if (!RequireSubscribed("branches")) return;

        var tenantId = targetTenantId ?? _session.TenantId;
        Dictionary<string, TenantRecord>? tenantChoices = null;
        var fields = new List<FieldDefinition>();
        if (_session.Role == UserRole.SuperAdmin)
        {
            if (existing is null)
            {
                tenantChoices = _master.GetTenants()
                    .Where(x => x.IsActive && x.SubscriptionFeatures.HasFlag(SubscriptionFeatures.Branching))
                    .ToDictionary(x => $"{x.Code} · {x.Name} ({x.SubscriptionPlanName})", x => x);
                if (tenantChoices.Count == 0)
                {
                    MessageBox.Show(this,
                        "No active organization on this server has a branching-enabled subscription. Tenant A and Tenant B remain single-branch on their current plans; select Tenant C's server or assign Full Clinic first.",
                        "No branch-enabled organization", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                var selectedTenant = targetTenantId is not null && tenantChoices.Any(x => x.Value.Id == targetTenantId)
                    ? tenantChoices.First(x => x.Value.Id == targetTenantId)
                    : tenantChoices.First();
                fields.Add(new FieldDefinition("tenant", "Organization", FieldKind.Choice, selectedTenant.Key, tenantChoices.Keys.ToArray(),
                    Help: "Only organizations whose subscription includes Branching are listed.", SpanColumns: true));
            }
            else
            {
                var tenant = _master.GetTenant(tenantId);
                fields.Add(new FieldDefinition("tenant", "Organization", FieldKind.ReadOnly,
                    $"{tenant.Code} · {tenant.Name} ({tenant.SubscriptionPlanName})", SpanColumns: true));
            }
        }
        fields.AddRange([
            new FieldDefinition("code", "Branch code", Value: existing?.Code,
                Help: "Used in the readable database name, for example PawCareTenantC_NORTH."),
            new FieldDefinition("name", "Branch name", Value: existing?.Name),
            new FieldDefinition("active", "Active branch", FieldKind.CheckBox, existing?.IsActive ?? true, Required: false)
        ]);

        var dialog = new RecordDialog(this, existing is null ? "Add branch" : "Edit branch",
            "Each branch has its own operational database. Staff choose an active branch when signing in.", fields);
        if (dialog.ShowModal() != true) return;
        try
        {
            if (tenantChoices is not null) tenantId = tenantChoices[dialog.Text("tenant")].Id;
            _master.SaveBranch(_session, existing, tenantId, dialog.Text("code"), dialog.Text("name"), dialog.Bool("active"));
            Navigate("branches");
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or SqlException)
        { ShowAdministrationError(exception); }
    }

    private void SwitchBranch(BranchRecord branch)
    {
        if (!branch.IsActive) { MessageBox.Show(this, "Select an active branch.", "Branches"); return; }
        if (branch.Id == _session.BranchId) return;
        try
        {
            _store.Save();
            var session = App.ActivateSession(_session, branch);
            new MainWindow(session).Show();
            Close();
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or DataConcurrencyException or SqlException or IOException)
        { ShowAdministrationError(exception); }
    }

    private UIElement BuildBranchAdminsPage()
    {
        var accounts = _administrationController.GetBranchAdmins().ToArray();
        var activeTenants = _administrationController.GetTenants().Where(x => x.IsActive).ToArray();
        var uncoveredOrgs = activeTenants.Count(t => !accounts.Any(a => a.TenantId == t.Id && a.IsActive));
        var table = Table(accounts,
            Column("USERNAME", nameof(StaffAccountRecord.Username), 150), Column("ADMINISTRATOR", nameof(StaffAccountRecord.FullName), 220),
            Column("ORGANIZATION", nameof(StaffAccountRecord.TenantName), 230), Column("STATUS", nameof(StaffAccountRecord.Status), 100));
        table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is StaffAccountRecord record) OpenBranchAdminDialog(record); };
        var root = VerticalPage();
        root.Children.Add(PageHeader("Branch administrators", "Assign organization-scoped administrators. Branch admins manage operational staff only within their own tenant.",
            ActionButton("Edit selected", (_, _) => { if (table.SelectedItem is StaffAccountRecord record) OpenBranchAdminDialog(record); else ShowSelectionRequired("branch administrator"); }, false),
            ActionButton("Toggle access", (_, _) => { if (table.SelectedItem is StaffAccountRecord record) ToggleAccount(record); else ShowSelectionRequired("branch administrator"); }, false),
            ActionButton("＋ Assign admin", (_, _) => OpenBranchAdminDialog())));
        root.Children.Add(Metrics(
            MetricCard("staff", accounts.Length.ToString(), "Branch administrators", "Assigned accounts", Brush("SageSoftBrush")),
            MetricCard("check", accounts.Count(x => x.IsActive).ToString(), "Active accounts", "Can sign in", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("feedback", accounts.Count(x => !x.IsActive).ToString(), "Inactive accounts", "Access paused", Brush("GoldSoftBrush")),
            MetricCard("organization", uncoveredOrgs.ToString(), "Orgs missing admin", uncoveredOrgs == 0 ? "All orgs covered" : "Assign admin",
                uncoveredOrgs == 0 ? Brush("SageSoftBrush") : new SolidColorBrush(Color.FromRgb(248, 233, 231)))));
        var search = new TextBox { ToolTip = "Search administrator, username or organization" };
        var statusFilter = ChoiceFilter(["All statuses", "Active", "Inactive"]);
        statusFilter.Tag = "STATUS";
        var view = ResetView(accounts);
        void Apply()
        {
            var term = search.Text.Trim();
            var status = statusFilter.SelectedItem?.ToString();
            view.Filter = item => item is StaffAccountRecord record
                && (string.IsNullOrEmpty(term) || Contains(record.Username, term) || Contains(record.FullName, term) || Contains(record.TenantName, term))
                && (status == "All statuses" || record.Status == status);
        }
        search.TextChanged += (_, _) => Apply();
        statusFilter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, statusFilter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildOrganizationsPage()
    {
        var root = VerticalPage();
        root.Children.Add(BuildWorkspaceTabStrip(
            [("organizations", "Organizations"), ("branches", "Tenant branches")],
            _superAdminOrgTab,
            tab =>
            {
                _superAdminOrgTab = tab;
                Navigate("organizations");
            }));

        if (_superAdminOrgTab == "branches")
        {
            root.Children.Add(BuildPlatformBranchesContent());
            return root;
        }

        var tenants = _administrationController.GetTenants().ToArray();
        var totalBranches = tenants.Sum(t => _administrationController.GetBranches(t.Id).Count(b => b.IsActive));
        var table = Table(tenants,
            Column("CODE", nameof(TenantRecord.Code), 100), Column("ORGANIZATION", nameof(TenantRecord.Name), 220),
            Column("DATABASE", nameof(TenantRecord.DatabasePath), 260), Column("SUBSCRIPTION", nameof(TenantRecord.SubscriptionPlanName), 150),
            Column("MAX BRANCHES", nameof(TenantRecord.MaxBranches), 115),
            Column("STATUS", nameof(TenantRecord.Status), 90));
        table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is TenantRecord record) OpenTenantDialog(record); };
        root.Children.Add(PageHeader("Organizations", "Manage isolated SQL Server tenant databases, assigned subscription plans, and active status.",
            ActionButton("Edit selected", (_, _) => { if (table.SelectedItem is TenantRecord record) OpenTenantDialog(record); else ShowSelectionRequired("organization"); }, false),
            ActionButton("＋ Add branch", (_, _) =>
            {
                if (table.SelectedItem is TenantRecord selected && selected.SubscriptionFeatures.HasFlag(SubscriptionFeatures.Branching))
                {
                    _superAdminOrgTab = "branches";
                    OpenBranchDialog(targetTenantId: selected.Id);
                }
                else
                {
                    _superAdminOrgTab = "branches";
                    OpenBranchDialog();
                }
            }, false),
            ActionButton("＋ Add organization", (_, _) => OpenTenantDialog())));
        root.Children.Add(Metrics(
            MetricCard("organization", tenants.Length.ToString(), "Total organizations", "Registered tenants", Brush("SageSoftBrush")),
            MetricCard("check", tenants.Count(x => x.IsActive).ToString(), "Active organizations", "Sign-in enabled", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("reports", tenants.Count(x => x.SubscriptionFeatures.HasFlag(SubscriptionFeatures.Branching)).ToString(), "Branch-enabled", "Multi-branch plans", Brush("GoldSoftBrush")),
            MetricCard("organization", totalBranches.ToString(), "Active branches", "Isolated branch DBs", Brush("SageSoftBrush"))));

        var search = new TextBox { ToolTip = "Search code, organization name, database, or subscription" };
        var planFilter = ChoiceFilter(new[] { "All plans" }.Concat(tenants.Select(x => x.SubscriptionPlanName).Distinct().OrderBy(x => x)));
        var statusFilter = ChoiceFilter(["All statuses", "Active", "Inactive"]);
        statusFilter.Tag = "STATUS";
        var view = ResetView(tenants);
        void Apply()
        {
            var term = search.Text.Trim();
            var plan = planFilter.SelectedItem?.ToString();
            var status = statusFilter.SelectedItem?.ToString();
            view.Filter = item => item is TenantRecord t
                && (string.IsNullOrEmpty(term) || Contains(t.Code, term) || Contains(t.Name, term) || Contains(t.DatabasePath, term) || Contains(t.SubscriptionPlanName, term))
                && (plan == "All plans" || t.SubscriptionPlanName == plan)
                && (status == "All statuses" || t.Status == status);
        }
        search.TextChanged += (_, _) => Apply();
        planFilter.SelectionChanged += (_, _) => Apply();
        statusFilter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, planFilter, statusFilter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private sealed record SubscriptionPlanRow(SubscriptionPlanRecord Plan, int AssignedOrganizations)
    {
        public string Code => Plan.Code;
        public string Name => Plan.Name;
        public string Modules => Plan.Modules;
        public int MaxBranches => Plan.MaxBranches;
        public string Status => Plan.Status;
    }

    private UIElement BuildSubscriptionsPage()
    {
        var plans = _administrationController.GetSubscriptionPlans().ToArray();
        var tenants = _administrationController.GetTenants();
        var rows = plans
            .Select(p => new SubscriptionPlanRow(p, tenants.Count(t => string.Equals(t.SubscriptionPlanCode, p.Code, StringComparison.OrdinalIgnoreCase))))
            .ToArray();
        var table = Table(rows,
            Column("CODE", nameof(SubscriptionPlanRow.Code), 95), Column("PLAN", nameof(SubscriptionPlanRow.Name), 165),
            Column("ORGS", nameof(SubscriptionPlanRow.AssignedOrganizations), 70),
            Column("MODULES", nameof(SubscriptionPlanRow.Modules), 540), Column("BRANCH LIMIT", nameof(SubscriptionPlanRow.MaxBranches), 110),
            Column("STATUS", nameof(SubscriptionPlanRow.Status), 95));
        table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is SubscriptionPlanRow row) OpenSubscriptionDialog(row.Plan); };
        var root = VerticalPage();
        root.Children.Add(PageHeader("Subscription settings", "Define module flags and branch limits for each tier. Assign a plan to any tenant from Organizations & branches.",
            ActionButton("Edit selected", (_, _) => { if (table.SelectedItem is SubscriptionPlanRow row) OpenSubscriptionDialog(row.Plan); else ShowSelectionRequired("subscription plan"); }, false),
            ActionButton("＋ Add plan", (_, _) => OpenSubscriptionDialog())));
        root.Children.Add(Metrics(
            MetricCard("reports", plans.Length.ToString(), "Subscription plans", "Configured tiers", Brush("SageSoftBrush")),
            MetricCard("check", plans.Count(x => x.IsActive).ToString(), "Active plans", "Available for assignment", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("organization", tenants.Count.ToString(), "Assigned organizations", "Mapped to a plan", Brush("GoldSoftBrush")),
            MetricCard("organization", plans.Count(x => x.Features.HasFlag(SubscriptionFeatures.Branching)).ToString(), "Branch-enabled plans", "Allow multiple branches", Brush("SageSoftBrush"))));

        var search = new TextBox { ToolTip = "Search plan code, name, or module flag" };
        var statusFilter = ChoiceFilter(["All statuses", "Active", "Inactive"]);
        statusFilter.Tag = "STATUS";
        var view = ResetView(rows);
        void Apply()
        {
            var term = search.Text.Trim();
            var status = statusFilter.SelectedItem?.ToString();
            view.Filter = item => item is SubscriptionPlanRow r
                && (string.IsNullOrEmpty(term) || Contains(r.Code, term) || Contains(r.Name, term) || Contains(r.Modules, term))
                && (status == "All statuses" || r.Status == status);
        }
        search.TextChanged += (_, _) => Apply();
        statusFilter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, statusFilter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildAuditPage()
    {
        var records = _administrationController.GetAuditLogs(_session);
        var table = Table(records,
            Column("TIME", nameof(AuditLogRecord.Occurred), 165), Column("ACTOR", nameof(AuditLogRecord.ActorUsername), 160),
            Column("ACTION", nameof(AuditLogRecord.Action), 130), Column("ENTITY", nameof(AuditLogRecord.EntityType), 125),
            Column("RECORD", nameof(AuditLogRecord.EntityId), 145), Column("DETAILS", nameof(AuditLogRecord.Details), 350));
        var root = VerticalPage();
        root.Children.Add(PageHeader(_session.Role == UserRole.SuperAdmin ? "Master audit logs" : "Audit logs",
            "Review access-control, subscription, tenant, and transaction audit trails without modifying operational data."));
        if (_session.Role == UserRole.SuperAdmin)
        {
            root.Children.Add(Metrics(
                MetricCard("audit", records.Count.ToString(), "Audit events", "Master governance log", Brush("SageSoftBrush")),
                MetricCard("staff", records.Count(x => x.EntityType == "User").ToString(), "Account changes", "Role & access updates", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
                MetricCard("organization", records.Count(x => x.EntityType is "Tenant" or "Branch").ToString(), "Tenant & branch", "Isolation & provisioning", Brush("GoldSoftBrush")),
                MetricCard("reports", records.Count(x => x.EntityType == "SubscriptionPlan").ToString(), "Plan updates", "Entitlement changes", Brush("SageSoftBrush"))));
        }
        var search = new TextBox { ToolTip = "Search actor, action, entity or details" };
        var entities = new[] { "All entities" }.Concat(records.Select(x => x.EntityType).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x)).ToArray();
        var entityFilter = ChoiceFilter(entities);
        var view = ResetView(records);
        void Apply()
        {
            var term = search.Text.Trim();
            var entity = entityFilter.SelectedItem?.ToString();
            view.Filter = item => item is AuditLogRecord record
                && (string.IsNullOrEmpty(term) || Contains(record.ActorUsername, term) || Contains(record.Action, term) || Contains(record.EntityType, term) || Contains(record.Details, term))
                && (entity == "All entities" || record.EntityType == entity);
        }
        search.TextChanged += (_, _) => Apply();
        entityFilter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, entityFilter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private void OpenStaffDialog(StaffAccountRecord? existing = null)
    {
        var dialog = new RecordDialog(this, existing is null ? "Add branch staff" : "Update staff role",
            "The account is stored in the master database and can access only this organization.",
            [
                new("username", "Username", Value: existing?.Username),
                new("name", "Full name", Value: existing?.FullName),
                new("role", "Branch role", FieldKind.Choice, existing?.Role.ToString() ?? UserRole.Receptionist.ToString(), [UserRole.Receptionist.ToString(), UserRole.Manager.ToString(), UserRole.Veterinarian.ToString()]),
                new("password", existing is null ? "Temporary password" : "New password", Value: "", Required: existing is null, Help: existing is null ? "Required for a new account." : "Leave blank to keep the current password.", SpanColumns: true)
            ]);
        if (dialog.ShowModal() != true) return;
        try
        {
            _master.SaveBranchStaff(_session, existing, dialog.Text("username"), dialog.Text("name"), Enum.Parse<UserRole>(dialog.Text("role")), dialog.Text("password"));
            Navigate("staff");
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or DataConcurrencyException or SqlException)
        {
            ShowAdministrationError(exception);
        }
    }

    private void ToggleAccount(StaffAccountRecord account)
    {
        var action = account.IsActive ? "deactivate" : "reactivate";
        if (MessageBox.Show(this, $"{action} {account.Username}?", "Account access", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            _master.SetAccountActive(_session, account, !account.IsActive);
            Navigate(account.Role == UserRole.Admin ? "branch-admins" : "staff");
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or DataConcurrencyException or SqlException)
        { ShowAdministrationError(exception); }
    }

    private void OpenTenantDialog(TenantRecord? existing = null)
    {
        var plans = _master.GetSubscriptionPlans().Where(x => x.IsActive || x.Code == existing?.SubscriptionPlanCode).ToArray();
        var labels = plans.ToDictionary(x => $"{x.Name} ({x.Code})", x => x);
        if (labels.Count == 0) { MessageBox.Show(this, "Create an active subscription plan first.", "Organizations"); return; }
        var selectedPlan = existing is null ? labels.Keys.First() : labels.First(x => x.Value.Code == existing.SubscriptionPlanCode).Key;
        var dialog = new RecordDialog(this, existing is null ? "Add organization" : "Edit organization",
            "Each organization has a separate tenant database and one subscription. Deactivating prevents sign-in.",
            [
                new("code", "Organization code", Value: existing?.Code),
                new("name", "Organization name", Value: existing?.Name),
                new("plan", "Subscription plan", FieldKind.Choice, selectedPlan, labels.Keys.ToArray()),
                new("active", "Active", FieldKind.CheckBox, existing?.IsActive ?? true, Required: false)
            ]);
        if (dialog.ShowModal() != true) return;
        try
        {
            _master.SaveTenant(_session, existing, dialog.Text("code"), dialog.Text("name"), dialog.Bool("active"), labels[dialog.Text("plan")].Code);
            Navigate("organizations");
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or DataConcurrencyException or SqlException)
        { ShowAdministrationError(exception); }
    }

    private void OpenSubscriptionDialog(SubscriptionPlanRecord? existing = null)
    {
        var fields = new List<FieldDefinition>
        {
            new("code", "Plan code", existing is null ? FieldKind.Text : FieldKind.ReadOnly, existing?.Code),
            new("name", "Plan name", Value: existing?.Name),
            new("branches", "Maximum branches", FieldKind.Number, existing?.MaxBranches ?? 1),
            new("active", "Active plan", FieldKind.CheckBox, existing?.IsActive ?? true, Required: false)
        };
        foreach (var feature in Enum.GetValues<SubscriptionFeatures>().Where(x => x is not SubscriptionFeatures.None and not SubscriptionFeatures.All))
            fields.Add(new(feature.ToString(), feature.ToString(), FieldKind.CheckBox, existing?.Features.HasFlag(feature) ?? false, Required: false));
        var dialog = new RecordDialog(this, existing is null ? "Add subscription plan" : "Edit subscription plan",
            "Choose the modules available to companies on this plan. Existing records remain stored if a module is removed.", fields);
        if (dialog.ShowModal() != true) return;
        var features = SubscriptionFeatures.None;
        foreach (var feature in Enum.GetValues<SubscriptionFeatures>().Where(x => x is not SubscriptionFeatures.None and not SubscriptionFeatures.All))
            if (dialog.Bool(feature.ToString())) features |= feature;
        try
        {
            _master.SaveSubscriptionPlan(_session, existing, dialog.Text("code"), dialog.Text("name"), features, dialog.Number("branches"), dialog.Bool("active"));
            Navigate("subscriptions");
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or SqlException)
        { ShowAdministrationError(exception); }
    }

    private void OpenBranchAdminDialog(StaffAccountRecord? existing = null)
    {
        var tenants = _master.GetTenants().Where(x => x.IsActive || x.Id == existing?.TenantId).ToArray();
        if (tenants.Length == 0) { MessageBox.Show(this, "Activate an organization before assigning an administrator.", "Branch administrators"); return; }
        var labels = tenants.ToDictionary(x => $"{x.Code} · {x.Name}", x => x);
        var selected = existing is null ? labels.Keys.First() : labels.First(x => x.Value.Id == existing.TenantId).Key;
        var dialog = new RecordDialog(this, existing is null ? "Assign branch administrator" : "Update branch administrator",
            "Super Admin selects the organization; the account cannot administer other tenant databases.",
            [
                new("tenant", "Organization", FieldKind.Choice, selected, labels.Keys.ToArray()),
                new("username", "Username", Value: existing?.Username),
                new("name", "Full name", Value: existing?.FullName),
                new("password", existing is null ? "Temporary password" : "New password", Value: "", Required: existing is null, Help: existing is null ? "Required for a new administrator." : "Leave blank to keep the current password.", SpanColumns: true)
            ]);
        if (dialog.ShowModal() != true) return;
        try
        {
            _master.SaveBranchAdmin(_session, existing, labels[dialog.Text("tenant")].Id, dialog.Text("username"), dialog.Text("name"), dialog.Text("password"));
            Navigate("branch-admins");
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException or DataConcurrencyException or SqlException)
        {
            ShowAdministrationError(exception);
        }
    }

    private static Grid TwoColumnGrid(double left, double right)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(left, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(right, GridUnitType.Star) });
        return grid;
    }

    private void ShowAdministrationError(Exception exception)
    {
        var message = exception is SqlException { Number: 2601 or 2627 }
            ? "That username already exists. Choose another username or edit the existing account."
            : exception.Message;
        MessageBox.Show(this, message, "PawCare administration", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
