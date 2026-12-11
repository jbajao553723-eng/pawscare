using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private UIElement BuildAdminDashboard()
    {
        var today = DateTime.Today;
        var tenant = _master.GetTenant(_session.TenantId);
        var staff = _master.GetStaff(_session.TenantId).Where(x => x.Role != UserRole.Admin).ToArray();
        var sync = _sync.GetStatus();
        var hasPromotions = PageIncluded("promotions");
        var hasIncrementalSync = PageIncluded("incremental-sync");
        var hasReports = PageIncluded("reports");
        var pendingPromotions = hasPromotions ? Data.Promotions.Count(x => x.Approval == "Needs review") : 0;
        var activePromotions = hasPromotions ? Data.Promotions.Count(x => PromotionWorkflowService.CanDeliver(x, today)) : 0;
        var consentedClients = Data.Clients.Count(x => x.MarketingConsent);
        var consentPercent = Percentage(consentedClients, Data.Clients.Count);
        var avgSatisfaction = Data.Feedback.Count == 0 ? 0 : Data.Feedback.Average(x => x.Rating);
        var recentAudits = _store.GetAuditLogs(6);

        var root = VerticalPage();
        var headerActions = new List<UIElement>
        {
            BuildDateBadge(),
            ActionButton("Email settings", (_, _) => OpenEmailSettingsDialog(), false)
        };
        if (hasPromotions && pendingPromotions > 0)
            headerActions.Add(ActionButton($"Review promotions ({pendingPromotions})", (_, _) => NavigatePromotions("Needs review"), false));
        if (hasReports)
            headerActions.Add(ActionButton("Business intelligence", (_, _) => Navigate("reports"), false));
        headerActions.Add(ActionButton("Manage staff", (_, _) => Navigate("staff")));

        root.Children.Add(PageHeader(
            "Branch administration",
            $"Staff access control, campaign approvals, business intelligence governance, and data protection for {_session.TenantName} ({tenant.SubscriptionPlanName} plan).",
            headerActions.ToArray()));

        root.Children.Add(ClickableMetrics(
            ClickableMetricCard("staff", staff.Length.ToString(), "Staff accounts",
                $"{staff.Count(x => x.IsActive)} active branch users", Brush("SageSoftBrush"),
                () => Navigate("staff")),
            hasPromotions
                ? ClickableMetricCard("promotion", pendingPromotions.ToString(), "Promotions to review",
                    $"{activePromotions} active · {consentPercent}% opted-in", Brush("GoldSoftBrush"),
                    () => NavigatePromotions(pendingPromotions > 0 ? "Needs review" : "All"))
                : ClickableMetricCard("feedback", Data.Feedback.Count(x => x.Status is "Open" or "Escalated").ToString(), "Open client cases",
                    "Escalations & feedback", Brush("GoldSoftBrush"),
                    PageIncluded("feedback") ? () => Navigate("feedback") : null),
            hasIncrementalSync
                ? ClickableMetricCard("sync", sync.PendingEvents.ToString(), "Pending sync events",
                    $"Last backup: {sync.LastBackup}", new SolidColorBrush(Color.FromRgb(232, 242, 244)),
                    PageIncluded("sync") ? () => Navigate("sync") : null)
                : ClickableMetricCard("records", sync.LastFullBackupUtc is null ? "Pending" : "Protected", "Cloud backup",
                    sync.LastBackup, new SolidColorBrush(Color.FromRgb(232, 242, 244)),
                    PageIncluded("sync") ? () => Navigate("sync") : null),
            ClickableMetricCard("audit", recentAudits.Count.ToString(), "Recent audit events",
                "Local governance log", new SolidColorBrush(Color.FromRgb(248, 233, 231)),
                () => Navigate("audit"))));

        var grid = TwoColumnGrid(1.15, 1);
        var leftColumn = new StackPanel();

        // Staff coverage panel
        var roles = new StackPanel();
        roles.Children.Add(SectionHeading("Branch staff coverage", "Operational accounts assigned in the master directory"));
        foreach (var group in staff.GroupBy(x => x.Role).OrderBy(x => x.Key.ToString()))
            roles.Children.Add(InfoRow(group.Count().ToString(), group.Key.ToString(), $"{group.Count(x => x.IsActive)} active account{(group.Count(x => x.IsActive) == 1 ? "" : "s")}", "Branch role"));
        var manageStaffBtn = ActionButton("Manage staff & roles", (_, _) => Navigate("staff"), false);
        manageStaffBtn.Margin = new Thickness(0, 14, 0, 0);
        roles.Children.Add(manageStaffBtn);
        var rolesPanel = Panel(roles);
        rolesPanel.Margin = new Thickness(0, 0, 0, 16);
        leftColumn.Children.Add(rolesPanel);

        // Pending governance items (promotions awaiting approval, consent compliance & escalations)
        var governance = new StackPanel();
        governance.Children.Add(SectionHeading("Governance & campaign approvals", "Campaign sign-off, consent compliance, and escalated client cases"));
        var govItems = 0;
        if (hasPromotions)
        {
            governance.Children.Add(InfoRow($"{consentPercent}%", "Marketing consent pool",
                $"{consentedClients} of {Data.Clients.Count} clients opted in for promotional outreach · {activePromotions} active offer{(activePromotions == 1 ? "" : "s")}",
                "Compliant"));
            govItems++;
            foreach (var p in Data.Promotions.Where(x => x.Approval == "Needs review").Take(4))
            {
                governance.Children.Add(InfoRow(p.Code, p.Name, $"Submitted by {EmptyLabel(p.SubmittedBy)} · {p.OfferValue} · {p.Audience}", "Needs review"));
                govItems++;
            }
        }
        var openEscalations = Data.Feedback.Count(x => x.Status is "Open" or "Escalated");
        if (openEscalations > 0 && PageIncluded("feedback"))
        {
            governance.Children.Add(ActionQueueButton("feedback", "Open client escalations", "Cases awaiting review or resolution", openEscalations, (_, _) => Navigate("feedback"), true));
            govItems++;
        }
        if (govItems == 0)
            governance.Children.Add(EmptyState("check", "No pending approvals", "No promotional offers or escalated cases are waiting for administrator review."));
        var govButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        if (hasPromotions && pendingPromotions > 0)
            govButtons.Children.Add(ActionButton($"Review {pendingPromotions} pending offer{(pendingPromotions == 1 ? "" : "s")}", (_, _) => NavigatePromotions("Needs review")));
        if (hasReports)
            govButtons.Children.Add(ActionButton("Open BI graphs & reports", (_, _) => Navigate("reports"), false));
        if (govButtons.Children.Count > 0) governance.Children.Add(govButtons);
        leftColumn.Children.Add(Panel(governance));
        grid.Children.Add(leftColumn);

        // Right column: System protection + Recent Audit Log
        var rightColumn = new StackPanel();
        var protection = new StackPanel();
        protection.Children.Add(SectionHeading("System, email & data protection", "Subscription entitlement, automated Gmail SMTP, and recovery status"));
        var emailSettings = EmailSettingsStore.Load();
        protection.Children.Add(InfoRow("PLAN", tenant.SubscriptionPlanName,
            hasIncrementalSync
                ? "Includes incremental sync, full backup, and multi-branch governance"
                : "Includes full cloud backup, promotions, satisfaction, and BI graphs & reports",
            "Active"));
        protection.Children.Add(InfoRow("SMTP", "Automated client email",
            emailSettings.IsConfigured ? $"Connected as {emailSettings.SenderEmail}" : "Not configured (opens local email drafts)",
            emailSettings.IsConfigured ? "Active" : "Manual"));
        if (hasIncrementalSync)
            protection.Children.Add(InfoRow(sync.PendingEvents.ToString(), "Transactional outbox", "Idempotent local events queued for sync", "Protected"));
        else if (PageIncluded("satisfaction"))
            protection.Children.Add(InfoRow($"{avgSatisfaction:0.0}/5", "Branch client satisfaction", $"{Data.Feedback.Count} recorded client feedback cases", avgSatisfaction >= 4.0 ? "On track" : "Watch"));
        protection.Children.Add(InfoRow("Backup", "Last cloud backup", sync.LastBackup, sync.LastFullBackupUtc is null ? "Pending" : "Ready"));
        protection.Children.Add(InfoRow("SQL", "Operational database", _store.StoragePath, "Primary"));
        var sysButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        sysButtons.Children.Add(ActionButton("Email settings", (_, _) => OpenEmailSettingsDialog(), false));
        if (PageIncluded("sync"))
            sysButtons.Children.Add(ActionButton("Sync & backup", (_, _) => Navigate("sync"), false));
        protection.Children.Add(sysButtons);
        var protectionPanel = Panel(protection);
        protectionPanel.Margin = new Thickness(0, 0, 0, 16);
        rightColumn.Children.Add(protectionPanel);

        var auditPanel = new StackPanel();
        auditPanel.Children.Add(SectionHeading("Recent branch audit trail", "Latest recorded administrative and operational changes"));
        foreach (var log in recentAudits.Take(5))
            auditPanel.Children.Add(InfoRow(log.Action, $"{log.EntityType} · {log.EntityId}", $"{log.ActorUsername} · {log.Details}", log.Occurred));
        if (recentAudits.Count == 0)
            auditPanel.Children.Add(EmptyState("audit", "No audit events yet", "Local database changes will appear here automatically."));
        var auditBtn = ActionButton("Open full audit logs", (_, _) => Navigate("audit"), false);
        auditBtn.Margin = new Thickness(0, 14, 0, 0);
        auditPanel.Children.Add(auditBtn);
        rightColumn.Children.Add(Panel(auditPanel));

        Grid.SetColumn(rightColumn, 2);
        grid.Children.Add(rightColumn);
        root.Children.Add(grid);
        return root;
    }

    // =========================================================================
    // SUPER ADMIN — Unified Platform Command Center (Zero Duplication)
    // =========================================================================
    private UIElement BuildSuperAdminDashboard()
    {
        var tenants = _administrationController.GetTenants();
        var admins = _administrationController.GetBranchAdmins();
        var plans = _administrationController.GetSubscriptionPlans();
        var masterAudits = _master.GetAuditLogs(limit: 250);
        var branchCounts = tenants.ToDictionary(t => t.Id, t => _administrationController.GetBranches(t.Id).Count(b => b.IsActive), StringComparer.Ordinal);
        var totalActiveBranches = branchCounts.Values.Sum();
        var orgsWithoutAdmin = tenants.Where(t => t.IsActive && !admins.Any(a => a.TenantId == t.Id && a.IsActive)).ToArray();
        var inactiveOrgs = tenants.Count(t => !t.IsActive);

        var root = VerticalPage();
        root.Children.Add(PageHeader(
            "Platform administration",
            $"Central governance for organizations, isolated branch databases, subscriptions, and branch administrators on {_administrationServer.Name}.",
            BuildDateBadge(),
            ActionButton("＋ Add organization", (_, _) => OpenTenantDialog(), false),
            ActionButton("＋ Assign branch admin", (_, _) => OpenBranchAdminDialog())));

        root.Children.Add(ClickableMetrics(
            ClickableMetricCard("organization", tenants.Count.ToString(), "Organizations",
                $"{tenants.Count(x => x.IsActive)} active · {totalActiveBranches} active branch{(totalActiveBranches == 1 ? "" : "es")}", Brush("SageSoftBrush"),
                () => { _superAdminOrgTab = "organizations"; Navigate("organizations"); }),
            ClickableMetricCard("staff", admins.Count.ToString(), "Branch administrators",
                orgsWithoutAdmin.Length > 0 ? $"{orgsWithoutAdmin.Length} org missing admin" : $"{admins.Count(x => x.IsActive)} active accounts",
                orgsWithoutAdmin.Length > 0 ? new SolidColorBrush(Color.FromRgb(248, 233, 231)) : new SolidColorBrush(Color.FromRgb(232, 242, 244)),
                () => Navigate("branch-admins")),
            ClickableMetricCard("reports", plans.Count(x => x.IsActive).ToString(), "Subscription plans",
                $"{tenants.Count(x => x.SubscriptionFeatures.HasFlag(SubscriptionFeatures.Branching))} branch-enabled org{(tenants.Count(x => x.SubscriptionFeatures.HasFlag(SubscriptionFeatures.Branching)) == 1 ? "" : "s")}", Brush("GoldSoftBrush"),
                () => Navigate("subscriptions")),
            ClickableMetricCard("audit", masterAudits.Count.ToString(), "Master audit events",
                "Platform governance trail", Brush("SageSoftBrush"),
                () => Navigate("audit"))));

        var grid = TwoColumnGrid(1.3, 0.9);
        var orgPanel = new StackPanel();
        orgPanel.Children.Add(SectionHeading("Organization & branch directory", "Isolated SQL Server tenant databases, active branches, and administrator coverage"));
        foreach (var tenant in tenants)
        {
            var activeAdmins = admins.Count(x => x.TenantId == tenant.Id && x.IsActive);
            var activeBranches = branchCounts[tenant.Id];
            var branchLabel = $"{activeBranches} branch{(activeBranches == 1 ? "" : "es")}";
            var adminLabel = activeAdmins == 0 ? "No active admin" : $"{activeAdmins} admin{(activeAdmins == 1 ? "" : "s")}";
            orgPanel.Children.Add(InfoRow(tenant.Code, $"{tenant.Name} · {tenant.SubscriptionPlanName}",
                $"{tenant.DatabasePath} · {branchLabel} · {adminLabel}",
                tenant.IsActive ? "Active" : "Inactive"));
        }
        var orgFooter = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        orgFooter.Children.Add(ActionButton("Manage organizations", (_, _) => { _superAdminOrgTab = "organizations"; Navigate("organizations"); }, false));
        orgFooter.Children.Add(ActionButton("Manage branches", (_, _) => { _superAdminOrgTab = "branches"; Navigate("organizations"); }, false));
        orgPanel.Children.Add(orgFooter);
        grid.Children.Add(Panel(orgPanel));

        var right = new StackPanel();
        var healthPanel = new StackPanel();
        healthPanel.Children.Add(SectionHeading("Platform health & infrastructure", "Governance checks and active SQL Server target"));
        healthPanel.Children.Add(InfoRow("SQL", _administrationServer.Name,
            $"{_administrationServer.Instance} · prefix {_administrationServer.DatabasePrefix}", "Connected"));
        healthPanel.Children.Add(InfoRow(orgsWithoutAdmin.Length.ToString(), "Organizations missing admin",
            orgsWithoutAdmin.Length == 0 ? "Every active organization has an assigned branch administrator" : string.Join(", ", orgsWithoutAdmin.Select(x => x.Name)),
            orgsWithoutAdmin.Length == 0 ? "Covered" : "Action"));
        healthPanel.Children.Add(InfoRow(inactiveOrgs.ToString(), "Inactive organizations",
            inactiveOrgs == 0 ? "All registered organizations are active" : "Deactivated organizations are blocked from sign-in",
            inactiveOrgs == 0 ? "Healthy" : "Paused"));
        var infraBtn = ActionButton("Open sync, backup & servers", (_, _) => { _superAdminSyncTab = "sync"; Navigate("sync"); }, false);
        infraBtn.Margin = new Thickness(0, 14, 0, 0);
        healthPanel.Children.Add(infraBtn);
        var healthBorder = Panel(healthPanel);
        healthBorder.Margin = new Thickness(0, 0, 0, 16);
        right.Children.Add(healthBorder);

        var masterAuditPanel = new StackPanel();
        masterAuditPanel.Children.Add(SectionHeading("Recent platform audit events", "Latest tenant, branch, plan, and admin account activity"));
        foreach (var log in masterAudits.Take(5))
            masterAuditPanel.Children.Add(InfoRow(log.Action, $"{log.EntityType} · {log.EntityId}", $"{log.ActorUsername} · {log.Details}", log.Occurred));
        if (masterAudits.Count == 0)
            masterAuditPanel.Children.Add(EmptyState("audit", "No platform events yet", "Master governance changes will appear here."));
        var auditBtn = ActionButton("Open master audit logs", (_, _) => Navigate("audit"), false);
        auditBtn.Margin = new Thickness(0, 14, 0, 0);
        masterAuditPanel.Children.Add(auditBtn);
        right.Children.Add(Panel(masterAuditPanel));

        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        root.Children.Add(grid);
        return root;
    }

    // =========================================================================
    // Manager Client-Driven Visual Graphs (100% live from Data.Clients & Visits)
    // =========================================================================
    private sealed record DashboardChartPoint(string Label, int Value, string Detail);

    private Border BuildClientRecencyChartPanel(DateTime today)
    {
        var total = Data.Clients.Count;
        var active30 = Data.Clients.Count(x => x.LastVisit is { } v && v.Date >= today.AddDays(-30));
        var recent90 = Data.Clients.Count(x => x.LastVisit is { } v && v.Date < today.AddDays(-30) && v.Date >= today.AddDays(-90));
        var due180 = Data.Clients.Count(x => x.LastVisit is { } v && v.Date < today.AddDays(-90) && v.Date >= today.AddMonths(-6));
        var inactiveOrNew = Data.Clients.Count(x => x.LastVisit is null || x.LastVisit.Value.Date < today.AddMonths(-6));

        var points = new[]
        {
            new DashboardChartPoint("0–30 days", active30, $"{active30} client{(active30 == 1 ? "" : "s")} seen in the last 30 days"),
            new DashboardChartPoint("31–90 days", recent90, $"{recent90} client{(recent90 == 1 ? "" : "s")} seen 1–3 months ago"),
            new DashboardChartPoint("91–180 days", due180, $"{due180} client{(due180 == 1 ? "" : "s")} due for recall"),
            new DashboardChartPoint("6+ mo / New", inactiveOrNew, $"{inactiveOrNew} new or inactive client{(inactiveOrNew == 1 ? "" : "s")}")
        };

        return BuildDashboardColumnChartPanel(
            "Client visit recency",
            $"Retention distribution across {total} registered client{(total == 1 ? "" : "s")} · click any bar to see clients",
            points,
            onSelect: point => ShowBiDrillDownDialog("Client recency & retention", point.Label));
    }

    private Border BuildClientServiceDemandChartPanel()
    {
        var activeAppointments = Data.Appointments.Where(x => x.Status != "Cancelled").ToArray();
        var points = activeAppointments
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Service) ? "General visit" : x.Service.Trim())
            .Select(g =>
            {
                var uniqueClients = g.Select(x => string.IsNullOrWhiteSpace(x.ClientId) ? x.ClientName : x.ClientId)
                    .Distinct(StringComparer.OrdinalIgnoreCase).Count();
                return new DashboardChartPoint(
                    g.Key,
                    g.Count(),
                    $"{g.Count()} visit{(g.Count() == 1 ? "" : "s")} · {uniqueClients} unique client{(uniqueClients == 1 ? "" : "s")}");
            })
            .OrderByDescending(x => x.Value)
            .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToArray();

        return BuildDashboardHorizontalBarPanel(
            "Top client services booked",
            $"Based on {activeAppointments.Length} non-cancelled client appointment{(activeAppointments.Length == 1 ? "" : "s")} · click any service to inspect",
            points,
            showPercent: false,
            onSelect: point => ShowBiDrillDownDialog("Top requested services", point.Label));
    }

    // =========================================================================
    // Shared Actionable Queue & Component Helpers
    // =========================================================================
    private Border BuildNeedsAttentionPanel(DateTime today)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading("Needs attention right now", "Overdue follow-ups, high-priority cases, and returned offers"));

        var itemsAdded = 0;
        if (PageIncluded("reminders"))
        {
            var dueReminders = Data.Reminders.Count(x => x.Status != "Sent" && x.DueDate.Date <= today);
            if (dueReminders > 0)
            {
                panel.Children.Add(ActionQueueButton("reminder", "Due & overdue reminders",
                    "Send automated Gmail reminders or email drafts", dueReminders,
                    (_, _) => NavigateReminders("Due & overdue"), true));
                itemsAdded++;
            }
        }
        if (PageIncluded("inquiries"))
        {
            var dueInquiries = Data.Inquiries.Count(x => x.FollowUpDate?.Date <= today && x.Status is not "Resolved" and not "Closed");
            if (dueInquiries > 0)
            {
                panel.Children.Add(ActionQueueButton("message", "Inquiry follow-ups due",
                    "Promised client callbacks due today or earlier", dueInquiries,
                    (_, _) => Navigate("inquiries"), true));
                itemsAdded++;
            }
        }
        if (PageIncluded("feedback-intake"))
        {
            var urgentCases = Data.Feedback.Count(x => x.Priority is "Urgent" or "High" && x.Status is not "Reviewed" and not "Closed");
            if (urgentCases > 0)
            {
                panel.Children.Add(ActionQueueButton("feedback", "High-priority client cases",
                    "Complaints and urgent feedback awaiting follow-up", urgentCases,
                    (_, _) => Navigate("feedback-intake"), true));
                itemsAdded++;
            }
        }
        if (PageIncluded("promotions"))
        {
            var rejectedOffers = Data.Promotions.Count(x => x.Approval == "Rejected");
            if (rejectedOffers > 0)
            {
                panel.Children.Add(ActionQueueButton("promotion", "Promotions needing revision",
                    "Returned by administrator with feedback", rejectedOffers,
                    (_, _) => NavigatePromotions("Drafts & revisions"), true));
                itemsAdded++;
            }
        }

        if (itemsAdded == 0)
            panel.Children.Add(EmptyState("check", "All clear", "No overdue reminders, urgent cases, or returned offers right now."));

        var border = Panel(panel, new Thickness(18, 18, 18, 14));
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    private Border BuildManagerPriorityPanel(DateTime today)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading("Manager priority queue", "Open escalations and overdue client commitments"));

        var escalations = Data.Feedback
            .Where(x => x.Status is "Open" or "Escalated")
            .OrderByDescending(x => x.Priority == "Urgent")
            .ThenBy(x => x.Rating)
            .Take(4)
            .ToArray();
        foreach (var item in escalations)
            panel.Children.Add(InfoRow(item.Priority, $"{item.ClientName} · {item.PetName}", $"{item.Category} · {item.Comment}", item.Status));

        var overdueInquiries = Data.Inquiries.Count(x => x.FollowUpDate?.Date <= today && x.Status is not "Resolved" and not "Closed");
        if (overdueInquiries > 0)
            panel.Children.Add(ActionQueueButton("message", "Overdue inquiry follow-ups", "Open conversations past follow-up date", overdueInquiries, (_, _) => Navigate("inquiries"), true));

        if (escalations.Length == 0 && overdueInquiries == 0)
            panel.Children.Add(EmptyState("check", "Queue clear", "No open escalations or overdue inquiry commitments."));

        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    private static Border BuildDateBadge() => new()
    {
        Background = Brushes.White,
        BorderBrush = Brush("LineBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(13, 10, 13, 10),
        Child = Text(DateTime.Today.ToString("dddd, MMMM d"), 10, Brush("MutedBrush"))
    };

    private static UniformGrid ClickableMetrics(params FrameworkElement[] cards)
    {
        var grid = new UniformGrid { Columns = cards.Length, Margin = new Thickness(0, 0, 0, 18) };
        for (var index = 0; index < cards.Length; index++)
        {
            cards[index].Margin = new Thickness(0, 0, index == cards.Length - 1 ? 0 : 12, 0);
            grid.Children.Add(cards[index]);
        }
        return grid;
    }

    private static FrameworkElement ClickableMetricCard(string iconKey, string value, string label, string trend, Brush accent, Action? onClick)
    {
        var card = MetricCard(iconKey, value, label, trend, accent);
        AttachRichToolTip(card,
            label,
            value,
            trend,
            onClick is not null ? $"Click to open {label}." : "Live metric summary.");
        if (onClick is not null)
        {
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) => onClick();
        }
        card.MouseEnter += (_, _) =>
        {
            card.BorderBrush = Brush("GoldBrush");
            card.Background = new SolidColorBrush(Color.FromRgb(252, 251, 247));
        };
        card.MouseLeave += (_, _) =>
        {
            card.BorderBrush = Brush("LineBrush");
            card.Background = Brushes.White;
        };
        return card;
    }

    private static Border BuildDashboardColumnChartPanel(string title, string subtitle, IReadOnlyList<DashboardChartPoint> points, Action<DashboardChartPoint>? onSelect = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading(title, subtitle));

        if (points.Count == 0 || points.All(x => x.Value == 0))
        {
            panel.Children.Add(EmptyState("clients", "No client data yet", "Add client profiles to populate this chart automatically."));
            return Panel(panel);
        }

        const string defaultHint = "Hover over any bar for details · Click any bar to view the matching clients.";
        var hoverText = Text(defaultHint, 8.5, Brush("MutedBrush"));
        var hoverPill = new Border
        {
            Background = Brush("CreamBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 5, 9, 5),
            Margin = new Thickness(0, 0, 0, 8),
            Child = hoverText
        };
        panel.Children.Add(hoverPill);

        var max = Math.Max(1, points.Max(x => x.Value));
        var total = Math.Max(1, points.Sum(x => x.Value));
        var chartGrid = new UniformGrid { Columns = points.Count, Height = 175, Margin = new Thickness(0, 4, 0, 0) };
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var share = point.Value * 100d / total;
            var col = new Grid();
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var barStack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            barStack.Children.Add(new TextBlock
            {
                Text = point.Value.ToString(),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("ForestDarkBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 5)
            });
            var bar = new Border
            {
                Height = Math.Max(6, point.Value / (double)max * 108),
                MaxWidth = 54,
                Background = i == 0 ? Brush("ForestBrush") : i == 1 ? Brush("GoldBrush") : Brush("SageBrush"),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(6, 6, 2, 2)
            };
            barStack.Children.Add(bar);
            col.Children.Add(barStack);

            var label = new TextBlock
            {
                Text = point.Label,
                FontSize = 9,
                Foreground = Brush("MutedBrush"),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            Grid.SetRow(label, 1);
            col.Children.Add(label);

            var host = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4, 4, 4, 2),
                Margin = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                Child = col
            };
            AttachRichToolTip(host,
                $"{title} — {point.Label}",
                $"{point.Value} ({share:0.#}%)",
                point.Detail);
            host.MouseEnter += (_, _) =>
            {
                host.Background = Brush("SagePaleBrush");
                bar.BorderBrush = Brush("ForestDarkBrush");
                hoverText.Text = $"{point.Label}: {point.Detail} ({share:0.#}% of total) · Click to view records";
                hoverText.Foreground = Brush("ForestDarkBrush");
                hoverText.FontWeight = FontWeights.SemiBold;
                hoverPill.Background = Brush("GoldSoftBrush");
                hoverPill.BorderBrush = Brush("GoldBrush");
            };
            host.MouseLeave += (_, _) =>
            {
                host.Background = Brushes.Transparent;
                bar.BorderBrush = Brushes.Transparent;
                hoverText.Text = defaultHint;
                hoverText.Foreground = Brush("MutedBrush");
                hoverText.FontWeight = FontWeights.Normal;
                hoverPill.Background = Brush("CreamBrush");
                hoverPill.BorderBrush = Brush("LineBrush");
            };
            if (onSelect is not null)
                host.MouseLeftButtonUp += (_, _) => onSelect(point);
            chartGrid.Children.Add(host);
        }
        panel.Children.Add(chartGrid);
        return Panel(panel);
    }

    private static Border BuildDashboardHorizontalBarPanel(string title, string subtitle, IReadOnlyList<DashboardChartPoint> points, bool showPercent, Action<DashboardChartPoint>? onSelect = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading(title, subtitle));

        if (points.Count == 0)
        {
            panel.Children.Add(EmptyState("clients", "No records yet", "Data will appear here automatically as client records are added."));
            return Panel(panel);
        }

        const string defaultHint = "Hover over any row for details · Click any row to view the exact records.";
        var hoverText = Text(defaultHint, 8.5, Brush("MutedBrush"));
        var hoverPill = new Border
        {
            Background = Brush("CreamBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 5, 9, 5),
            Margin = new Thickness(0, 0, 0, 8),
            Child = hoverText
        };
        panel.Children.Add(hoverPill);

        var max = showPercent ? 100 : Math.Max(1, points.Max(x => x.Value));
        foreach (var point in points)
        {
            var row = new StackPanel();
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Text(point.Label, 9.5, Brush("InkBrush"), FontWeights.Medium));
            var formattedValue = showPercent ? $"{point.Value}%" : point.Value.ToString();
            var rightText = Text(formattedValue, 9.5, Brush("ForestDarkBrush"), FontWeights.SemiBold);
            Grid.SetColumn(rightText, 1);
            header.Children.Add(rightText);
            row.Children.Add(header);

            var clamped = Math.Clamp(point.Value, 0, max);
            var bar = new Grid { Height = 8, Margin = new Thickness(0, 5, 0, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, clamped), GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, max - clamped), GridUnitType.Star) });
            bar.Children.Add(new Border
            {
                Background = showPercent && clamped >= 10 ? Brush("ForestBrush") : Brush("SageBrush"),
                CornerRadius = new CornerRadius(4)
            });
            var track = new Border { Background = new SolidColorBrush(Color.FromRgb(237, 240, 236)), CornerRadius = new CornerRadius(4) };
            Grid.SetColumn(track, 1);
            bar.Children.Add(track);
            row.Children.Add(bar);

            if (!string.IsNullOrWhiteSpace(point.Detail))
            {
                var detail = Text(point.Detail, 8, Brush("MutedBrush"));
                detail.Margin = new Thickness(0, 2, 0, 0);
                row.Children.Add(detail);
            }

            var host = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7, 4, 7, 5),
                Margin = new Thickness(-7, 1, -7, 4),
                Cursor = Cursors.Hand,
                Child = row
            };
            AttachRichToolTip(host,
                $"{title} — {point.Label}",
                formattedValue,
                point.Detail);
            host.MouseEnter += (_, _) =>
            {
                host.Background = Brush("SagePaleBrush");
                host.BorderBrush = Brush("GoldBrush");
                hoverText.Text = $"{point.Label}: {formattedValue} — {point.Detail} · Click to view records";
                hoverText.Foreground = Brush("ForestDarkBrush");
                hoverText.FontWeight = FontWeights.SemiBold;
                hoverPill.Background = Brush("GoldSoftBrush");
                hoverPill.BorderBrush = Brush("GoldBrush");
            };
            host.MouseLeave += (_, _) =>
            {
                host.Background = Brushes.Transparent;
                host.BorderBrush = Brushes.Transparent;
                hoverText.Text = defaultHint;
                hoverText.Foreground = Brush("MutedBrush");
                hoverText.FontWeight = FontWeights.Normal;
                hoverPill.Background = Brush("CreamBrush");
                hoverPill.BorderBrush = Brush("LineBrush");
            };
            if (onSelect is not null)
                host.MouseLeftButtonUp += (_, _) => onSelect(point);
            panel.Children.Add(host);
        }
        return Panel(panel);
    }
}
