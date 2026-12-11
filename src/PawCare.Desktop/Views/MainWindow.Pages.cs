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
        var page = new ClientsView();
        var canEdit = _session.Role is UserRole.Receptionist or UserRole.Manager or UserRole.Admin;
        page.TitleText.Text = _session.Role == UserRole.Veterinarian ? "Patient directory" : _session.Role == UserRole.Manager ? "Client & patient directory" : "Client profiles";
        page.SubtitleText.Text = _session.Role == UserRole.Veterinarian
            ? "Review patient demographics, owner contacts, allergy alerts, visit history, and recent clinical context."
            : _session.Role == UserRole.Manager
                ? "Add or update client profiles, check clinical alerts, and coordinate operational follow-through."
                : "Keep owner contact details, patient allergies, and medical tags connected.";

        void OpenSelected()
        {
            if (page.RecordsGrid.SelectedItem is not ClientRecord record) { ShowSelectionRequired("client profile"); return; }
            if (canEdit) OpenClientDialog(record);
            else OpenClientRecordModal(record);
        }

        page.OpenButton.Content = canEdit ? "Edit selected" : "View selected";
        page.OpenButton.Click += (_, _) => OpenSelected();
        page.ContactButton.Visibility = _session.Role == UserRole.Manager ? Visibility.Visible : Visibility.Collapsed;
        page.ContactButton.Click += (_, _) => OpenClientContactModal(page.RecordsGrid.SelectedItem as ClientRecord);
        page.ArchiveButton.Visibility = canEdit ? Visibility.Visible : Visibility.Collapsed;
        page.ArchiveButton.Click += (_, _) => ArchiveSelected(Data.Clients, page.RecordsGrid.SelectedItem as ClientRecord, "clients", "client profile");
        page.AddButton.Visibility = canEdit ? Visibility.Visible : Visibility.Collapsed;
        page.AddButton.Click += (_, _) => OpenClientDialog();

        page.Kpi1Value.Text = Data.Clients.Count.ToString();
        page.Kpi2Value.Text = Data.Clients.Count(x => !string.IsNullOrWhiteSpace(x.Phone) && !string.IsNullOrWhiteSpace(x.Email)).ToString();
        page.Kpi3Value.Text = Data.Clients.Count(x => !string.IsNullOrWhiteSpace(x.Email)).ToString();
        page.Kpi4Value.Text = Data.Clients.Count(x => x.LastVisit?.Date >= DateTime.Today.AddDays(-30)).ToString();

        page.SpeciesCombo.ItemsSource = new[] { "All species", "Dog", "Cat", "Rabbit", "Bird", "Other" };
        page.SpeciesCombo.SelectedIndex = 0;
        page.ConsentCombo.ItemsSource = new[] { "All clients", "Opted in", "No consent", "Has medical alerts", "Due for return (90+d)" };
        page.ConsentCombo.SelectedIndex = 0;
        page.SortCombo.ItemsSource = new[] { "Name (A–Z)", "Name (Z–A)", "Last visit (newest)", "Last visit (oldest)", "Pet name (A–Z)" };
        page.SortCombo.SelectedIndex = 0;

        var view = ResetView(Data.Clients);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => OpenSelected();
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var species = page.SpeciesCombo.SelectedItem?.ToString();
            var consent = page.ConsentCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();
            var cutoff90 = DateTime.Today.AddDays(-90);

            view.Filter = item => item is ClientRecord c
                && (string.IsNullOrEmpty(term) || Contains(c.ClientName, term) || Contains(c.PetName, term) || Contains(c.Phone, term) || Contains(c.Email, term) || Contains(c.Allergies, term) || Contains(c.MicrochipNumber, term) || Contains(c.Address, term))
                && (species == "All species" || Same(c.Species, species))
                && consent switch
                {
                    "Opted in" => c.MarketingConsent,
                    "No consent" => !c.MarketingConsent,
                    "Has medical alerts" => !string.IsNullOrWhiteSpace(c.Allergies),
                    "Due for return (90+d)" => c.LastVisit.HasValue && c.LastVisit.Value.Date <= cutoff90,
                    _ => true
                };

            switch (sort)
            {
                case "Name (Z–A)":
                    ApplyViewSort(view, (nameof(ClientRecord.ClientName), ListSortDirection.Descending));
                    break;
                case "Last visit (newest)":
                    ApplyViewSort(view, (nameof(ClientRecord.LastVisit), ListSortDirection.Descending), (nameof(ClientRecord.ClientName), ListSortDirection.Ascending));
                    break;
                case "Last visit (oldest)":
                    ApplyViewSort(view, (nameof(ClientRecord.LastVisit), ListSortDirection.Ascending), (nameof(ClientRecord.ClientName), ListSortDirection.Ascending));
                    break;
                case "Pet name (A–Z)":
                    ApplyViewSort(view, (nameof(ClientRecord.PetName), ListSortDirection.Ascending));
                    break;
                default:
                    ApplyViewSort(view, (nameof(ClientRecord.ClientName), ListSortDirection.Ascending));
                    break;
            }
            page.ResultCountText.Text = FormatFilterSummary(view, Data.Clients.Count, "client");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.SpeciesCombo.SelectionChanged += (_, _) => Apply();
        page.ConsentCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.SpeciesCombo.SelectedIndex = 0;
            page.ConsentCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
    }

    private UIElement BuildAppointmentsPage()
    {
        var page = new AppointmentsView();
        var appointments = _session.Role == UserRole.Veterinarian
            ? Data.Appointments.Where(x => Same(x.Veterinarian, _session.Name)).ToArray()
            : Data.Appointments.ToArray();
        var canManage = _session.Role is UserRole.Receptionist or UserRole.Manager or UserRole.Admin;

        page.TitleText.Text = _session.Role == UserRole.Manager ? "Customer appointments" : "Appointments";
        page.SubtitleText.Text = _session.Role == UserRole.Manager
            ? "Schedule visits, reassign veterinarians, check out to billing, update statuses, and send Gmail reminders."
            : "Book visits, check out appointments directly to billing, and keep every appointment detail accurate.";

        page.PoliciesButton.Click += (_, _) => OpenClinicPoliciesDialog();
        page.EditButton.Content = canManage ? "Edit selected" : "Review selected";
        page.EditButton.Click += (_, _) => { if (page.RecordsGrid.SelectedItem is AppointmentRecord record) ReviewAppointment(record); else ShowSelectionRequired("appointment"); };
        page.CheckoutButton.Visibility = canManage && PageIncluded("billing") ? Visibility.Visible : Visibility.Collapsed;
        page.CheckoutButton.Click += (_, _) => CheckoutAppointment(page.RecordsGrid.SelectedItem as AppointmentRecord);
        page.CancelButton.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        page.CancelButton.Click += (_, _) => OpenCancelAppointmentDialog(page.RecordsGrid.SelectedItem as AppointmentRecord);
        page.EmailButton.Visibility = _session.Role is UserRole.Receptionist or UserRole.Manager ? Visibility.Visible : Visibility.Collapsed;
        page.EmailButton.Click += (_, _) => OpenAppointmentEmail(page.RecordsGrid.SelectedItem as AppointmentRecord);
        page.ArchiveButton.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        page.ArchiveButton.Click += (_, _) => ArchiveSelected(Data.Appointments, page.RecordsGrid.SelectedItem as AppointmentRecord, "appointments", "appointment");
        page.ArchivedButton.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        page.ArchivedButton.Click += (_, _) => OpenArchivedAppointments();
        page.BookButton.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        page.BookButton.Click += (_, _) => OpenAppointmentDialog();

        if (_session.Role is UserRole.Receptionist or UserRole.Manager)
        {
            page.Kpi1Value.Text = Data.Appointments.Count(x => x.Date.Date == DateTime.Today).ToString();
            page.Kpi2Value.Text = Data.Appointments.Count(x => x.Date.Date == DateTime.Today && x.Status == "Checked in").ToString();
            page.Kpi3Value.Text = Data.Appointments.Count(x => x.Date.Date >= DateTime.Today && x.Status == "Confirmed").ToString();
            page.Kpi4Value.Text = Data.Appointments.Count(x => x.Date.Date >= DateTime.Today && x.Status is "Scheduled" or "Pending").ToString();
        }
        else if (_session.Role == UserRole.Veterinarian)
        {
            var appointmentIdsWithRecords = Data.Consultations.Where(x => Same(x.Veterinarian, _session.Name)).Select(x => x.AppointmentId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            page.Kpi1Value.Text = appointments.Count(x => x.Date.Date == DateTime.Today).ToString();
            page.Kpi1Label.Text = "Assigned today"; page.Kpi1Sub.Text = "Clinical schedule";
            page.Kpi2Value.Text = appointments.Count(x => x.Date.Date == DateTime.Today && x.Status == "Checked in").ToString();
            page.Kpi2Label.Text = "Checked in"; page.Kpi2Sub.Text = "Ready for assessment";
            page.Kpi3Value.Text = appointments.Count(x => x.Date.Date <= DateTime.Today && !appointmentIdsWithRecords.Contains(x.Id)).ToString();
            page.Kpi3Label.Text = "Records to start"; page.Kpi3Sub.Text = "Clinical documentation";
            page.Kpi4Value.Text = appointments.Count(x => x.Status == "Completed").ToString();
            page.Kpi4Label.Text = "Completed visits"; page.Kpi4Sub.Text = "Current schedule";
        }
        else
        {
            page.MetricsPanel.Visibility = Visibility.Collapsed;
        }

        page.StatusCombo.ItemsSource = new[] { "All statuses", "Scheduled", "Confirmed", "Checked in", "Pending", "Completed", "Cancelled", "No-show" };
        page.StatusCombo.SelectedIndex = 0;
        page.DateRangeCombo.ItemsSource = new[] { "All dates", "Today", "Upcoming", "Past 7 days", "Past 30 days", "Cancelled & No-show" };
        page.DateRangeCombo.SelectedIndex = 0;
        var vets = new[] { "All veterinarians" }
            .Concat(appointments.Select(x => x.Veterinarian).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x))
            .ToArray();
        page.VetCombo.ItemsSource = vets;
        page.VetCombo.SelectedIndex = 0;
        page.VetFilterGroup.Visibility = _session.Role == UserRole.Veterinarian ? Visibility.Collapsed : Visibility.Visible;
        page.SortCombo.ItemsSource = new[] { "Date (newest)", "Date (oldest)", "Time (earliest)", "Client (A–Z)", "Status" };
        page.SortCombo.SelectedIndex = 0;

        var view = ResetView(appointments);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => { if (page.RecordsGrid.SelectedItem is AppointmentRecord record) ReviewAppointment(record); };
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var status = page.StatusCombo.SelectedItem?.ToString();
            var range = page.DateRangeCombo.SelectedItem?.ToString();
            var vet = page.VetCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();
            var today = DateTime.Today;

            view.Filter = item => item is AppointmentRecord a
                && (string.IsNullOrEmpty(term) || Contains(a.ClientName, term) || Contains(a.PetName, term) || Contains(a.Service, term) || Contains(a.Veterinarian, term) || Contains(a.CancellationReason, term) || Contains(a.Notes, term))
                && (status == "All statuses" || a.Status == status)
                && (vet == "All veterinarians" || Same(a.Veterinarian, vet))
                && range switch
                {
                    "Today" => a.Date.Date == today,
                    "Upcoming" => a.Date.Date >= today && a.Status is not ("Cancelled" or "No-show" or "Completed"),
                    "Past 7 days" => a.Date.Date >= today.AddDays(-7) && a.Date.Date <= today,
                    "Past 30 days" => a.Date.Date >= today.AddDays(-30) && a.Date.Date <= today,
                    "Cancelled & No-show" => a.Status is "Cancelled" or "No-show",
                    _ => true
                };

            switch (sort)
            {
                case "Date (oldest)":
                    ApplyViewSort(view, (nameof(AppointmentRecord.Date), ListSortDirection.Ascending), (nameof(AppointmentRecord.Time), ListSortDirection.Ascending));
                    break;
                case "Time (earliest)":
                    ApplyViewSort(view, (nameof(AppointmentRecord.Time), ListSortDirection.Ascending), (nameof(AppointmentRecord.Date), ListSortDirection.Descending));
                    break;
                case "Client (A–Z)":
                    ApplyViewSort(view, (nameof(AppointmentRecord.ClientName), ListSortDirection.Ascending));
                    break;
                case "Status":
                    ApplyViewSort(view, (nameof(AppointmentRecord.Status), ListSortDirection.Ascending), (nameof(AppointmentRecord.Date), ListSortDirection.Descending));
                    break;
                default:
                    ApplyViewSort(view, (nameof(AppointmentRecord.Date), ListSortDirection.Descending), (nameof(AppointmentRecord.Time), ListSortDirection.Ascending));
                    break;
            }
            page.ResultCountText.Text = FormatFilterSummary(view, appointments.Length, "appointment");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.StatusCombo.SelectionChanged += (_, _) => Apply();
        page.DateRangeCombo.SelectionChanged += (_, _) => Apply();
        page.VetCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.StatusCombo.SelectedIndex = 0;
            page.DateRangeCombo.SelectedIndex = 0;
            page.VetCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
    }

    private UIElement BuildInquiriesPage()
    {
        var page = new InquiriesView();
        var open = Data.Inquiries.Count(x => x.Status is not "Resolved" and not "Closed");
        var due = Data.Inquiries.Count(x => x.FollowUpDate?.Date <= DateTime.Today && x.Status is not "Resolved" and not "Closed");
        var leads = Data.Inquiries.Count(x => x.Category == "New client");
        var resolvedPercent = Data.Inquiries.Count == 0 ? 0 : (Data.Inquiries.Count - open) * 100 / Data.Inquiries.Count;

        page.TitleText.Text = _session.Role == UserRole.Manager ? "Inquiry follow-ups" : "Client inquiries";
        page.SubtitleText.Text = _session.Role == UserRole.Manager
            ? "Review priority conversations, confirm ownership, and keep promised client responses on schedule."
            : "Capture every conversation as structured CRM data and make follow-through visible.";

        var canManageInquiries = _session.Role is UserRole.Receptionist or UserRole.Manager or UserRole.Admin;
        void OpenSelected()
        {
            if (page.RecordsGrid.SelectedItem is not InquiryRecord record) { ShowSelectionRequired("inquiry"); return; }
            if (canManageInquiries) OpenInquiryDialog(record);
            else OpenManagerInquiryModal(record);
        }

        page.ReviewButton.Click += (_, _) => OpenSelected();
        page.ConvertButton.Visibility = canManageInquiries && PageIncluded("appointments") ? Visibility.Visible : Visibility.Collapsed;
        page.ConvertButton.Click += (_, _) => ConvertInquiryToBooking(page.RecordsGrid.SelectedItem as InquiryRecord);
        page.ContactButton.Visibility = _session.Role == UserRole.Manager ? Visibility.Visible : Visibility.Collapsed;
        page.ContactButton.Click += (_, _) => OpenInquiryContactModal(page.RecordsGrid.SelectedItem as InquiryRecord);
        page.LogButton.Visibility = canManageInquiries ? Visibility.Visible : Visibility.Collapsed;
        page.LogButton.Click += (_, _) => OpenInquiryDialog();
        page.ArchiveButton.Visibility = canManageInquiries ? Visibility.Visible : Visibility.Collapsed;
        page.ArchiveButton.Click += (_, _) => ArchiveSelected(Data.Inquiries, page.RecordsGrid.SelectedItem as InquiryRecord, "inquiries", "inquiry");

        page.Kpi1Value.Text = open.ToString();
        page.Kpi2Value.Text = due.ToString();
        page.Kpi2Sub.Text = due > 0 ? "Includes overdue" : "All clear";
        page.Kpi3Value.Text = leads.ToString();
        page.Kpi4Value.Text = $"{resolvedPercent}%";

        page.StatusCombo.ItemsSource = new[] { "All statuses", "New", "Open", "Follow-up", "Resolved", "Closed" };
        page.StatusCombo.SelectedIndex = 0;
        page.PriorityCombo.ItemsSource = new[] { "All priorities", "Urgent", "High", "Medium", "Low" };
        page.PriorityCombo.SelectedIndex = 0;
        page.CategoryCombo.ItemsSource = new[] { "All categories", "Appointment", "New client", "Post-visit care", "Billing", "Services & pricing", "Promotion", "Other" };
        page.CategoryCombo.SelectedIndex = 0;
        page.SortCombo.ItemsSource = new[] { "Newest first", "Follow-up due soonest", "Priority (Urgent first)", "Client (A–Z)" };
        page.SortCombo.SelectedIndex = 0;

        var view = ResetView(Data.Inquiries);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => OpenSelected();
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var status = page.StatusCombo.SelectedItem?.ToString();
            var priority = page.PriorityCombo.SelectedItem?.ToString();
            var category = page.CategoryCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();

            view.Filter = item => item is InquiryRecord q
                && (string.IsNullOrEmpty(term) || Contains(q.Subject, term) || Contains(q.ClientName, term) || Contains(q.PetName, term) || Contains(q.Contact, term) || Contains(q.Category, term) || Contains(q.Owner, term))
                && (status == "All statuses" || q.Status == status)
                && (priority == "All priorities" || q.Priority == priority)
                && (category == "All categories" || q.Category == category);

            if (view is ListCollectionView lcv)
            {
                lcv.CustomSort = sort switch
                {
                    "Follow-up due soonest" => Comparer<InquiryRecord>.Create((a, b) =>
                        DateTime.Compare(a.FollowUpDate ?? DateTime.MaxValue, b.FollowUpDate ?? DateTime.MaxValue)),
                    "Priority (Urgent first)" => Comparer<InquiryRecord>.Create((a, b) =>
                    {
                        var cmp = PriorityWeight(a.Priority).CompareTo(PriorityWeight(b.Priority));
                        return cmp != 0 ? cmp : b.Created.CompareTo(a.Created);
                    }),
                    "Client (A–Z)" => Comparer<InquiryRecord>.Create((a, b) =>
                        string.Compare(a.ClientName, b.ClientName, StringComparison.OrdinalIgnoreCase)),
                    _ => Comparer<InquiryRecord>.Create((a, b) => b.Created.CompareTo(a.Created))
                };
            }
            page.ResultCountText.Text = FormatFilterSummary(view, Data.Inquiries.Count, "inquiry");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.StatusCombo.SelectionChanged += (_, _) => Apply();
        page.PriorityCombo.SelectionChanged += (_, _) => Apply();
        page.CategoryCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.StatusCombo.SelectedIndex = 0;
            page.PriorityCombo.SelectedIndex = 0;
            page.CategoryCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
    }

    private UIElement BuildFeedbackIntakePage()
    {
        var page = new FeedbackView();
        var openComplaints = Data.Feedback.Count(x => x.CaseType == "Complaint" && x.Status is not "Reviewed" and not "Closed");
        var urgent = Data.Feedback.Count(x => x.Priority == "Urgent" && x.Status != "Closed");
        var dueToday = Data.Feedback.Count(x => x.FollowUpDate?.Date <= DateTime.Today && x.Status != "Closed");
        var average = Data.Feedback.Count == 0 ? 0 : Data.Feedback.Average(x => x.Rating);

        page.TitleText.Text = "Complaints & feedback intake";
        page.SubtitleText.Text = "Collect the complete client experience record and route cases for accountable follow-up.";
        page.OpenButton.Content = "Open selected";
        page.OpenButton.Click += (_, _) => { if (page.RecordsGrid.SelectedItem is FeedbackRecord record) OpenFeedbackDialog(record); else ShowSelectionRequired("client case"); };
        page.SecondaryActionButton.Content = "Email client";
        page.SecondaryActionButton.Click += (_, _) => OpenFeedbackEmail(page.RecordsGrid.SelectedItem as FeedbackRecord);
        page.ArchiveButton.Click += (_, _) => ArchiveSelected(Data.Feedback, page.RecordsGrid.SelectedItem as FeedbackRecord, "feedback-intake", "client case");
        page.AddButton.Content = "＋ Record case";
        page.AddButton.Click += (_, _) => OpenFeedbackDialog();

        page.Kpi1Value.Text = openComplaints.ToString();
        page.Kpi1Label.Text = "Open complaints"; page.Kpi1Sub.Text = "Requires follow-through";
        page.Kpi2Value.Text = urgent.ToString();
        page.Kpi2Label.Text = "Urgent cases"; page.Kpi2Sub.Text = urgent > 0 ? "Escalate today" : "All clear";
        page.Kpi3Value.Text = dueToday.ToString();
        page.Kpi3Label.Text = "Follow-ups due"; page.Kpi3Sub.Text = "Includes overdue";
        page.Kpi4Value.Text = $"{average:0.0}/5";
        page.Kpi4Label.Text = "Average rating"; page.Kpi4Sub.Text = "All collected cases";

        page.PrimaryFilterCombo.ItemsSource = new[] { "All cases", "Complaint", "Feedback", "Compliment" };
        page.PrimaryFilterCombo.SelectedIndex = 0;
        page.SecondaryFilterGroup.Visibility = Visibility.Collapsed;
        page.RatingCombo.ItemsSource = new[] { "All ratings", "5 stars", "4 stars", "3 stars & below", "1–2 stars" };
        page.RatingCombo.SelectedIndex = 0;
        page.SortCombo.ItemsSource = new[] { "Date (newest)", "Rating (lowest first)", "Rating (highest first)", "Priority (Urgent first)", "Client (A–Z)" };
        page.SortCombo.SelectedIndex = 0;

        var view = ResetView(Data.Feedback);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => { if (page.RecordsGrid.SelectedItem is FeedbackRecord record) OpenFeedbackDialog(record); };
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var type = page.PrimaryFilterCombo.SelectedItem?.ToString();
            var ratingFilter = page.RatingCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();
            view.Filter = item => item is FeedbackRecord f
                && (string.IsNullOrEmpty(term) || Contains(f.ClientName, term) || Contains(f.Contact, term) || Contains(f.PetName, term) || Contains(f.Category, term) || Contains(f.Comment, term) || Contains(f.Owner, term))
                && (type == "All cases" || f.CaseType == type)
                && ratingFilter switch
                {
                    "5 stars" => f.Rating == 5,
                    "4 stars" => f.Rating == 4,
                    "3 stars & below" => f.Rating <= 3,
                    "1–2 stars" => f.Rating <= 2,
                    _ => true
                };
            if (view is ListCollectionView lcv)
            {
                lcv.CustomSort = sort switch
                {
                    "Rating (lowest first)" => Comparer<FeedbackRecord>.Create((a, b) => a.Rating != b.Rating ? a.Rating.CompareTo(b.Rating) : b.Date.CompareTo(a.Date)),
                    "Rating (highest first)" => Comparer<FeedbackRecord>.Create((a, b) => a.Rating != b.Rating ? b.Rating.CompareTo(a.Rating) : b.Date.CompareTo(a.Date)),
                    "Priority (Urgent first)" => Comparer<FeedbackRecord>.Create((a, b) => PriorityWeight(a.Priority) != PriorityWeight(b.Priority) ? PriorityWeight(a.Priority).CompareTo(PriorityWeight(b.Priority)) : b.Date.CompareTo(a.Date)),
                    "Client (A–Z)" => Comparer<FeedbackRecord>.Create((a, b) => string.Compare(a.ClientName, b.ClientName, StringComparison.OrdinalIgnoreCase)),
                    _ => Comparer<FeedbackRecord>.Create((a, b) => b.Date.CompareTo(a.Date))
                };
            }
            page.ResultCountText.Text = FormatFilterSummary(view, Data.Feedback.Count, "case");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.PrimaryFilterCombo.SelectionChanged += (_, _) => Apply();
        page.RatingCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.PrimaryFilterCombo.SelectedIndex = 0;
            page.RatingCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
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
        var page = new FeedbackView();
        var urgent = Data.Feedback.Count(x => x.Priority == "Urgent" && x.Status != "Closed");
        var due = Data.Feedback.Count(x => x.FollowUpDate?.Date <= DateTime.Today && x.Status is not "Reviewed" and not "Closed");
        var unassigned = Data.Feedback.Count(x => x.Status is "Open" or "Escalated" && string.IsNullOrWhiteSpace(x.Owner));
        var contacted = Data.Feedback.Count(x => x.LastContactUtc is not null);

        page.TitleText.Text = "Feedback & escalations";
        page.SubtitleText.Text = "Review client concerns, assign follow-through, and close the loop.";
        page.OpenButton.Content = "Review selected";
        page.OpenButton.Click += (_, _) => { if (page.RecordsGrid.SelectedItem is FeedbackRecord record) OpenFeedbackDialog(record); else ShowSelectionRequired("client case"); };
        page.SecondaryActionButton.Content = "Contact client";
        page.SecondaryActionButton.Click += (_, _) => OpenFeedbackContactModal(page.RecordsGrid.SelectedItem as FeedbackRecord);
        page.ArchiveButton.Click += (_, _) => ArchiveSelected(Data.Feedback, page.RecordsGrid.SelectedItem as FeedbackRecord, "feedback", "client case");
        page.AddButton.Content = "＋ Record feedback";
        page.AddButton.Click += (_, _) => OpenFeedbackDialog();

        page.Kpi1Value.Text = urgent.ToString();
        page.Kpi1Label.Text = "Urgent escalations"; page.Kpi1Sub.Text = urgent > 0 ? "Act today" : "Queue is clear";
        page.Kpi2Value.Text = due.ToString();
        page.Kpi2Label.Text = "Follow-ups due"; page.Kpi2Sub.Text = "Today or overdue";
        page.Kpi3Value.Text = unassigned.ToString();
        page.Kpi3Label.Text = "Unassigned cases"; page.Kpi3Sub.Text = unassigned > 0 ? "Assign an owner" : "Ownership complete";
        page.Kpi4Value.Text = contacted.ToString();
        page.Kpi4Label.Text = "Cases contacted"; page.Kpi4Sub.Text = "Recorded client touchpoints";

        page.PrimaryFilterCombo.ItemsSource = new[] { "All statuses", "Open", "Escalated", "Reviewed", "Closed" };
        page.PrimaryFilterCombo.SelectedIndex = 0;
        page.SecondaryFilterCombo.ItemsSource = new[] { "All priorities", "Urgent", "High", "Medium", "Low" };
        page.SecondaryFilterCombo.SelectedIndex = 0;
        page.RatingCombo.ItemsSource = new[] { "All ratings", "5 stars", "4 stars", "3 stars & below", "1–2 stars" };
        page.RatingCombo.SelectedIndex = 0;
        page.SortCombo.ItemsSource = new[] { "Date (newest)", "Rating (lowest first)", "Rating (highest first)", "Priority (Urgent first)", "Client (A–Z)" };
        page.SortCombo.SelectedIndex = 0;

        var view = ResetView(Data.Feedback);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => { if (page.RecordsGrid.SelectedItem is FeedbackRecord record) OpenFeedbackDialog(record); };
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var status = page.PrimaryFilterCombo.SelectedItem?.ToString();
            var priority = page.SecondaryFilterCombo.SelectedItem?.ToString();
            var ratingFilter = page.RatingCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();
            view.Filter = item => item is FeedbackRecord f
                && (string.IsNullOrEmpty(term) || Contains(f.CaseType, term) || Contains(f.ClientName, term) || Contains(f.PetName, term) || Contains(f.Category, term) || Contains(f.Priority, term) || Contains(f.Comment, term) || Contains(f.Owner, term))
                && (status == "All statuses" || f.Status == status)
                && (priority == "All priorities" || f.Priority == priority)
                && ratingFilter switch
                {
                    "5 stars" => f.Rating == 5,
                    "4 stars" => f.Rating == 4,
                    "3 stars & below" => f.Rating <= 3,
                    "1–2 stars" => f.Rating <= 2,
                    _ => true
                };
            if (view is ListCollectionView lcv)
            {
                lcv.CustomSort = sort switch
                {
                    "Rating (lowest first)" => Comparer<FeedbackRecord>.Create((a, b) => a.Rating != b.Rating ? a.Rating.CompareTo(b.Rating) : b.Date.CompareTo(a.Date)),
                    "Rating (highest first)" => Comparer<FeedbackRecord>.Create((a, b) => a.Rating != b.Rating ? b.Rating.CompareTo(a.Rating) : b.Date.CompareTo(a.Date)),
                    "Priority (Urgent first)" => Comparer<FeedbackRecord>.Create((a, b) => PriorityWeight(a.Priority) != PriorityWeight(b.Priority) ? PriorityWeight(a.Priority).CompareTo(PriorityWeight(b.Priority)) : b.Date.CompareTo(a.Date)),
                    "Client (A–Z)" => Comparer<FeedbackRecord>.Create((a, b) => string.Compare(a.ClientName, b.ClientName, StringComparison.OrdinalIgnoreCase)),
                    _ => Comparer<FeedbackRecord>.Create((a, b) => b.Date.CompareTo(a.Date))
                };
            }
            page.ResultCountText.Text = FormatFilterSummary(view, Data.Feedback.Count, "case");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.PrimaryFilterCombo.SelectionChanged += (_, _) => Apply();
        page.SecondaryFilterCombo.SelectionChanged += (_, _) => Apply();
        page.RatingCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.PrimaryFilterCombo.SelectedIndex = 0;
            page.SecondaryFilterCombo.SelectedIndex = 0;
            page.RatingCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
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
        if (_session.Role is UserRole.Receptionist or UserRole.Manager or UserRole.Admin)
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

    private void CheckoutAppointment(AppointmentRecord? record)
    {
        if (record is null) { ShowSelectionRequired("appointment"); return; }
        if (!RequireSubscribed("billing")) return;
        if (record.Status is "Cancelled" or "No-show")
        {
            ShowWorkflowNotice($"{record.Status} visit", $"{record.Status} appointments cannot be billed directly as completed visits. Re-open the appointment first if the client arrived, or use Cancel / No-show to issue a policy-fee invoice.");
            return;
        }
        var existingPaid = Data.Billing.FirstOrDefault(x => Same(x.AppointmentId, record.Id) && x.PaymentStatus is "Paid" or "Partial");
        if (existingPaid is not null)
        {
            var result = MessageBox.Show(this,
                $"This visit ({record.Id}) already has a {existingPaid.PaymentStatus.ToLowerInvariant()} invoice ({existingPaid.Id} · {existingPaid.FinalDisplay}).\n\nClick Yes to open the existing invoice, or No to create an additional invoice.",
                "Existing bill found", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (result == MessageBoxResult.Cancel) return;
            if (result == MessageBoxResult.Yes) { OpenBillingDialog(existingPaid); return; }
        }
        OpenBillingDialog(preselectedAppointment: record);
    }

    private void ConvertInquiryToBooking(InquiryRecord? inquiry)
    {
        if (inquiry is null) { ShowSelectionRequired("inquiry"); return; }
        if (!RequireSubscribed("appointments")) return;

        var matchedClient = Data.Clients.FirstOrDefault(x =>
            (!string.IsNullOrWhiteSpace(inquiry.Contact) && Same(x.Email, inquiry.Contact))
            || (Same(x.ClientName, inquiry.ClientName) && (string.IsNullOrWhiteSpace(inquiry.PetName) || Same(x.PetName, inquiry.PetName))));

        if (matchedClient is null)
        {
            if (MessageBox.Show(this,
                $"{inquiry.ClientName} is not registered in Client profiles yet.\n\nCreate a client profile automatically from this inquiry and proceed to Book appointment?",
                "Register client & book", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            var isEmail = Services.ClientEmailService.IsValidAddress(inquiry.Contact);
            matchedClient = new ClientRecord
            {
                Id = _store.NextId("CL", 1050, Data.Clients.Count),
                ClientName = string.IsNullOrWhiteSpace(inquiry.ClientName) ? "Walk-in Client" : inquiry.ClientName.Trim(),
                Email = isEmail ? inquiry.Contact.Trim() : string.Empty,
                Phone = isEmail ? "0917-000-0000" : inquiry.Contact.Trim(),
                Address = "Local clinic client",
                PetName = string.IsNullOrWhiteSpace(inquiry.PetName) ? "Pet" : inquiry.PetName.Trim(),
                Species = "Dog",
                Breed = "Mixed",
                Sex = "Unknown",
                MarketingConsent = inquiry.CommunicationConsent
            };
            Data.Clients.Insert(0, matchedClient);
            PersistAndRefresh("inquiries", "●", "Lead converted to client", $"{matchedClient.ClientName} · {matchedClient.PetName}");
        }

        var notes = string.IsNullOrWhiteSpace(inquiry.Details)
            ? $"From inquiry {inquiry.Id}: {inquiry.Subject}"
            : $"From inquiry {inquiry.Id}: {inquiry.Subject} — {inquiry.Details}";
        if (OpenAppointmentDialog(preselectedClient: matchedClient, preselectedNotes: notes))
        {
            if (inquiry.Status is not ("Resolved" or "Closed"))
            {
                inquiry.Status = "Resolved";
                inquiry.FollowUpDate = null;
                inquiry.LastContactOutcome = "Converted to scheduled appointment";
                inquiry.LastContactUtc = DateTime.UtcNow;
                PersistAndRefresh("appointments", "▣", "Inquiry converted to booking", $"{inquiry.ClientName} · {inquiry.Id}");
            }
        }
    }

    private void ArchiveSelected<T>(System.Collections.ObjectModel.ObservableCollection<T> collection, T? record, string page, string label) where T : class
    {
        if (record is null) { ShowSelectionRequired(label); return; }
        if (MessageBox.Show(this, $"Archive this {label}? The record will be hidden from the current queue and retained in SQL history.", "Archive record", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        collection.Remove(record);
        PersistAndRefresh(page, "records", $"{label} archived", label);
    }
}
