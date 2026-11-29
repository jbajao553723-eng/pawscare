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
    private UIElement BuildDashboardPage() => _session.Role switch
    {
        UserRole.Receptionist => BuildReceptionistDashboard(),
        UserRole.Manager => BuildManagerDashboard(),
        UserRole.Veterinarian => BuildVeterinarianDashboard(),
        UserRole.Admin => BuildAdminDashboard(),
        _ => BuildSuperAdminDashboard()
    };

    // =========================================================================
    // RECEPTIONIST — Assigned Front-Desk Tasks, Reminders & Outreach Only
    // =========================================================================
    private UIElement BuildReceptionistDashboard()
    {
        var today = DateTime.Today;
        var root = VerticalPage();
        var hasPromotions = PageIncluded("promotions");
        var hasReminders = PageIncluded("reminders");

        var headerActions = new List<UIElement> { BuildDateBadge() };
        if (PageIncluded("clients")) headerActions.Add(ActionButton("＋ Add client", (_, _) => OpenClientDialog(), false));
        if (PageIncluded("inquiries")) headerActions.Add(ActionButton("＋ Log inquiry", (_, _) => OpenInquiryDialog(), false));
        if (hasPromotions) headerActions.Add(ActionButton("Promotional offers", (_, _) => NavigatePromotions("All"), false));
        if (PageIncluded("appointments")) headerActions.Add(ActionButton("＋ Book appointment", (_, _) => OpenAppointmentDialog()));

        root.Children.Add(PageHeader(
            hasPromotions ? "Front desk & client outreach" : "Front desk tasks",
            hasPromotions
                ? "Today's check-ins, due reminders, inquiry callbacks, and approved promotional outreach for consented clients."
                : "Today's check-ins, due client follow-ups, and active front-desk queues. Click any metric card to open its module.",
            headerActions.ToArray()));

        var todayAppointments = Data.Appointments.Count(x => x.Date.Date == today && x.Status != "Cancelled");
        var openInquiries = Data.Inquiries.Count(x => x.Status is not "Resolved" and not "Closed");
        var dueReminders = hasReminders
            ? Data.Reminders.Count(x => x.Status != "Sent" && x.DueDate.Date <= today)
            : 0;
        var openCases = Data.Feedback.Count(x => x.Status is not "Reviewed" and not "Closed");
        var deliverableOffers = hasPromotions
            ? Data.Promotions.Count(x => PromotionWorkflowService.CanDeliver(x, today))
            : 0;
        var pendingOffers = hasPromotions
            ? Data.Promotions.Count(x => x.Approval is "Needs review" or "Rejected")
            : 0;

        root.Children.Add(ClickableMetrics(
            ClickableMetricCard("calendar", todayAppointments.ToString(), "Visits today",
                $"{Data.Appointments.Count(x => x.Date.Date == today && x.Status == "Checked in")} checked in",
                Brush("SageSoftBrush"),
                PageIncluded("appointments") ? () => Navigate("appointments") : null),
            ClickableMetricCard("message", openInquiries.ToString(), "Open inquiries",
                $"{Data.Inquiries.Count(x => x.FollowUpDate?.Date <= today && x.Status is not "Resolved" and not "Closed")} due today",
                new SolidColorBrush(Color.FromRgb(232, 242, 244)),
                PageIncluded("inquiries") ? () => Navigate("inquiries") : null),
            ClickableMetricCard("reminder",
                hasReminders ? dueReminders.ToString() : Data.Clients.Count.ToString(),
                hasReminders ? "Reminders due" : "Client profiles",
                hasReminders
                    ? (dueReminders > 0 ? "Due today or overdue" : "All caught up")
                    : "Active directory",
                Brush("GoldSoftBrush"),
                hasReminders
                    ? () => NavigateReminders(dueReminders > 0 ? "Due & overdue" : "All")
                    : PageIncluded("clients") ? () => Navigate("clients") : null),
            hasPromotions
                ? ClickableMetricCard("promotion", deliverableOffers.ToString(), "Deliverable offers",
                    pendingOffers > 0 ? $"{pendingOffers} waiting or revising" : $"{Data.Clients.Count(x => x.MarketingConsent)} consented clients",
                    new SolidColorBrush(Color.FromRgb(248, 233, 231)),
                    () => NavigatePromotions(deliverableOffers > 0 ? "Active" : "All"))
                : ClickableMetricCard("feedback", openCases.ToString(), "Open client cases",
                    "Complaints & feedback",
                    new SolidColorBrush(Color.FromRgb(248, 233, 231)),
                    PageIncluded("feedback-intake") ? () => Navigate("feedback-intake") : null)));

        var workRow = TwoColumnGrid(1.35, 0.95);
        var left = new StackPanel();
        left.Children.Add(BuildTodayAppointmentsPanel());
        left.Children.Add(BuildFrontDeskFollowUpsPanel(today));
        workRow.Children.Add(left);

        var right = new StackPanel();
        right.Children.Add(BuildNeedsAttentionPanel(today));
        if (hasPromotions)
            right.Children.Add(BuildReceptionistOutreachPanel(today));
        right.Children.Add(BuildActivityPanel());
        Grid.SetColumn(right, 2);
        workRow.Children.Add(right);
        root.Children.Add(workRow);
        return root;
    }

    private Border BuildReceptionistOutreachPanel(DateTime today)
    {
        var panel = new StackPanel();
        var consentedCount = Data.Clients.Count(x => x.MarketingConsent);
        panel.Children.Add(SectionHeading("Promotional outreach queue",
            $"Approved campaigns ready for delivery and drafts pending admin review · {consentedCount} consented client{(consentedCount == 1 ? "" : "s")}"));

        var deliverable = Data.Promotions.Where(x => PromotionWorkflowService.CanDeliver(x, today)).OrderBy(x => x.EndDate).Take(3).ToArray();
        foreach (var offer in deliverable)
        {
            var stats = PromotionWorkflowService.GetAudienceStats(Data, offer, today);
            panel.Children.Add(InfoRow(offer.Code, offer.Name,
                $"{offer.Channel} · {stats.RemainingTotalCount} remaining of {stats.EligibleCount} eligible · {offer.Claims} claims",
                "Ready"));
        }

        var waiting = Data.Promotions.Where(x => x.Approval is "Needs review" or "Rejected").Take(2).ToArray();
        foreach (var offer in waiting)
            panel.Children.Add(InfoRow(offer.Code, offer.Name, $"{offer.OfferValue} · {offer.ReviewStatus}", offer.Approval));

        if (deliverable.Length == 0 && waiting.Length == 0)
            panel.Children.Add(EmptyState("promotion", "No active outreach campaigns", "Create a promotional offer draft and submit it for administrator approval."));

        var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        footer.Children.Add(ActionButton("Open promotional offers", (_, _) => NavigatePromotions("All"), false));
        footer.Children.Add(ActionButton("＋ New campaign", (_, _) => OpenPromotionDialog(), false));
        panel.Children.Add(footer);

        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    private Border BuildFrontDeskFollowUpsPanel(DateTime today)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading("Assigned follow-ups due", "Due reminders and promised inquiry callbacks requiring action today"));

        var shown = 0;
        if (PageIncluded("reminders"))
        {
            foreach (var r in Data.Reminders.Where(x => x.Status != "Sent" && x.DueDate.Date <= today).OrderBy(x => x.DueDate).Take(3))
            {
                panel.Children.Add(InfoRow(r.Channel, $"{r.ClientName} · {r.PetName}", $"{r.Type} · Due {r.DueDisplay}", r.ScheduleState));
                shown++;
            }
        }
        if (PageIncluded("inquiries"))
        {
            foreach (var q in Data.Inquiries.Where(x => x.FollowUpDate?.Date <= today && x.Status is not "Resolved" and not "Closed").OrderBy(x => x.FollowUpDate).Take(3))
            {
                panel.Children.Add(InfoRow(q.PreferredChannel, q.ClientName, $"{q.Subject} · {q.Category}", q.Priority));
                shown++;
            }
        }

        if (shown == 0)
            panel.Children.Add(EmptyState("check", "No follow-ups due", "All reminders and inquiry callbacks are up to date."));

        var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        if (PageIncluded("reminders"))
            footer.Children.Add(ActionButton("Open reminders", (_, _) => NavigateReminders("Due & overdue"), false));
        if (PageIncluded("inquiries"))
            footer.Children.Add(ActionButton("Open inquiries", (_, _) => Navigate("inquiries"), false));
        if (footer.Children.Count > 0) panel.Children.Add(footer);

        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    // =========================================================================
    // MANAGER — Operations, Client Experience & Promotional Intelligence
    // =========================================================================
    private UIElement BuildManagerDashboard()
    {
        var today = DateTime.Today;
        var root = VerticalPage();
        var hasPromotions = PageIncluded("promotions");
        var hasSatisfaction = PageIncluded("satisfaction");

        var headerActions = new List<UIElement> { BuildDateBadge() };
        if (hasSatisfaction) headerActions.Add(ActionButton("Client satisfaction", (_, _) => Navigate("satisfaction"), false));
        if (PageIncluded("feedback")) headerActions.Add(ActionButton("Review escalations", (_, _) => Navigate("feedback"), false));
        if (PageIncluded("reports")) headerActions.Add(ActionButton("Business intelligence", (_, _) => Navigate("reports")));

        root.Children.Add(PageHeader(
            hasPromotions ? "Operations & promotional oversight" : "Operations overview",
            hasPromotions
                ? "Client retention, satisfaction risk, inquiry follow-through, and read-only campaign performance linked to the six-graph BI suite."
                : "Client retention, service demand, and experience escalations derived live from your clinic's client records.",
            headerActions.ToArray()));

        var escalations = Data.Feedback.Count(x => x.Status is "Open" or "Escalated");
        var upcoming = Data.Appointments.Count(x => x.Date.Date >= today && x.Status != "Cancelled");
        var dueInquiries = Data.Inquiries.Count(x => x.FollowUpDate?.Date <= today && x.Status is not "Resolved" and not "Closed");
        var avgRating = Data.Feedback.Count == 0 ? 0 : Data.Feedback.Average(x => x.Rating);
        var consentedClients = Data.Clients.Count(x => x.MarketingConsent);

        root.Children.Add(ClickableMetrics(
            ClickableMetricCard("clients", Data.Clients.Count.ToString(), "Registered clients",
                hasPromotions
                    ? $"{consentedClients} opted in · {Data.Clients.Count(x => x.LastVisit?.Date >= today.AddDays(-30))} seen in 30d"
                    : $"{Data.Clients.Count(x => x.LastVisit?.Date >= today.AddDays(-30))} seen in 30 days",
                Brush("SageSoftBrush"),
                PageIncluded("clients") ? () => Navigate("clients") : null),
            ClickableMetricCard("calendar", upcoming.ToString(), "Upcoming visits",
                $"{Data.Appointments.Count(x => x.Date.Date == today && x.Status != "Cancelled")} scheduled today",
                new SolidColorBrush(Color.FromRgb(232, 242, 244)),
                PageIncluded("appointments") ? () => Navigate("appointments") : null),
            hasSatisfaction
                ? ClickableMetricCard("heart", $"{avgRating:0.0}/5", "Client satisfaction",
                    $"{Data.Feedback.Count} client response{(Data.Feedback.Count == 1 ? "" : "s")}", Brush("GoldSoftBrush"),
                    () => Navigate("satisfaction"))
                : ClickableMetricCard("message", dueInquiries.ToString(), "Inquiry follow-ups",
                    dueInquiries > 0 ? "Due or overdue" : "All on schedule", Brush("GoldSoftBrush"),
                    PageIncluded("inquiries") ? () => Navigate("inquiries") : null),
            ClickableMetricCard("feedback", escalations.ToString(), "Open escalations",
                $"{dueInquiries} due inquiry follow-ups", new SolidColorBrush(Color.FromRgb(248, 233, 231)),
                PageIncluded("feedback") ? () => Navigate("feedback") : null)));

        // Exactly 2 focused, live client-driven graphs tailored to Manager's plan scope
        var chartsRow = TwoColumnGrid(1, 1);
        chartsRow.Margin = new Thickness(0, 0, 0, 16);
        chartsRow.Children.Add(BuildClientRecencyChartPanel(today));
        var secondChart = hasPromotions
            ? BuildManagerCampaignConversionChartPanel()
            : BuildClientServiceDemandChartPanel();
        Grid.SetColumn(secondChart, 2);
        chartsRow.Children.Add(secondChart);
        root.Children.Add(chartsRow);

        var workRow = TwoColumnGrid(1.3, 0.95);
        var left = new StackPanel();
        left.Children.Add(BuildTodayAppointmentsPanel());
        if (hasSatisfaction)
            left.Children.Add(BuildManagerSatisfactionWatchPanel());
        workRow.Children.Add(left);

        var right = new StackPanel();
        right.Children.Add(BuildManagerPriorityPanel(today));
        if (hasPromotions && PageIncluded("reports"))
            right.Children.Add(BuildManagerCampaignBriefPanel(today));
        Grid.SetColumn(right, 2);
        workRow.Children.Add(right);
        root.Children.Add(workRow);
        return root;
    }

    private Border BuildManagerCampaignConversionChartPanel()
    {
        var delivered = Data.Promotions
            .Where(x => x.Reach > 0 || x.Claims > 0)
            .OrderByDescending(x => x.Reach == 0 ? 0 : x.Claims * 100d / x.Reach)
            .ThenByDescending(x => x.Claims)
            .Take(5)
            .Select(x =>
            {
                var rate = x.Reach == 0 ? 0 : (int)Math.Round(x.Claims * 100d / x.Reach);
                return new DashboardChartPoint(x.Name, rate, $"{x.Claims} claims from {x.Reach} reached · {x.Channel} · {x.Status}");
            })
            .ToArray();

        return BuildDashboardHorizontalBarPanel(
            "Campaign conversion pulse",
            "Claim conversion rate (%) across delivered offers · benchmark target >= 10%",
            delivered,
            showPercent: true);
    }

    private Border BuildManagerSatisfactionWatchPanel()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading("Experience themes needing attention",
            "Lowest-scoring feedback categories that can erode client retention if unresolved"));
        var themes = Data.Feedback
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Category) ? "General" : x.Category)
            .Select(g => new
            {
                Category = g.Key,
                Avg = g.Average(x => x.Rating),
                Open = g.Count(x => x.Status is "Open" or "Escalated"),
                Count = g.Count()
            })
            .OrderBy(x => x.Avg)
            .Take(4)
            .ToArray();

        foreach (var theme in themes)
            panel.Children.Add(InfoRow($"{theme.Avg:0.0}/5", theme.Category,
                $"{theme.Count} response{(theme.Count == 1 ? "" : "s")} · {theme.Open} open case{(theme.Open == 1 ? "" : "s")}",
                theme.Avg < 4.0 || theme.Open > 0 ? "Action" : "Healthy"));
        if (themes.Length == 0)
            panel.Children.Add(EmptyState("heart", "No satisfaction themes yet", "Collected client feedback ratings will be grouped here automatically."));

        var openSat = ActionButton("Open client satisfaction", (_, _) => Navigate("satisfaction"), false);
        openSat.Margin = new Thickness(0, 14, 0, 0);
        panel.Children.Add(openSat);
        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    private Border BuildManagerCampaignBriefPanel(DateTime today)
    {
        var panel = new StackPanel();
        var totalReach = Data.Promotions.Sum(x => x.Reach);
        var totalClaims = Data.Promotions.Sum(x => x.Claims);
        var portfolioRate = totalReach == 0 ? 0 : totalClaims * 100d / totalReach;
        var activeCount = Data.Promotions.Count(x => PromotionWorkflowService.CanDeliver(x, today));
        var waitingReview = Data.Promotions.Count(x => x.Approval == "Needs review");

        panel.Children.Add(SectionHeading("Promotional intelligence brief",
            "Read-only campaign portfolio health (managers evaluate results via Business Intelligence)"));
        panel.Children.Add(InfoRow($"{portfolioRate:0.0}%", "Portfolio claim conversion",
            $"{totalClaims:N0} verified claims from {totalReach:N0} reached clients (target >= 10%)",
            portfolioRate >= 10 ? "On track" : "Watch"));
        panel.Children.Add(InfoRow(activeCount.ToString(), "Active approved campaigns",
            waitingReview > 0 ? $"{waitingReview} offer{(waitingReview == 1 ? "" : "s")} awaiting admin approval" : "No campaigns stalled in review",
            activeCount > 0 ? "Active" : "Idle"));

        var openBi = ActionButton("Open 6-graph BI suite", (_, _) => Navigate("reports"), false);
        openBi.Margin = new Thickness(0, 14, 0, 0);
        panel.Children.Add(openBi);
        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    // =========================================================================
    // VETERINARIAN — Clinical Tasks & Patient Care Only (Subscription-Aware)
    // =========================================================================
    private UIElement BuildVeterinarianDashboard()
    {
        var today = DateTime.Today;
        var hasInventory = PageIncluded("inventory");
        var assigned = Data.Appointments.Where(x => Same(x.Veterinarian, _session.Name) && x.Status != "Cancelled").ToArray();
        var consultations = Data.Consultations.Where(x => Same(x.Veterinarian, _session.Name)).ToArray();
        var undocumented = assigned.Count(x => x.Date.Date <= today && !consultations.Any(c => c.AppointmentId == x.Id));
        var lowStock = hasInventory ? Data.Inventory.Count(x => x.Quantity <= x.ReorderLevel) : 0;

        var headerActions = new List<UIElement> { BuildDateBadge() };
        if (hasInventory)
            headerActions.Add(ActionButton("Review inventory", (_, _) => Navigate("inventory"), false));
        else if (PageIncluded("clients"))
            headerActions.Add(ActionButton("Patient directory", (_, _) => Navigate("clients"), false));
        headerActions.Add(ActionButton("＋ Start consultation", (_, _) => OpenConsultationDialog()));

        var root = VerticalPage();
        root.Children.Add(PageHeader(
            "Clinical workbench",
            hasInventory
                ? $"Assigned patient visits, active consultations, continuity follow-ups, and clinical supplies for {_session.TenantName}."
                : $"Assigned patient visits, active consultations, medical records, and continuity follow-ups for {_session.TenantName}.",
            headerActions.ToArray()));

        root.Children.Add(ClickableMetrics(
            ClickableMetricCard("calendar", assigned.Count(x => x.Date.Date == today).ToString(), "Assigned today",
                $"{assigned.Count(x => x.Date.Date == today && x.Status == "Checked in")} checked in", Brush("SageSoftBrush"),
                () => Navigate("appointments")),
            ClickableMetricCard("medical", consultations.Count(x => x.Status != "Completed").ToString(), "Open consultations",
                $"{consultations.Length} total clinical records", new SolidColorBrush(Color.FromRgb(232, 242, 244)),
                () => Navigate("consultations")),
            ClickableMetricCard("records", undocumented.ToString(), "Visits needing notes",
                undocumented > 0 ? "Document today" : "All visits documented", Brush("GoldSoftBrush"),
                () => Navigate("medical-records")),
            hasInventory
                ? ClickableMetricCard("inventory", lowStock.ToString(), "Low-stock supplies",
                    lowStock > 0 ? "Reorder recommended" : "Stock levels healthy", new SolidColorBrush(Color.FromRgb(248, 233, 231)),
                    () => Navigate("inventory"))
                : ClickableMetricCard("clients", Data.Clients.Count.ToString(), "Patients in directory",
                    $"{consultations.Count(x => x.Status == "Completed")} signed charts", new SolidColorBrush(Color.FromRgb(248, 233, 231)),
                    () => Navigate("clients"))));

        var grid = TwoColumnGrid(1.3, 0.95);
        var left = new StackPanel();

        var visitPanel = new StackPanel();
        visitPanel.Children.Add(SectionHeading("Assigned patient visits", "Checked-in and upcoming visits routed to your clinical account"));
        var orderedVisits = assigned
            .OrderBy(x => x.Status == "Checked in" ? 0 : 1)
            .ThenBy(x => x.Date)
            .ThenBy(x => x.Time)
            .Take(6)
            .ToArray();
        foreach (var visit in orderedVisits)
            visitPanel.Children.Add(InfoRow(visit.Visit, visit.ClientPatient, visit.Service, visit.Status));
        if (orderedVisits.Length == 0)
            visitPanel.Children.Add(EmptyState("calendar", "No assigned visits", "No appointments are currently assigned to your clinical account."));
        var openVisits = ActionButton("Open assigned visits", (_, _) => Navigate("appointments"), false);
        openVisits.Margin = new Thickness(0, 14, 0, 0);
        visitPanel.Children.Add(openVisits);
        var visitBorder = Panel(visitPanel);
        visitBorder.Margin = new Thickness(0, 0, 0, 16);
        left.Children.Add(visitBorder);

        var openConsultPanel = new StackPanel();
        openConsultPanel.Children.Add(SectionHeading("Consultations in progress", "Draft and active clinical charts waiting to be completed"));
        var openConsults = consultations.Where(x => x.Status != "Completed").OrderByDescending(x => x.Date).Take(4).ToArray();
        foreach (var c in openConsults)
            openConsultPanel.Children.Add(InfoRow(c.Date.ToString("MMM d"), c.PatientVisit, c.Summary, c.Status));
        if (openConsults.Length == 0)
            openConsultPanel.Children.Add(EmptyState("check", "All charts signed", "No draft or in-progress consultations are pending."));
        var openConsultBtn = ActionButton("Open consultations", (_, _) => Navigate("consultations"), false);
        openConsultBtn.Margin = new Thickness(0, 14, 0, 0);
        openConsultPanel.Children.Add(openConsultBtn);
        left.Children.Add(Panel(openConsultPanel));
        grid.Children.Add(left);

        var right = new StackPanel();
        var followUpPanel = new StackPanel();
        followUpPanel.Children.Add(SectionHeading("Clinical follow-up plans", "Patients with ongoing care instructions or rechecks"));
        var activeFollowUps = consultations.Where(x => !string.IsNullOrWhiteSpace(x.FollowUpPlan) && x.Status != "Completed").Take(4).ToArray();
        foreach (var c in activeFollowUps)
            followUpPanel.Children.Add(InfoRow("Recheck", c.PatientVisit, c.FollowUpPlan, c.Status));
        if (activeFollowUps.Length == 0)
            followUpPanel.Children.Add(EmptyState("check", "No open follow-ups", "No pending clinical follow-up plans."));
        var followUpBorder = Panel(followUpPanel);
        followUpBorder.Margin = new Thickness(0, 0, 0, 16);
        right.Children.Add(followUpBorder);

        if (hasInventory)
        {
            var stockPanel = new StackPanel();
            stockPanel.Children.Add(SectionHeading("Low-stock clinical supplies", "Vaccines and treatment items at or below reorder level"));
            var lowItems = Data.Inventory.Where(x => x.Quantity <= x.ReorderLevel).OrderBy(x => x.Quantity).Take(5).ToArray();
            foreach (var item in lowItems)
                stockPanel.Children.Add(InfoRow($"{item.Quantity} {item.Unit}", item.ItemName, $"{item.Category} · Reorder level {item.ReorderLevel}", "Reorder"));
            if (lowItems.Length == 0)
                stockPanel.Children.Add(EmptyState("check", "Supplies stocked", "All tracked medications and vaccines are above reorder levels."));
            var openStockBtn = ActionButton("Open stocks management", (_, _) => Navigate("inventory"), false);
            openStockBtn.Margin = new Thickness(0, 14, 0, 0);
            stockPanel.Children.Add(openStockBtn);
            right.Children.Add(Panel(stockPanel));
        }
        else
        {
            var recordsPanel = new StackPanel();
            recordsPanel.Children.Add(SectionHeading("Recent medical records & care plans", "Signed patient charts with prescriptions, vaccinations, and owner care notes"));
            var recentCharts = consultations.OrderByDescending(x => x.Date).Take(4).ToArray();
            foreach (var chart in recentCharts)
            {
                var detail = !string.IsNullOrWhiteSpace(chart.Vaccinations)
                    ? $"Vaccination: {chart.Vaccinations}"
                    : !string.IsNullOrWhiteSpace(chart.Prescriptions)
                        ? $"Rx: {chart.Prescriptions}"
                        : chart.Summary;
                recordsPanel.Children.Add(InfoRow(chart.Date.ToString("MMM d"), chart.PatientVisit, detail, chart.Status));
            }
            if (recentCharts.Length == 0)
                recordsPanel.Children.Add(EmptyState("records", "No medical records yet", "Start a consultation from an assigned visit to document patient care."));
            var openRecordsBtn = ActionButton("Open medical records", (_, _) => Navigate("medical-records"), false);
            openRecordsBtn.Margin = new Thickness(0, 14, 0, 0);
            recordsPanel.Children.Add(openRecordsBtn);
            right.Children.Add(Panel(recordsPanel));
        }

        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        root.Children.Add(grid);
        return root;
    }

    // =========================================================================
    // ADMIN — Branch Administration, Staff, Approvals, BI & Data Protection
    // =========================================================================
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
            govButtons.Children.Add(ActionButton("Open 6-graph BI", (_, _) => Navigate("reports"), false));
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
                : "Includes full cloud backup, promotions, satisfaction, and 6-graph BI",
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
    // SUPER ADMIN — Platform, Organizations & Subscriptions Only (No Charts)
    // =========================================================================
    private UIElement BuildSuperAdminDashboard()
    {
        var tenants = _master.GetTenants();
        var admins = _master.GetStaff(role: UserRole.Admin);
        var masterAudits = _master.GetAuditLogs(limit: 250);
        var root = VerticalPage();
        root.Children.Add(PageHeader(
            "Platform administration",
            "Organization isolation, subscription tiers, and branch administrator assignments.",
            BuildDateBadge(),
            ActionButton("Manage subscriptions", (_, _) => Navigate("subscriptions"), false),
            ActionButton("＋ Assign branch admin", (_, _) => OpenBranchAdminDialog())));

        root.Children.Add(ClickableMetrics(
            ClickableMetricCard("organization", tenants.Count.ToString(), "Organizations",
                $"{tenants.Count(x => x.IsActive)} active tenant databases", Brush("SageSoftBrush"),
                () => Navigate("organizations")),
            ClickableMetricCard("staff", admins.Count.ToString(), "Branch administrators",
                $"{admins.Count(x => x.IsActive)} active accounts", new SolidColorBrush(Color.FromRgb(232, 242, 244)),
                () => Navigate("branch-admins")),
            ClickableMetricCard("reports", tenants.Select(x => x.SubscriptionPlanCode).Distinct().Count().ToString(), "Active plan tiers",
                "Subscription configurations", Brush("GoldSoftBrush"),
                () => Navigate("subscriptions")),
            ClickableMetricCard("audit", masterAudits.Count.ToString(), "Master audit events",
                "Platform access governance", Brush("SageSoftBrush"),
                () => Navigate("audit"))));

        var grid = TwoColumnGrid(1.3, 0.9);
        var orgPanel = new StackPanel();
        orgPanel.Children.Add(SectionHeading("Organization directory", "Each organization runs in its own isolated SQL Server database"));
        foreach (var tenant in tenants)
        {
            var count = admins.Count(x => x.TenantId == tenant.Id);
            orgPanel.Children.Add(InfoRow(tenant.Code, $"{tenant.Name} ({tenant.SubscriptionPlanName})", tenant.DatabasePath, count == 0 ? "No admin" : $"{count} admin{(count == 1 ? "" : "s")}"));
        }
        var orgBtn = ActionButton("Manage organizations", (_, _) => Navigate("organizations"), false);
        orgBtn.Margin = new Thickness(0, 14, 0, 0);
        orgPanel.Children.Add(orgBtn);
        grid.Children.Add(Panel(orgPanel));

        var right = new StackPanel();
        var plansPanel = new StackPanel();
        plansPanel.Children.Add(SectionHeading("Subscription distribution", "Organizations grouped by assigned plan"));
        foreach (var group in tenants.GroupBy(x => x.SubscriptionPlanName).OrderByDescending(x => x.Count()))
            plansPanel.Children.Add(InfoRow(group.Count().ToString(), group.Key, string.Join(", ", group.Select(x => x.Code)), "Plan"));
        var plansBorder = Panel(plansPanel);
        plansBorder.Margin = new Thickness(0, 0, 0, 16);
        right.Children.Add(plansBorder);

        var masterAuditPanel = new StackPanel();
        masterAuditPanel.Children.Add(SectionHeading("Recent platform audit events", "Latest tenant, plan, and admin account activity"));
        foreach (var log in masterAudits.Take(4))
            masterAuditPanel.Children.Add(InfoRow(log.Action, $"{log.EntityType} · {log.EntityId}", $"{log.ActorUsername} · {log.Details}", log.Occurred));
        if (masterAudits.Count == 0)
            masterAuditPanel.Children.Add(EmptyState("audit", "No platform events yet", "Master governance changes will appear here."));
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
            $"Retention distribution across {total} registered client{(total == 1 ? "" : "s")}",
            points);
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
            $"Based on {activeAppointments.Length} non-cancelled client appointment{(activeAppointments.Length == 1 ? "" : "s")}",
            points,
            showPercent: false);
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
                    "Send automated emails or copy handoffs", dueReminders,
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
        if (onClick is null) return card;

        card.Cursor = Cursors.Hand;
        card.ToolTip = $"Open {label}";
        card.MouseEnter += (_, _) => card.BorderBrush = Brush("GoldBrush");
        card.MouseLeave += (_, _) => card.BorderBrush = Brush("LineBrush");
        card.MouseLeftButtonUp += (_, _) => onClick();
        return card;
    }

    private static Border BuildDashboardColumnChartPanel(string title, string subtitle, IReadOnlyList<DashboardChartPoint> points)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading(title, subtitle));

        if (points.Count == 0 || points.All(x => x.Value == 0))
        {
            panel.Children.Add(EmptyState("clients", "No client data yet", "Add client profiles to populate this chart automatically."));
            return Panel(panel);
        }

        var max = Math.Max(1, points.Max(x => x.Value));
        var chartGrid = new UniformGrid { Columns = points.Count, Height = 175, Margin = new Thickness(0, 6, 0, 0) };
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var col = new Grid { Margin = new Thickness(6, 0, 6, 0) };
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
            barStack.Children.Add(new Border
            {
                Height = Math.Max(6, point.Value / (double)max * 112),
                MaxWidth = 54,
                Background = i == 0 ? Brush("ForestBrush") : i == 1 ? Brush("GoldBrush") : Brush("SageBrush"),
                CornerRadius = new CornerRadius(6, 6, 2, 2),
                ToolTip = $"{point.Label}: {point.Detail}"
            });
            col.Children.Add(barStack);

            var label = new TextBlock
            {
                Text = point.Label,
                FontSize = 9,
                Foreground = Brush("MutedBrush"),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                ToolTip = point.Detail
            };
            Grid.SetRow(label, 1);
            col.Children.Add(label);
            chartGrid.Children.Add(col);
        }
        panel.Children.Add(chartGrid);
        return Panel(panel);
    }

    private static Border BuildDashboardHorizontalBarPanel(string title, string subtitle, IReadOnlyList<DashboardChartPoint> points, bool showPercent)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading(title, subtitle));

        if (points.Count == 0)
        {
            panel.Children.Add(EmptyState("clients", "No records yet", "Data will appear here automatically as client records are added."));
            return Panel(panel);
        }

        var max = showPercent ? 100 : Math.Max(1, points.Max(x => x.Value));
        foreach (var point in points)
        {
            var row = new StackPanel { Margin = new Thickness(0, 4, 0, 9), ToolTip = point.Detail };
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Text(point.Label, 9.5, Brush("InkBrush"), FontWeights.Medium));
            var rightText = Text(showPercent ? $"{point.Value}%" : point.Value.ToString(), 9.5, Brush("ForestDarkBrush"), FontWeights.SemiBold);
            Grid.SetColumn(rightText, 1);
            header.Children.Add(rightText);
            row.Children.Add(header);

            var clamped = Math.Clamp(point.Value, 0, max);
            var bar = new Grid { Height = 8, Margin = new Thickness(0, 5, 0, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, clamped), GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, max - clamped), GridUnitType.Star) });
            bar.Children.Add(new Border
            {
                Background = showPercent && clamped >= 80 ? Brush("GoldBrush") : Brush("SageBrush"),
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
            panel.Children.Add(row);
        }
        return Panel(panel);
    }
}
