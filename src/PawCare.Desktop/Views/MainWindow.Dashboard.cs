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
        if (PageIncluded("billing")) headerActions.Add(ActionButton("＋ New bill", (_, _) => OpenBillingDialog(), false));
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
        if (PageIncluded("appointments")) headerActions.Add(ActionButton("＋ Book appointment", (_, _) => OpenAppointmentDialog(), false));
        if (hasSatisfaction) headerActions.Add(ActionButton("Client satisfaction", (_, _) => Navigate("satisfaction"), false));
        if (PageIncluded("feedback")) headerActions.Add(ActionButton("Review escalations", (_, _) => Navigate("feedback"), false));
        if (PageIncluded("reports")) headerActions.Add(ActionButton("Business intelligence", (_, _) => Navigate("reports")));

        root.Children.Add(PageHeader(
            hasPromotions ? "Operations & promotional oversight" : "Operations overview",
            hasPromotions
                ? "Client retention, satisfaction risk, inquiry follow-through, and campaign performance linked to your BI graphs & reports."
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
            "Claim conversion rate (%) across delivered offers · goal: 10% or higher · click any offer to inspect",
            delivered,
            showPercent: true,
            onSelect: point => ShowBiDrillDownDialog("Campaign conversion", point.Label));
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

        var openBi = ActionButton("Open BI graphs & reports", (_, _) => Navigate("reports"), false);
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
        var expiredStock = hasInventory ? Data.Inventory.Count(x => x.IsExpired) : 0;
        var expiringSoonStock = hasInventory ? Data.Inventory.Count(x => x.IsExpiringSoon) : 0;
        var lowStock = hasInventory ? Data.Inventory.Count(x => x.Quantity <= x.ReorderLevel) : 0;
        var supplyAlerts = hasInventory
            ? Data.Inventory
                .Where(x => x.IsExpired || x.IsExpiringSoon || x.Quantity <= x.ReorderLevel)
                .OrderBy(x => x.IsExpired ? 0 : x.IsExpiringSoon ? 1 : 2)
                .ThenBy(x => x.ExpiryDate ?? DateTime.MaxValue)
                .ThenBy(x => x.Quantity)
                .ToArray()
            : [];
        var supplyAlertSummary = expiredStock > 0
            ? $"{expiredStock} expired · {lowStock} low stock"
            : expiringSoonStock > 0
                ? $"{expiringSoonStock} expiring soon · {lowStock} low"
                : lowStock > 0
                    ? "Reorder recommended"
                    : "Stock & expiry healthy";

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
                ? ClickableMetricCard("inventory", supplyAlerts.Length.ToString(), "Supply & expiry alerts",
                    supplyAlertSummary, new SolidColorBrush(Color.FromRgb(248, 233, 231)),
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
            stockPanel.Children.Add(SectionHeading("Clinical supply & expiry alerts", "Expired batches, items expiring within 30 days, and low-stock supplies"));
            foreach (var item in supplyAlerts.Take(5))
            {
                var expiryDetail = item.ExpiryDate.HasValue ? $" · Exp {item.ExpiryDisplay}" : string.Empty;
                stockPanel.Children.Add(InfoRow($"{item.Quantity} {item.Unit}", item.ItemName,
                    $"{item.Category}{expiryDetail} · Reorder level {item.ReorderLevel}", item.StockStatus));
            }
            if (supplyAlerts.Length == 0)
                stockPanel.Children.Add(EmptyState("check", "Supplies stocked & fresh", "All tracked medications and vaccines are above reorder levels and not expiring soon."));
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
}
