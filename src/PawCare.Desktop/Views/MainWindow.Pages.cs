using System.Collections;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private UIElement BuildClientsPage()
    {
        var root = VerticalPage();
        var table = Table(Data.Clients,
            Column("CLIENT", nameof(ClientRecord.ClientName), 170), Column("PATIENT", nameof(ClientRecord.Patient), 160),
            Column("PHONE", nameof(ClientRecord.Phone), 130), Column("EMAIL", nameof(ClientRecord.Email), 200),
            Column("LOCATION", nameof(ClientRecord.Address), 140), Column("CONSENT", nameof(ClientRecord.ConsentLabel), 100));
        void OpenSelected()
        {
            if (table.SelectedItem is not ClientRecord record) { ShowSelectionRequired("client profile"); return; }
            if (_session.Role is UserRole.Receptionist or UserRole.Admin) OpenClientDialog(record);
            else OpenClientRecordModal(record);
        }
        table.MouseDoubleClick += (_, _) => OpenSelected();
        var actions = new List<UIElement> { ActionButton(_session.Role is UserRole.Receptionist or UserRole.Admin ? "Edit selected" : "View selected", (_, _) => OpenSelected(), false) };
        if (_session.Role == UserRole.Manager)
            actions.Add(ActionButton("Contact selected", (_, _) => OpenClientContactModal(table.SelectedItem as ClientRecord), false));
        if (_session.Role is UserRole.Receptionist or UserRole.Admin)
        {
            actions.Add(ActionButton("Archive selected", (_, _) => ArchiveSelected(Data.Clients, table.SelectedItem as ClientRecord, "clients", "client profile"), false));
            actions.Add(ActionButton("Add client", (_, _) => OpenClientDialog()));
        }
        var title = _session.Role == UserRole.Veterinarian ? "Patient directory" : _session.Role == UserRole.Manager ? "Client & patient directory" : "Client profiles";
        var subtitle = _session.Role == UserRole.Veterinarian
            ? "Review patient demographics, owner contacts, visit history, and recent clinical context."
            : _session.Role == UserRole.Manager
                ? "Find client contact information and patient context before operational follow-through."
                : "Keep owner contact details and patient information connected.";
        root.Children.Add(PageHeader(title, subtitle, actions.ToArray()));
        root.Children.Add(Metrics(
            MetricCard("clients", Data.Clients.Count.ToString(), "Client profiles", "Active CRM records", Brush("SageSoftBrush")),
            MetricCard("message", Data.Clients.Count(x => !string.IsNullOrWhiteSpace(x.Phone) && !string.IsNullOrWhiteSpace(x.Email)).ToString(), "Complete contacts", "Phone and email", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("message", Data.Clients.Count(x => !string.IsNullOrWhiteSpace(x.Email)).ToString(), "Email contacts", "Available for visit details", Brush("GoldSoftBrush")),
            MetricCard("calendar", Data.Clients.Count(x => x.LastVisit?.Date >= DateTime.Today.AddDays(-30)).ToString(), "Seen in 30 days", "Recent relationships", Brush("SageSoftBrush"))));
        var search = new TextBox { ToolTip = "Search client, patient, phone or email" };
        var view = ResetView(Data.Clients);
        search.TextChanged += (_, _) => { var term = search.Text.Trim(); view.Filter = item => item is ClientRecord c && (string.IsNullOrEmpty(term) || Contains(c.ClientName, term) || Contains(c.PetName, term) || Contains(c.Phone, term) || Contains(c.Email, term)); };
        root.Children.Add(Toolbar(search));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildAppointmentsPage()
    {
        var root = VerticalPage();
        var appointments = _session.Role == UserRole.Veterinarian
            ? Data.Appointments.Where(x => Same(x.Veterinarian, _session.Name)).ToArray()
            : Data.Appointments.ToArray();
        var table = Table(appointments,
            Column("DATE & TIME", nameof(AppointmentRecord.Visit), 145), Column("CLIENT & PATIENT", nameof(AppointmentRecord.ClientPatient), 180),
            Column("SERVICE", nameof(AppointmentRecord.Service), 190), Column("VETERINARIAN", nameof(AppointmentRecord.Veterinarian), 160),
            Column("STATUS", nameof(AppointmentRecord.Status), 100), Column("NOTES", nameof(AppointmentRecord.Notes), 240));
        table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is AppointmentRecord record) ReviewAppointment(record); };
        var actions = new List<UIElement> { ActionButton("Review selected", (_, _) => { if (table.SelectedItem is AppointmentRecord record) ReviewAppointment(record); else ShowSelectionRequired("appointment"); }, false) };
        if (_session.Role == UserRole.Receptionist)
        {
            actions.Add(ActionButton("Email reminder", (_, _) => OpenAppointmentEmail(table.SelectedItem as AppointmentRecord), false));
            actions.Add(ActionButton("＋ Book appointment", (_, _) => OpenAppointmentDialog()));
        }
        else if (_session.Role == UserRole.Admin)
            actions.Add(ActionButton("＋ Book appointment", (_, _) => OpenAppointmentDialog()));
        if (_session.Role is UserRole.Receptionist or UserRole.Admin)
        {
            actions.Add(ActionButton("Archive selected", (_, _) => ArchiveSelected(Data.Appointments, table.SelectedItem as AppointmentRecord, "appointments", "appointment"), false));
            actions.Add(ActionButton("Archived appointments", (_, _) => OpenArchivedAppointments(), false));
        }
        root.Children.Add(PageHeader(_session.Role == UserRole.Manager ? "Customer appointments" : "Appointments",
            _session.Role == UserRole.Manager ? "Monitor visit volume, service demand, and completion status." : "Book visits and keep every appointment detail accurate.", actions.ToArray()));
        if (_session.Role == UserRole.Receptionist)
        {
            root.Children.Add(Metrics(
                MetricCard("calendar", Data.Appointments.Count(x => x.Date.Date == DateTime.Today).ToString(), "Visits today", "Current schedule", Brush("SageSoftBrush")),
                MetricCard("check", Data.Appointments.Count(x => x.Date.Date == DateTime.Today && x.Status == "Checked in").ToString(), "Checked in", "Ready for care", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
                MetricCard("calendar", Data.Appointments.Count(x => x.Date.Date >= DateTime.Today && x.Status == "Confirmed").ToString(), "Confirmed", "Upcoming visits", Brush("GoldSoftBrush")),
                MetricCard("reminder", Data.Appointments.Count(x => x.Date.Date >= DateTime.Today && x.Status is "Scheduled" or "Pending").ToString(), "Need confirmation", "Follow-up queue", new SolidColorBrush(Color.FromRgb(248, 233, 231)))));
        }
        else if (_session.Role == UserRole.Veterinarian)
        {
            var appointmentIdsWithRecords = Data.Consultations.Where(x => Same(x.Veterinarian, _session.Name)).Select(x => x.AppointmentId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            root.Children.Add(Metrics(
                MetricCard("calendar", appointments.Count(x => x.Date.Date == DateTime.Today).ToString(), "Assigned today", "Clinical schedule", Brush("SageSoftBrush")),
                MetricCard("check", appointments.Count(x => x.Date.Date == DateTime.Today && x.Status == "Checked in").ToString(), "Checked in", "Ready for assessment", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
                MetricCard("records", appointments.Count(x => x.Date.Date <= DateTime.Today && !appointmentIdsWithRecords.Contains(x.Id)).ToString(), "Records to start", "Clinical documentation", Brush("GoldSoftBrush")),
                MetricCard("medical", appointments.Count(x => x.Status == "Completed").ToString(), "Completed visits", "Current schedule", new SolidColorBrush(Color.FromRgb(232, 242, 244)))));
        }
        var search = new TextBox { ToolTip = "Search client, patient, service or veterinarian" };
        var filter = ChoiceFilter(["All statuses", "Scheduled", "Confirmed", "Checked in", "Pending", "Completed", "Cancelled"]);
        var view = ResetView(appointments);
        void Apply() { var term = search.Text.Trim(); var status = filter.SelectedItem?.ToString(); view.Filter = item => item is AppointmentRecord a && (string.IsNullOrEmpty(term) || Contains(a.ClientName, term) || Contains(a.PetName, term) || Contains(a.Service, term) || Contains(a.Veterinarian, term)) && (status == "All statuses" || a.Status == status); }
        search.TextChanged += (_, _) => Apply(); filter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, filter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildInquiriesPage()
    {
        var root = VerticalPage();
        var open = Data.Inquiries.Count(x => x.Status is not "Resolved" and not "Closed");
        var due = Data.Inquiries.Count(x => x.FollowUpDate?.Date <= DateTime.Today && x.Status is not "Resolved" and not "Closed");
        var leads = Data.Inquiries.Count(x => x.Category == "New client");
        var resolvedPercent = Data.Inquiries.Count == 0 ? 0 : (Data.Inquiries.Count - open) * 100 / Data.Inquiries.Count;
        var table = Table(Data.Inquiries,
            Column("SUBJECT", nameof(InquiryRecord.Subject), 225), Column("CLIENT & CONTACT", nameof(InquiryRecord.ClientContact), 205),
            Column("SOURCE", nameof(InquiryRecord.Source), 145), Column("CATEGORY", nameof(InquiryRecord.Category), 125),
            Column("PRIORITY", nameof(InquiryRecord.Priority), 80), Column("FOLLOW-UP", nameof(InquiryRecord.FollowUp), 100),
            Column("STATUS", nameof(InquiryRecord.Status), 90), Column("OWNER", nameof(InquiryRecord.Owner), 110),
            Column("LAST CONTACT", nameof(InquiryRecord.LastContact), 155), Column("OUTCOME", nameof(InquiryRecord.LastContactOutcome), 180));
        void OpenSelected()
        {
            if (table.SelectedItem is not InquiryRecord record) { ShowSelectionRequired("inquiry"); return; }
            if (_session.Role == UserRole.Receptionist) OpenInquiryDialog(record);
            else OpenManagerInquiryModal(record);
        }
        table.MouseDoubleClick += (_, _) => OpenSelected();
        var actions = new List<UIElement> { ActionButton("Review selected", (_, _) => OpenSelected(), false) };
        if (_session.Role == UserRole.Manager)
            actions.Add(ActionButton("Contact client", (_, _) => OpenInquiryContactModal(table.SelectedItem as InquiryRecord), false));
        if (_session.Role == UserRole.Receptionist)
        {
            actions.Add(ActionButton("Log inquiry", (_, _) => OpenInquiryDialog()));
            actions.Add(ActionButton("Archive selected", (_, _) => ArchiveSelected(Data.Inquiries, table.SelectedItem as InquiryRecord, "inquiries", "inquiry"), false));
        }
        root.Children.Add(PageHeader(_session.Role == UserRole.Manager ? "Inquiry follow-ups" : "Client inquiries",
            _session.Role == UserRole.Manager
                ? "Review priority conversations, confirm ownership, and keep promised client responses on schedule."
                : "Capture every conversation as structured CRM data and make follow-through visible.", actions.ToArray()));
        root.Children.Add(Metrics(
            MetricCard("message", open.ToString(), "Open conversations", "Live workload", Brush("SageSoftBrush")),
            MetricCard("reminder", due.ToString(), "Follow-ups due", due > 0 ? "Includes overdue" : "All clear", Brush("GoldSoftBrush")),
            MetricCard("clients", leads.ToString(), "New client leads", "Captured inquiries", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("check", $"{resolvedPercent}%", "Resolution rate", "Current records", Brush("SageSoftBrush"))));
        var search = new TextBox { ToolTip = "Search inquiry, client, pet, contact or subject" };
        var filter = ChoiceFilter(["All statuses", "New", "Open", "Follow-up", "Resolved", "Closed"]);
        var view = ResetView(Data.Inquiries);
        void Apply() { var term = search.Text.Trim(); var status = filter.SelectedItem?.ToString(); view.Filter = item => item is InquiryRecord q && (string.IsNullOrEmpty(term) || Contains(q.Subject, term) || Contains(q.ClientName, term) || Contains(q.PetName, term) || Contains(q.Contact, term) || Contains(q.Category, term)) && (status == "All statuses" || q.Status == status); }
        search.TextChanged += (_, _) => Apply(); filter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, filter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildFeedbackIntakePage()
    {
        var root = VerticalPage();
        var openComplaints = Data.Feedback.Count(x => x.CaseType == "Complaint" && x.Status is not "Reviewed" and not "Closed");
        var urgent = Data.Feedback.Count(x => x.Priority == "Urgent" && x.Status != "Closed");
        var dueToday = Data.Feedback.Count(x => x.FollowUpDate?.Date <= DateTime.Today && x.Status != "Closed");
        var average = Data.Feedback.Count == 0 ? 0 : Data.Feedback.Average(x => x.Rating);
        var table = Table(Data.Feedback,
            Column("CASE", nameof(FeedbackRecord.CaseType), 90), Column("CLIENT & CONTACT", nameof(FeedbackRecord.ClientContact), 205),
            Column("PATIENT", nameof(FeedbackRecord.PetName), 90), Column("SOURCE", nameof(FeedbackRecord.Channel), 90),
            Column("CATEGORY", nameof(FeedbackRecord.Category), 110), Column("PRIORITY", nameof(FeedbackRecord.Priority), 80),
            Column("RATING", nameof(FeedbackRecord.Stars), 105), Column("FOLLOW-UP", nameof(FeedbackRecord.FollowUp), 100),
            Column("STATUS", nameof(FeedbackRecord.Status), 90), Column("OWNER", nameof(FeedbackRecord.Owner), 110),
            Column("CLIENT NARRATIVE", nameof(FeedbackRecord.Comment), 330));
        table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is FeedbackRecord record) OpenFeedbackDialog(record); };
        root.Children.Add(PageHeader("Complaints & feedback intake", "Collect the complete client experience record and route cases for accountable follow-up.",
            ActionButton("Open selected", (_, _) => { if (table.SelectedItem is FeedbackRecord record) OpenFeedbackDialog(record); else ShowSelectionRequired("client case"); }, false),
            ActionButton("Email client", (_, _) => OpenFeedbackEmail(table.SelectedItem as FeedbackRecord), false),
            ActionButton("Archive selected", (_, _) => ArchiveSelected(Data.Feedback, table.SelectedItem as FeedbackRecord, "feedback-intake", "client case"), false),
            ActionButton("＋ Record case", (_, _) => OpenFeedbackDialog())));
        root.Children.Add(Metrics(
            MetricCard("feedback", openComplaints.ToString(), "Open complaints", "Requires follow-through", new SolidColorBrush(Color.FromRgb(248, 233, 231))),
            MetricCard("feedback", urgent.ToString(), "Urgent cases", urgent > 0 ? "Escalate today" : "All clear", Brush("GoldSoftBrush")),
            MetricCard("reminder", dueToday.ToString(), "Follow-ups due", "Includes overdue", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("heart", $"{average:0.0}/5", "Average rating", "All collected cases", Brush("SageSoftBrush"))));
        var search = new TextBox { ToolTip = "Search case, client, contact, category or narrative" };
        var filter = ChoiceFilter(["All cases", "Complaint", "Feedback", "Compliment"]);
        var view = ResetView(Data.Feedback);
        void Apply()
        {
            var term = search.Text.Trim();
            var type = filter.SelectedItem?.ToString();
            view.Filter = item => item is FeedbackRecord f
                && (string.IsNullOrEmpty(term) || Contains(f.ClientName, term) || Contains(f.Contact, term) || Contains(f.PetName, term) || Contains(f.Category, term) || Contains(f.Comment, term) || Contains(f.Owner, term))
                && (type == "All cases" || f.CaseType == type);
        }
        search.TextChanged += (_, _) => Apply(); filter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, filter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildSatisfactionPage()
    {
        var root = VerticalPage();
        var average = Data.Feedback.Count == 0 ? 0 : Data.Feedback.Average(x => x.Rating);
        var positive = Data.Feedback.Count(x => x.Rating >= 4);
        var needsAttention = Data.Feedback.Count(x => x.Rating <= 3 && x.Status is not "Reviewed" and not "Closed");
        var followUps = Data.Feedback.Count(x => x.ConsentToFollowUp && x.Status is not "Reviewed" and not "Closed");
        root.Children.Add(PageHeader("Client satisfaction", "Understand experience patterns, then move directly to the cases that need follow-through.",
            ActionButton("Review feedback queue", (_, _) => Navigate("feedback"))));
        root.Children.Add(BuildSatisfactionSummary(average, positive, needsAttention));
        root.Children.Add(Metrics(
            MetricCard("heart", $"{average:0.0}/5", "Average rating", "Collected responses", Brush("GoldSoftBrush")),
            MetricCard("message", Data.Feedback.Count.ToString(), "Responses collected", "Stored cases", Brush("SageSoftBrush")),
            MetricCard("feedback", needsAttention.ToString(), "Cases needing attention", needsAttention > 0 ? "Manager review" : "Queue is clear", new SolidColorBrush(Color.FromRgb(248, 233, 231))),
            MetricCard("reminder", followUps.ToString(), "Consented follow-ups", "Open client commitments", new SolidColorBrush(Color.FromRgb(232, 242, 244)))));

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });
        columns.Children.Add(BuildRatingDistributionPanel());
        var actionPanel = BuildSatisfactionActionPanel();
        Grid.SetColumn(actionPanel, 2);
        columns.Children.Add(actionPanel);
        root.Children.Add(columns);
        root.Children.Add(BuildExperienceThemesPanel());
        return root;
    }

    private UIElement BuildFeedbackPage()
    {
        var root = VerticalPage();
        var urgent = Data.Feedback.Count(x => x.Priority == "Urgent" && x.Status != "Closed");
        var due = Data.Feedback.Count(x => x.FollowUpDate?.Date <= DateTime.Today && x.Status is not "Reviewed" and not "Closed");
        var unassigned = Data.Feedback.Count(x => x.Status is "Open" or "Escalated" && string.IsNullOrWhiteSpace(x.Owner));
        var contacted = Data.Feedback.Count(x => x.LastContactUtc is not null);
        var table = Table(Data.Feedback,
            Column("DATE", nameof(FeedbackRecord.Date), 105), Column("CASE", nameof(FeedbackRecord.CaseType), 90),
            Column("CLIENT & PATIENT", nameof(FeedbackRecord.ClientPatient), 185), Column("RATING", nameof(FeedbackRecord.Stars), 105),
            Column("CATEGORY", nameof(FeedbackRecord.Category), 110), Column("PRIORITY", nameof(FeedbackRecord.Priority), 80),
            Column("NARRATIVE", nameof(FeedbackRecord.Comment), 330), Column("STATUS", nameof(FeedbackRecord.Status), 90),
            Column("ESCALATION", nameof(FeedbackRecord.Escalation), 115), Column("OWNER", nameof(FeedbackRecord.Owner), 110),
            Column("LAST CONTACT", nameof(FeedbackRecord.LastContact), 155), Column("OUTCOME", nameof(FeedbackRecord.LastContactOutcome), 180));
        table.MouseDoubleClick += (_, _) => { if (table.SelectedItem is FeedbackRecord record) OpenFeedbackDialog(record); };
        root.Children.Add(PageHeader("Feedback & escalations", "Review client concerns, assign follow-through, and close the loop.",
            ActionButton("Review selected", (_, _) => { if (table.SelectedItem is FeedbackRecord record) OpenFeedbackDialog(record); else ShowSelectionRequired("client case"); }, false),
            ActionButton("Contact client", (_, _) => OpenFeedbackContactModal(table.SelectedItem as FeedbackRecord), false),
            ActionButton("Archive selected", (_, _) => ArchiveSelected(Data.Feedback, table.SelectedItem as FeedbackRecord, "feedback", "client case"), false),
            ActionButton("＋ Record feedback", (_, _) => OpenFeedbackDialog())));
        root.Children.Add(Metrics(
            MetricCard("feedback", urgent.ToString(), "Urgent escalations", urgent > 0 ? "Act today" : "Queue is clear", new SolidColorBrush(Color.FromRgb(248, 233, 231))),
            MetricCard("reminder", due.ToString(), "Follow-ups due", "Today or overdue", Brush("GoldSoftBrush")),
            MetricCard("staff", unassigned.ToString(), "Unassigned cases", unassigned > 0 ? "Assign an owner" : "Ownership complete", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("message", contacted.ToString(), "Cases contacted", "Recorded client touchpoints", Brush("SageSoftBrush"))));
        var search = new TextBox { ToolTip = "Search client, patient, category, owner or comment" };
        var filter = ChoiceFilter(["All statuses", "Open", "Escalated", "Reviewed", "Closed"]);
        var priorityFilter = ChoiceFilter(["All priorities", "Urgent", "High", "Medium", "Low"]);
        var view = ResetView(Data.Feedback);
        void Apply()
        {
            var term = search.Text.Trim();
            var status = filter.SelectedItem?.ToString();
            var priority = priorityFilter.SelectedItem?.ToString();
            view.Filter = item => item is FeedbackRecord f
                && (string.IsNullOrEmpty(term) || Contains(f.CaseType, term) || Contains(f.ClientName, term) || Contains(f.PetName, term) || Contains(f.Category, term) || Contains(f.Priority, term) || Contains(f.Comment, term) || Contains(f.Owner, term))
                && (status == "All statuses" || f.Status == status)
                && (priority == "All priorities" || f.Priority == priority);
        }
        search.TextChanged += (_, _) => Apply(); filter.SelectionChanged += (_, _) => Apply(); priorityFilter.SelectionChanged += (_, _) => Apply();
        root.Children.Add(Toolbar(search, filter, priorityFilter));
        root.Children.Add(Panel(table, new Thickness(0)));
        return root;
    }

    private UIElement BuildReportsPage()
    {
        return BuildBusinessIntelligenceReportsPage();
    }

    private Border BuildTodayAppointmentsPanel()
    {
        var panel = new StackPanel();
        var todaysAppointments = Data.Appointments.Where(x => x.Date.Date == DateTime.Today).OrderBy(x => x.Time).ToArray();
        panel.Children.Add(SectionHeading("Today’s schedule", $"{todaysAppointments.Length} {(todaysAppointments.Length == 1 ? "visit" : "visits")} · double-click a row in Appointments to review details"));
        foreach (var item in todaysAppointments.Take(5))
            panel.Children.Add(InfoRow(item.Visit.Split('·').Last().Trim(), item.ClientPatient, $"{item.Service} · {item.Veterinarian}", item.Status));
        if (todaysAppointments.Length == 0)
            panel.Children.Add(EmptyState("calendar", "No visits scheduled today", "Use Book appointment to add the next client visit."));
        var openSchedule = ActionButton(todaysAppointments.Length > 5 ? $"View all {todaysAppointments.Length} appointments" : "Open appointment schedule", (_, _) => Navigate("appointments"), false);
        openSchedule.Margin = new Thickness(0, 14, 0, 0);
        panel.Children.Add(openSchedule);
        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    private static Button ActionQueueButton(string iconKey, string title, string subtitle, int count, RoutedEventHandler click, bool attention = false)
    {
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(9),
            Background = attention ? Brush("GoldSoftBrush") : Brush("SagePaleBrush"),
            Child = CreateIcon(iconKey, Brush("ForestBrush"), 16)
        };
        content.Children.Add(icon);

        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        copy.Children.Add(Text(title, 10.5, Brush("InkBrush"), FontWeights.SemiBold));
        copy.Children.Add(Text(subtitle, 8.5, Brush("MutedBrush")));
        Grid.SetColumn(copy, 1);
        content.Children.Add(copy);

        var badge = new Border
        {
            MinWidth = 30,
            Background = attention ? Brush("GoldBrush") : Brush("SageSoftBrush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 4, 8, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Text(count.ToString(), 9, Brush("ForestDarkBrush"), FontWeights.SemiBold)
        };
        ((TextBlock)badge.Child).HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(badge, 2);
        content.Children.Add(badge);

        var button = new Button
        {
            Content = content,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4, 9, 4, 9),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = System.Windows.Input.Cursors.Hand,
            FocusVisualStyle = (Style)Application.Current.FindResource("PawFocusVisual"),
            Template = RoundedButtonTemplate(10)
        };
        button.MouseEnter += (_, _) => button.Background = Brush("SagePaleBrush");
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        button.Click += click;
        return button;
    }

    private Border BuildActivityPanel()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading("Recent activity", "Latest updates across the clinic"));
        foreach (var item in Data.Activities.Take(5)) panel.Children.Add(InfoRow(item.Time, item.Title, item.Detail, "Updated"));
        var border = Panel(panel); border.Margin = new Thickness(0, 0, 0, 16); return border;
    }

    private Border BuildExperienceThemesPanel() => PercentReportPanel("Experience by category", "Average rating from each collected feedback theme", Data.Feedback
        .GroupBy(x => x.Category)
        .OrderBy(x => x.Key)
        .Select(x => (x.Key, (int)Math.Round(x.Average(item => item.Rating) / 5d * 100)))
        .ToArray());

    private Border BuildSatisfactionSummary(double average, int positive, int needsAttention)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var score = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        score.Children.Add(new TextBlock { Text = $"{average:0.0}", FontFamily = DisplayFont, FontSize = 38, FontWeight = FontWeights.SemiBold, Foreground = Brush("GoldBrush") });
        score.Children.Add(Text("Average rating out of 5", 10, Brushes.White, FontWeights.SemiBold));
        score.Children.Add(Text($"Based on {Data.Feedback.Count} collected response{(Data.Feedback.Count == 1 ? "" : "s")}", 9, new SolidColorBrush(Color.FromRgb(199, 210, 203))));
        grid.Children.Add(score);

        var divider = new Border { Width = 1, Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), Margin = new Thickness(22, 0, 22, 0) };
        Grid.SetColumn(divider, 1);
        grid.Children.Add(divider);

        var strongest = Data.Feedback.GroupBy(x => x.Category).OrderByDescending(x => x.Average(item => item.Rating)).FirstOrDefault();
        var weakest = Data.Feedback.GroupBy(x => x.Category).OrderBy(x => x.Average(item => item.Rating)).FirstOrDefault();
        var brief = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        brief.Children.Add(Text($"{positive} of {Data.Feedback.Count} responses are rated 4–5 stars", 14, Brushes.White, FontWeights.SemiBold));
        brief.Children.Add(Text(strongest is null ? "Collect more feedback to identify strengths." : $"Strongest signal: {strongest.Key} ({strongest.Average(x => x.Rating):0.0}/5)", 10, new SolidColorBrush(Color.FromRgb(199, 210, 203))));
        brief.Children.Add(Text(weakest is null ? "No improvement theme available yet." : $"Improvement opportunity: {weakest.Key} ({weakest.Average(x => x.Rating):0.0}/5)", 10, new SolidColorBrush(Color.FromRgb(199, 210, 203))));
        var attention = Text(needsAttention > 0 ? $"{needsAttention} case{(needsAttention == 1 ? "" : "s")} still need manager follow-through." : "No low-rating cases are waiting for review.", 10, needsAttention > 0 ? Brush("GoldBrush") : Brushes.White, FontWeights.SemiBold);
        attention.Margin = new Thickness(0, 8, 0, 0);
        brief.Children.Add(attention);
        Grid.SetColumn(brief, 2);
        grid.Children.Add(brief);

        return new Border { Background = Brush("ForestBrush"), CornerRadius = new CornerRadius(16), Padding = new Thickness(24, 21, 24, 21), Margin = new Thickness(0, 0, 0, 18), Child = grid };
    }

    private Border BuildRatingDistributionPanel()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading("Rating distribution", "Every response in the current dataset"));
        for (var rating = 5; rating >= 1; rating--)
        {
            var count = Data.Feedback.Count(x => x.Rating == rating);
            panel.Children.Add(ProgressRow($"{rating} star{(rating == 1 ? "" : "s")}", count, Math.Max(1, Data.Feedback.Count), rating >= 4));
        }
        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    private Border BuildSatisfactionActionPanel()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading("Needs manager attention", "Low ratings and open experience cases"));
        var cases = Data.Feedback
            .Where(x => x.Rating <= 3 || x.Status is "Open" or "Escalated")
            .OrderBy(x => x.Rating)
            .ThenByDescending(x => x.Priority == "Urgent")
            .Take(5)
            .ToArray();
        foreach (var item in cases)
            panel.Children.Add(InfoRow($"{item.Rating}/5", $"{item.ClientName} · {item.PetName}", $"{item.Category} · {item.Comment}", item.Status));
        if (cases.Length == 0)
            panel.Children.Add(Text("No low-rating or open cases are waiting for review.", 10, Brush("MutedBrush")));
        var button = ActionButton("Open feedback & escalations", (_, _) => Navigate("feedback"), false);
        button.Margin = new Thickness(0, 14, 0, 0);
        panel.Children.Add(button);
        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    private static StackPanel VerticalPage() => new();

    private static ComboBox ChoiceFilter(IEnumerable<string> values)
    {
        var combo = new ComboBox { ItemsSource = values, SelectedIndex = 0 };
        return combo;
    }

    private static ICollectionView ResetView(IEnumerable source)
    {
        var view = CollectionViewSource.GetDefaultView(source);
        view.Filter = null;
        return view;
    }

    private static StackPanel SectionHeading(string title, string subtitle)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(new TextBlock { Text = title, FontFamily = DisplayFont, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush") });
        var description = Text(subtitle, 9, Brush("MutedBrush"));
        description.Margin = new Thickness(0, 3, 0, 0);
        panel.Children.Add(description);
        return panel;
    }

    private static Border InfoRow(string lead, string title, string detail, string status)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var leadText = Text(lead, 10, Brush("ForestBrush"), FontWeights.SemiBold); leadText.VerticalAlignment = VerticalAlignment.Center; grid.Children.Add(leadText);
        var copy = new StackPanel(); copy.Children.Add(Text(title, 11, Brush("InkBrush"), FontWeights.SemiBold)); copy.Children.Add(Text(detail, 9, Brush("MutedBrush"))); Grid.SetColumn(copy, 1); grid.Children.Add(copy);
        var statusText = new Border { Background = Brush("SagePaleBrush"), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 4, 8, 4), Child = Text(status, 8, Brush("ForestBrush"), FontWeights.SemiBold), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(statusText, 2); grid.Children.Add(statusText);
        return new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(237, 240, 237)), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(2, 11, 2, 11), Child = grid };
    }

    private static Border EmptyState(string iconKey, string title, string detail)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(new Border
        {
            Width = 42,
            Height = 42,
            Background = Brush("SagePaleBrush"),
            CornerRadius = new CornerRadius(12),
            Child = CreateIcon(iconKey, Brush("SageBrush"), 18),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var heading = Text(title, 11, Brush("InkBrush"), FontWeights.SemiBold);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        heading.Margin = new Thickness(0, 9, 0, 3);
        panel.Children.Add(heading);
        var description = Text(detail, 9, Brush("MutedBrush"));
        description.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(description);
        return new Border { Padding = new Thickness(16, 24, 16, 22), Child = panel };
    }

    private void ShowSelectionRequired(string recordType) =>
        ShowWorkflowNotice("Select a record", $"Select a {recordType} from the table first, then choose the action again.");

    private static Button QuickButton(string iconKey, string title, string subtitle, RoutedEventHandler click)
    {
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(CreateIcon(iconKey, Brush("ForestBrush"), 17));
        var copy = new StackPanel { Margin = new Thickness(7, 0, 0, 0) };
        copy.Children.Add(Text(title, 10, Brush("InkBrush"), FontWeights.SemiBold));
        copy.Children.Add(Text(subtitle, 8.5, Brush("MutedBrush")));
        Grid.SetColumn(copy, 1);
        content.Children.Add(copy);
        var button = new Button
        {
            Content = content,
            Background = Brush("CreamBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11),
            Margin = new Thickness(0, 0, 8, 8),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = System.Windows.Input.Cursors.Hand,
            FocusVisualStyle = (Style)Application.Current.FindResource("PawFocusVisual"),
            Template = RoundedButtonTemplate(10)
        };
        button.MouseEnter += (_, _) => button.Background = Brush("SagePaleBrush");
        button.MouseLeave += (_, _) => button.Background = Brush("CreamBrush");
        button.Click += click;
        return button;
    }

    private static Grid ProgressRow(string label, int value, int maximum, bool gold = false, bool showPercent = false)
    {
        var grid = new Grid { Margin = new Thickness(0, 5, 0, 7) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var meta = new Grid(); meta.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); meta.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); meta.Children.Add(Text(label, 9, Brush("InkBrush"))); var valueText = Text(showPercent ? $"{Percentage(value, maximum)}%" : value.ToString(), 9, Brush("MutedBrush")); Grid.SetColumn(valueText, 1); meta.Children.Add(valueText); grid.Children.Add(meta);
        var progress = new ProgressBar { Minimum = 0, Maximum = maximum, Value = value, Height = 6, BorderThickness = new Thickness(0), Background = new SolidColorBrush(Color.FromRgb(237, 240, 236)), Foreground = gold ? Brush("GoldBrush") : Brush("SageBrush"), Margin = new Thickness(0, 6, 0, 0) }; Grid.SetRow(progress, 1); grid.Children.Add(progress); return grid;
    }

    private static Border ReportPanel(string title, string subtitle, IEnumerable<(string Label, int Value)> rows)
    {
        var panel = new StackPanel(); panel.Children.Add(SectionHeading(title, subtitle));
        var array = rows.ToArray(); var max = Math.Max(1, array.Select(x => x.Value).DefaultIfEmpty(1).Max());
        foreach (var row in array) panel.Children.Add(ProgressRow(row.Label, row.Value, max));
        var border = Panel(panel); border.Margin = new Thickness(0, 0, 0, 16); return border;
    }

    private static Border PercentReportPanel(string title, string subtitle, IEnumerable<(string Label, int Value)> rows)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeading(title, subtitle));
        var array = rows.ToArray();
        foreach (var row in array)
            panel.Children.Add(ProgressRow(row.Label, Math.Clamp(row.Value, 0, 100), 100, row.Value >= 80, true));
        if (array.Length == 0)
            panel.Children.Add(Text("No records are available for this breakdown yet.", 10, Brush("MutedBrush")));
        var border = Panel(panel);
        border.Margin = new Thickness(0, 0, 0, 16);
        return border;
    }

    private static int Percentage(int value, int total) => total <= 0 ? 0 : (int)Math.Round(value / (double)total * 100);

    private void ResetDemoData()
    {
        if (_session.Role != UserRole.Admin) return;
        if (MessageBox.Show(this, "Reset all locally stored clinic records to the original PawCare demo dataset?", "Reset demo data", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _store.Reset();
        Navigate("dashboard");
    }

    private void ReviewAppointment(AppointmentRecord record)
    {
        if (_session.Role is UserRole.Receptionist or UserRole.Admin)
        {
            OpenAppointmentDialog(record);
            return;
        }

        var client = Data.Clients.FirstOrDefault(x => x.Id == record.ClientId)
            ?? Data.Clients.FirstOrDefault(x => Same(x.ClientName, record.ClientName) && Same(x.PetName, record.PetName));
        var consultation = Data.Consultations.FirstOrDefault(x => x.AppointmentId == record.Id && Same(x.Veterinarian, _session.Name));
        var veterinarian = _session.Role == UserRole.Veterinarian;
        var dialog = new RecordDialog(this, veterinarian ? "Assigned visit" : "Appointment review",
            veterinarian ? "Review the visit context before opening its protected clinical record." : "Review schedule, service, client, and patient details without changing the front-desk record.",
            [
                new("visit", "Date and time", FieldKind.ReadOnly, record.Visit),
                new("status", "Appointment status", FieldKind.ReadOnly, record.Status),
                new("client", "Client / owner", FieldKind.ReadOnly, record.ClientName),
                new("patient", "Patient", FieldKind.ReadOnly, record.PetName),
                new("service", "Service", FieldKind.ReadOnly, record.Service),
                new("vet", "Veterinarian", FieldKind.ReadOnly, record.Veterinarian),
                new("phone", "Client phone", FieldKind.ReadOnly, EmptyLabel(client?.Phone)),
                new("email", "Client email", FieldKind.ReadOnly, EmptyLabel(client?.Email)),
                new("notes", "Visit notes", FieldKind.ReadOnlyMultiline, string.IsNullOrWhiteSpace(record.Notes) ? "No visit notes recorded." : record.Notes, SpanColumns: true),
                new("clinical", "Clinical record", FieldKind.ReadOnly, consultation is null ? "Not started" : consultation.Status, SpanColumns: true)
            ], veterinarian ? (consultation is null ? "Start clinical record" : "Open clinical record") : "Close", showCancel: veterinarian);
        if (dialog.ShowModal() == true && veterinarian) OpenConsultationDialog(consultation);
    }

    private void OpenArchivedAppointments()
    {
        var archived = _store.GetArchivedAppointments();
        if (archived.Count == 0)
        {
            ShowWorkflowNotice("No archived appointments", "Archived appointments will appear here and can be restored to the active schedule.");
            return;
        }

        var labels = archived.ToDictionary(
            x => $"{x.Date:MMM d, yyyy} · {x.Time} · {x.PetName} · {x.Service} · {x.Id}",
            x => x,
            StringComparer.Ordinal);
        var dialog = new RecordDialog(this, "Archived appointments",
            "Choose an appointment to return to the active schedule. Its original details and audit history will be preserved.",
            [
                new("appointment", "Appointment", FieldKind.Choice, labels.Keys.First(), labels.Keys.ToArray(),
                    Help: $"{archived.Count} archived {(archived.Count == 1 ? "appointment" : "appointments")} in this branch.", SpanColumns: true),
                new("result", "Restore behavior", FieldKind.ReadOnly,
                    "Returns the record to Appointments and queues a restore event for cloud synchronization.", SpanColumns: true)
            ], "Restore appointment");
        if (dialog.ShowModal() != true) return;

        var record = labels[dialog.Text("appointment")];
        Data.Appointments.Add(record);
        PersistAndRefresh("appointments", "calendar", "Appointment restored", $"{record.PetName} · {record.Service}");
    }

    private void ArchiveSelected<T>(System.Collections.ObjectModel.ObservableCollection<T> collection, T? record, string page, string label) where T : class
    {
        if (record is null) { ShowSelectionRequired(label); return; }
        if (MessageBox.Show(this, $"Archive this {label}? The record will be hidden from the current queue and retained in SQL history.", "Archive record", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        collection.Remove(record);
        PersistAndRefresh(page, "records", $"{label} archived", label);
    }
}
