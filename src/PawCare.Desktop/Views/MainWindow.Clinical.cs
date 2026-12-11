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
    private UIElement BuildConsultationsPage()
    {
        var page = new ConsultationsView();
        var hasInventory = PageIncluded("inventory");
        var records = Data.Consultations.Where(x => Same(x.Veterinarian, _session.Name)).ToArray();

        page.SubtitleText.Text = hasInventory
            ? "Document assessments, treatment plans, vaccinations, and deducted clinical supplies for assigned visits."
            : "Document assessments, treatment plans, medical notes, and vaccinations for assigned visits.";
        page.SuppliesColumn.Visibility = hasInventory ? Visibility.Visible : Visibility.Collapsed;

        page.OpenButton.Click += (_, _) => { if (page.RecordsGrid.SelectedItem is ConsultationRecord record) OpenConsultationDialog(record); else ShowSelectionRequired("consultation"); };
        page.ArchiveButton.Click += (_, _) => ArchiveSelected(Data.Consultations, page.RecordsGrid.SelectedItem as ConsultationRecord, "consultations", "consultation");
        page.StartButton.Click += (_, _) => OpenConsultationDialog();

        page.Kpi1Value.Text = records.Count(x => x.Status == "In progress").ToString();
        page.Kpi2Value.Text = records.Count(x => x.Status == "Draft").ToString();
        page.Kpi3Value.Text = records.Count(x => x.Status == "Completed").ToString();
        page.Kpi4Value.Text = records.Count(x => !string.IsNullOrWhiteSpace(x.FollowUpPlan)).ToString();

        page.StatusCombo.ItemsSource = new[] { "All statuses", "Draft", "In progress", "Completed" };
        page.StatusCombo.SelectedIndex = 0;
        page.DateRangeCombo.ItemsSource = new[] { "All dates", "Today", "Last 7 days", "Last 30 days" };
        page.DateRangeCombo.SelectedIndex = 0;
        page.SortCombo.ItemsSource = new[] { "Date (newest)", "Date (oldest)", "Patient (A–Z)", "Status" };
        page.SortCombo.SelectedIndex = 0;

        var view = CollectionViewSource.GetDefaultView(records);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => { if (page.RecordsGrid.SelectedItem is ConsultationRecord record) OpenConsultationDialog(record); };
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var status = page.StatusCombo.SelectedItem?.ToString();
            var range = page.DateRangeCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();
            var today = DateTime.Today;
            view.Filter = item => item is ConsultationRecord record
                && (string.IsNullOrEmpty(term) || Contains(record.ClientName, term) || Contains(record.PetName, term) || Contains(record.ChiefComplaint, term) || Contains(record.Assessment, term) || Contains(record.TreatmentPlan, term) || Contains(record.UsedInventoryItemName, term))
                && (status == "All statuses" || record.Status == status)
                && range switch
                {
                    "Today" => record.Date.Date == today,
                    "Last 7 days" => record.Date.Date >= today.AddDays(-7),
                    "Last 30 days" => record.Date.Date >= today.AddDays(-30),
                    _ => true
                };
            switch (sort)
            {
                case "Date (oldest)":
                    ApplyViewSort(view, (nameof(ConsultationRecord.Date), System.ComponentModel.ListSortDirection.Ascending));
                    break;
                case "Patient (A–Z)":
                    ApplyViewSort(view, (nameof(ConsultationRecord.PetName), System.ComponentModel.ListSortDirection.Ascending));
                    break;
                case "Status":
                    ApplyViewSort(view, (nameof(ConsultationRecord.Status), System.ComponentModel.ListSortDirection.Ascending), (nameof(ConsultationRecord.Date), System.ComponentModel.ListSortDirection.Descending));
                    break;
                default:
                    ApplyViewSort(view, (nameof(ConsultationRecord.Date), System.ComponentModel.ListSortDirection.Descending));
                    break;
            }
            page.ResultCountText.Text = FormatFilterSummary(view, records.Length, "consultation");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.StatusCombo.SelectionChanged += (_, _) => Apply();
        page.DateRangeCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.StatusCombo.SelectedIndex = 0;
            page.DateRangeCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
    }

    private UIElement BuildMedicalRecordsPage()
    {
        var page = new MedicalRecordsView();
        var records = Data.Consultations
            .Where(x => Same(x.Veterinarian, _session.Name))
            .OrderByDescending(x => x.Date)
            .ToArray();

        page.PrintChartButton.Click += (_, _) =>
        {
            if (page.RecordsGrid.SelectedItem is ConsultationRecord record) PrintMedicalChart(record);
            else ShowSelectionRequired("medical record");
        };
        page.ReviewButton.Click += (_, _) => { if (page.RecordsGrid.SelectedItem is ConsultationRecord record) OpenConsultationDialog(record); else ShowSelectionRequired("medical record"); };
        page.Kpi1Value.Text = records.Length.ToString();
        page.Kpi2Value.Text = records.Count(x => !string.IsNullOrWhiteSpace(x.Prescriptions)).ToString();
        page.Kpi3Value.Text = records.Count(x => !string.IsNullOrWhiteSpace(x.ClientInstructions)).ToString();
        page.Kpi4Value.Text = records.Count(x => !string.IsNullOrWhiteSpace(x.FollowUpPlan)).ToString();

        page.StatusCombo.ItemsSource = new[] { "All statuses", "Draft", "In progress", "Completed" };
        page.StatusCombo.SelectedIndex = 0;
        page.ContentFilterCombo.ItemsSource = new[] { "All records", "With prescriptions", "With vaccinations", "With follow-up plan" };
        page.ContentFilterCombo.SelectedIndex = 0;
        page.SortCombo.ItemsSource = new[] { "Date (newest)", "Date (oldest)", "Patient (A–Z)", "Client (A–Z)" };
        page.SortCombo.SelectedIndex = 0;

        var view = CollectionViewSource.GetDefaultView(records);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => { if (page.RecordsGrid.SelectedItem is ConsultationRecord record) OpenConsultationDialog(record); };
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var status = page.StatusCombo.SelectedItem?.ToString();
            var content = page.ContentFilterCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();
            view.Filter = item => item is ConsultationRecord r
                && (string.IsNullOrEmpty(term) || Contains(r.ClientName, term) || Contains(r.PetName, term) || Contains(r.ChiefComplaint, term) || Contains(r.Assessment, term) || Contains(r.Prescriptions, term) || Contains(r.Vaccinations, term) || Contains(r.FollowUpPlan, term))
                && (status == "All statuses" || r.Status == status)
                && content switch
                {
                    "With prescriptions" => !string.IsNullOrWhiteSpace(r.Prescriptions),
                    "With vaccinations" => !string.IsNullOrWhiteSpace(r.Vaccinations),
                    "With follow-up plan" => !string.IsNullOrWhiteSpace(r.FollowUpPlan),
                    _ => true
                };
            switch (sort)
            {
                case "Date (oldest)":
                    ApplyViewSort(view, (nameof(ConsultationRecord.Date), System.ComponentModel.ListSortDirection.Ascending));
                    break;
                case "Patient (A–Z)":
                    ApplyViewSort(view, (nameof(ConsultationRecord.PetName), System.ComponentModel.ListSortDirection.Ascending));
                    break;
                case "Client (A–Z)":
                    ApplyViewSort(view, (nameof(ConsultationRecord.ClientName), System.ComponentModel.ListSortDirection.Ascending));
                    break;
                default:
                    ApplyViewSort(view, (nameof(ConsultationRecord.Date), System.ComponentModel.ListSortDirection.Descending));
                    break;
            }
            page.ResultCountText.Text = FormatFilterSummary(view, records.Length, "record");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.StatusCombo.SelectionChanged += (_, _) => Apply();
        page.ContentFilterCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.StatusCombo.SelectedIndex = 0;
            page.ContentFilterCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
    }

    private void PrintMedicalChart(ConsultationRecord record)
    {
        if (!RequireSubscribed("records")) return;
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;

        var client = Data.Clients.FirstOrDefault(x => Same(x.ClientName, record.ClientName) && Same(x.PetName, record.PetName))
            ?? Data.Clients.FirstOrDefault(x => Same(x.ClientName, record.ClientName));

        var document = new FlowDocument
        {
            PagePadding = new Thickness(48),
            FontSize = 11,
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont")
        };
        document.Blocks.Add(new Paragraph(new Run("PawCare Veterinary Clinic")) { FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("ForestDarkBrush"), Margin = new Thickness(0, 0, 0, 2) });
        document.Blocks.Add(new Paragraph(new Run($"{_session.TenantName} · Patient Visit Summary & Vaccination Record")) { Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 0, 0, 14) });

        void AddLine(string label, string? value, bool bold = false)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var p = new Paragraph { Margin = new Thickness(0, 3, 0, 3) };
            p.Inlines.Add(new Run(label + ": ") { FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush") });
            p.Inlines.Add(new Run(value.Trim()) { FontWeight = bold ? FontWeights.Bold : FontWeights.Normal });
            document.Blocks.Add(p);
        }

        AddLine("Chart ID", record.Id, true);
        AddLine("Visit Date", record.Date.ToString("MMMM d, yyyy"));
        AddLine("Attending Veterinarian", record.Veterinarian);
        AddLine("Owner / Client", record.ClientName);
        AddLine("Patient", client is null ? record.PetName : $"{record.PetName} ({client.Species} · {client.Breed} · {client.Sex})", true);
        if (client is not null)
        {
            AddLine("Recorded Weight", string.IsNullOrWhiteSpace(client.WeightKg) ? null : client.WeightKg);
            AddLine("Microchip / Tag #", client.MicrochipNumber);
            AddLine("Known Allergies / Alerts", string.IsNullOrWhiteSpace(client.Allergies) ? "None recorded" : client.Allergies, !string.IsNullOrWhiteSpace(client.Allergies));
        }

        document.Blocks.Add(new Paragraph(new Run("────────────────────────────────────────────")) { Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 10, 0, 10) });
        AddLine("Chief Complaint", record.ChiefComplaint);
        AddLine("Vitals & Observations", record.Vitals);
        AddLine("Clinical Assessment", record.Assessment, true);
        AddLine("Treatment Plan", record.TreatmentPlan);
        AddLine("Medications & Prescriptions", record.Prescriptions);
        AddLine("Vaccinations Administered", record.Vaccinations, true);
        AddLine("Supplies Used", record.UsedInventoryQuantity > 0 ? record.StockUsageSummary : null);
        AddLine("Follow-Up Plan", record.FollowUpPlan);
        AddLine("Home Care Instructions", record.ClientInstructions);
        AddLine("Record Status", record.Status);

        document.Blocks.Add(new Paragraph(new Run($"Prepared by {record.Veterinarian} · Keep this summary for your pet's health and vaccination history.")) { Margin = new Thickness(0, 18, 0, 0), FontStyle = FontStyles.Italic, Foreground = Brush("MutedBrush") });

        document.PageWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, $"PawCare Chart {record.PetName} ({record.Id})");
    }

    private UIElement BuildInventoryPage()
    {
        var page = new InventoryView();
        var ordered = Data.Inventory
            .OrderBy(x => x.IsExpired ? 0 : x.IsExpiringSoon ? 1 : x.Quantity <= x.ReorderLevel ? 2 : 3)
            .ThenBy(x => x.ExpiryDate ?? DateTime.MaxValue)
            .ThenBy(x => x.ItemName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var expiredCount = ordered.Count(x => x.IsExpired);
        var expiringSoonCount = ordered.Count(x => x.IsExpiringSoon);
        var lowStockCount = ordered.Count(x => x.Quantity <= x.ReorderLevel);
        var healthyCount = ordered.Count(x => x.StockStatus == "In stock");

        page.UpdateButton.Click += (_, _) => { if (page.RecordsGrid.SelectedItem is InventoryRecord record) OpenInventoryDialog(record); else ShowSelectionRequired("inventory item"); };
        page.ArchiveButton.Click += (_, _) => ArchiveSelected(Data.Inventory, page.RecordsGrid.SelectedItem as InventoryRecord, "inventory", "inventory item");
        page.AddButton.Click += (_, _) => OpenInventoryDialog();

        if (expiredCount > 0 || expiringSoonCount > 0)
        {
            page.AlertBanner.Visibility = Visibility.Visible;
            var alertInk = expiredCount > 0 ? new SolidColorBrush(Color.FromRgb(138, 38, 32)) : new SolidColorBrush(Color.FromRgb(125, 82, 16));
            page.AlertBanner.Background = expiredCount > 0 ? new SolidColorBrush(Color.FromRgb(253, 236, 234)) : new SolidColorBrush(Color.FromRgb(254, 246, 228));
            page.AlertBanner.BorderBrush = expiredCount > 0 ? new SolidColorBrush(Color.FromRgb(220, 140, 134)) : new SolidColorBrush(Color.FromRgb(224, 184, 108));
            page.AlertTitleText.Foreground = alertInk;
            page.AlertBodyText.Foreground = alertInk;
            page.AlertTitleText.Text = expiredCount > 0 ? "Expiry safety alert" : "Upcoming expiry notice";
            page.AlertBodyText.Text = (expiredCount, expiringSoonCount) switch
            {
                ( > 0, > 0) => $"{expiredCount} expired item{(expiredCount == 1 ? "" : "s")} must not be given to patients, and {expiringSoonCount} item{(expiringSoonCount == 1 ? "" : "s")} expire within 30 days. Expired batches are blocked from consultation stock deduction.",
                ( > 0, 0) => $"{expiredCount} item{(expiredCount == 1 ? "" : "s")} {(expiredCount == 1 ? "has" : "have")} passed {(expiredCount == 1 ? "its" : "their")} expiry date and {(expiredCount == 1 ? "is" : "are")} blocked from consultation stock deduction. Replace or archive expired stock.",
                _ => $"{expiringSoonCount} item{(expiringSoonCount == 1 ? "" : "s")} expire within the next 30 days. Review and restock before they expire."
            };
        }

        page.Kpi1Value.Text = ordered.Length.ToString();
        page.Kpi2Value.Text = (expiredCount + expiringSoonCount).ToString();
        page.Kpi2Sub.Text = expiredCount > 0 ? $"{expiredCount} expired · {expiringSoonCount} in 30d" : expiringSoonCount > 0 ? "Expiring within 30 days" : "No expiry alerts";
        page.Kpi3Value.Text = lowStockCount.ToString();
        page.Kpi4Value.Text = healthyCount.ToString();

        page.FilterCombo.ItemsSource = new[] { "All statuses", "Expired", "Expiring soon (30d)", "Low / out of stock", "In stock" };
        page.FilterCombo.SelectedIndex = 0;
        page.CategoryCombo.ItemsSource = new[] { "All categories", "Vaccines", "Medication", "Treatment", "Supplies", "Other" };
        page.CategoryCombo.SelectedIndex = 0;
        page.SortCombo.ItemsSource = new[] { "Urgency (expired/low first)", "Expiry (soonest)", "Quantity (lowest)", "Name (A–Z)" };
        page.SortCombo.SelectedIndex = 0;

        var view = CollectionViewSource.GetDefaultView(ordered);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => { if (page.RecordsGrid.SelectedItem is InventoryRecord record) OpenInventoryDialog(record); };
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var selected = page.FilterCombo.SelectedItem?.ToString();
            var category = page.CategoryCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();

            view.Filter = item => item is InventoryRecord record
                && (string.IsNullOrEmpty(term) || Contains(record.ItemName, term) || Contains(record.Category, term) || Contains(record.BatchNumber, term))
                && (category == "All categories" || Same(record.Category, category))
                && selected switch
                {
                    "Expired" => record.IsExpired,
                    "Expiring soon (30d)" => record.IsExpiringSoon,
                    "Low / out of stock" => record.Quantity <= record.ReorderLevel,
                    "In stock" => record.StockStatus == "In stock",
                    _ => true
                };

            if (view is ListCollectionView lcv)
            {
                lcv.CustomSort = sort switch
                {
                    "Expiry (soonest)" => Comparer<InventoryRecord>.Create((a, b) =>
                        DateTime.Compare(a.ExpiryDate ?? DateTime.MaxValue, b.ExpiryDate ?? DateTime.MaxValue)),
                    "Quantity (lowest)" => Comparer<InventoryRecord>.Create((a, b) => a.Quantity.CompareTo(b.Quantity)),
                    "Name (A–Z)" => Comparer<InventoryRecord>.Create((a, b) => string.Compare(a.ItemName, b.ItemName, StringComparison.OrdinalIgnoreCase)),
                    _ => Comparer<InventoryRecord>.Create((a, b) =>
                    {
                        int Rank(InventoryRecord x) => x.IsExpired ? 0 : x.IsExpiringSoon ? 1 : x.Quantity <= x.ReorderLevel ? 2 : 3;
                        var cmp = Rank(a).CompareTo(Rank(b));
                        return cmp != 0 ? cmp : DateTime.Compare(a.ExpiryDate ?? DateTime.MaxValue, b.ExpiryDate ?? DateTime.MaxValue);
                    })
                };
            }
            page.ResultCountText.Text = FormatFilterSummary(view, ordered.Length, "item");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.FilterCombo.SelectionChanged += (_, _) => Apply();
        page.CategoryCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.FilterCombo.SelectedIndex = 0;
            page.CategoryCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
    }


    private void OpenConsultationDialog(ConsultationRecord? existing = null)
    {
        if (!RequireSubscribed("consultations")) return;
        var visits = Data.Appointments.Where(x => Same(x.Veterinarian, _session.Name) && x.Status is not ("Cancelled" or "No-show"))
            .OrderByDescending(x => x.Date.Date == DateTime.Today).ThenBy(x => x.Date).ThenBy(x => x.Time).ToArray();
        if (visits.Length == 0) { ShowWorkflowNotice("No assigned appointments", "There are no active appointments assigned to this veterinarian. Ask the receptionist or administrator to assign a visit first."); return; }
        var labels = visits.ToDictionary(x => $"{x.Id} · {x.PetName} · {x.ClientName}", x => x);
        var selected = existing is null ? labels.Keys.First() : labels.FirstOrDefault(x => x.Value.Id == existing.AppointmentId).Key ?? labels.Keys.First();
        var initialVisit = labels[selected];

        var canDeductInventory = PageIncluded("inventory");
        var canScheduleReminder = PageIncluded("reminders");
        var patientClient = Data.Clients.FirstOrDefault(x => Same(x.Id, initialVisit.ClientId) || (Same(x.ClientName, initialVisit.ClientName) && Same(x.PetName, initialVisit.PetName)));
        var patientAlertNote = patientClient is not null && !string.IsNullOrWhiteSpace(patientClient.Allergies)
            ? $" Allergy alert for {patientClient.PetName}: {patientClient.Allergies}."
            : string.Empty;
        const string noStockOption = "(None — no stock deduction)";
        var stockMap = new Dictionary<string, InventoryRecord>(StringComparer.Ordinal);
        var stockOptions = new List<string> { noStockOption };
        var selectedStock = noStockOption;
        if (canDeductInventory)
        {
            foreach (var item in Data.Inventory
                .OrderBy(x => x.IsExpired ? 1 : 0)
                .ThenBy(x => x.ItemName, StringComparer.OrdinalIgnoreCase))
            {
                var stockLabel = item.IsExpired
                    ? $"{item.ItemName} · EXPIRED ({item.ExpiryDisplay}) — blocked [{item.Id}]"
                    : item.IsExpiringSoon
                        ? $"{item.ItemName} · {item.Quantity} {item.Unit} left · Exp {item.ExpiryDisplay} (soon) [{item.Id}]"
                        : $"{item.ItemName} · {item.Quantity} {item.Unit} left{(item.ExpiryDate.HasValue ? $" · Exp {item.ExpiryDisplay}" : string.Empty)} [{item.Id}]";
                stockMap[stockLabel] = item;
                stockOptions.Add(stockLabel);
                if (existing is not null && Same(existing.UsedInventoryItemId, item.Id))
                    selectedStock = stockLabel;
            }
        }

        var fields = new List<FieldDefinition>
        {
            new("visit", "Assigned visit", FieldKind.Choice, selected, labels.Keys.ToArray()),
            new("date", "Consultation date", FieldKind.Date, existing?.Date ?? DateTime.Today),
            new("complaint", "Chief complaint / visit reason", FieldKind.Multiline, existing?.ChiefComplaint ?? initialVisit.Notes, Required: false, SpanColumns: true),
            new("vitals", "Vitals and observations", FieldKind.Multiline, existing?.Vitals, Required: false, Help: "Weight, temperature, pulse, respiration, hydration, and behavior when clinically relevant.", SpanColumns: true),
            new("assessment", "Assessment", FieldKind.Multiline, existing?.Assessment, SpanColumns: true),
            new("plan", "Treatment plan", FieldKind.Multiline, existing?.TreatmentPlan, SpanColumns: true),
            new("prescriptions", "Medications and prescriptions", FieldKind.Multiline, existing?.Prescriptions, Required: false, SpanColumns: true),
            new("vaccinations", "Vaccinations", FieldKind.Multiline, existing?.Vaccinations, Required: false, SpanColumns: true),
            new("notes", "Medical notes", FieldKind.Multiline, existing?.MedicalNotes, Required: false, SpanColumns: true),
            new("followUp", "Follow-up plan", FieldKind.Multiline, existing?.FollowUpPlan, Required: false, Help: "Record the recommended recheck timing, monitoring, or diagnostic next step.", SpanColumns: true),
            new("instructions", "Client care instructions", FieldKind.Multiline, existing?.ClientInstructions, Required: false, Help: "Plain-language home care, warning signs, and when the owner should contact PawCare.", SpanColumns: true)
        };
        if (canDeductInventory)
        {
            fields.Add(new("inventoryItem", "Supply / vaccine used (optional)", FieldKind.Choice, selectedStock, stockOptions, Required: false,
                Help: "Automatically deducts stock from Inventory when saved. Expired items cannot be selected for patient use."));
            fields.Add(new("inventoryQty", "Quantity used", FieldKind.Number, existing?.UsedInventoryQuantity ?? 0, Required: false,
                Help: "Leave at 0 if no inventory item is deducted. Editing later adjusts stock automatically without double-deducting."));
        }
        fields.Add(new("status", "Status", FieldKind.Choice, existing?.Status ?? "In progress", ["Draft", "In progress", "Completed"]));
        if (canScheduleReminder)
        {
            fields.Add(new("autoReminder", "Schedule a 7-day follow-up email reminder for this client upon saving.", FieldKind.CheckBox, false, Required: false, SpanColumns: true));
        }

        var dialog = new RecordDialog(this, existing is null ? "Start consultation" : "Update consultation",
            (canDeductInventory
                ? "Clinical documentation and optional supply deductions are committed together in the local branch database."
                : "Clinical documentation is stored locally and queued for incremental sync after commit.") + patientAlertNote,
            fields,
            validate: values =>
            {
                var clinicalError = ValidateConsultation(values);
                if (!string.IsNullOrWhiteSpace(clinicalError)) return clinicalError;
                if (!canDeductInventory) return null;
                var qty = int.TryParse(Convert.ToString(values["inventoryQty"]), out var parsed) ? parsed : 0;
                var chosenLabel = Convert.ToString(values["inventoryItem"]) ?? noStockOption;
                stockMap.TryGetValue(chosenLabel, out var chosenItem);
                return InventoryStockService.ValidateConsultationStockUsage(chosenItem, qty, existing);
            },
            onFieldChanged: canDeductInventory
                ? (key, dlg) =>
                {
                    if (key != "inventoryItem") return;
                    var chosen = dlg.CurrentText("inventoryItem");
                    if (chosen == noStockOption)
                        dlg.SetText("inventoryQty", "0");
                    else if (dlg.CurrentText("inventoryQty") is "" or "0")
                        dlg.SetText("inventoryQty", "1");
                }
                : null);
        if (dialog.ShowModal() != true) return;
        var visit = labels[dialog.Text("visit")];
        var record = existing ?? new ConsultationRecord { Id = _store.NextId("CON", 100, Data.Consultations.Count) };
        record.AppointmentId = visit.Id; record.Date = dialog.Date("date") ?? DateTime.Today; record.ClientName = visit.ClientName; record.PetName = visit.PetName;
        record.Veterinarian = _session.Name; record.ChiefComplaint = dialog.Text("complaint"); record.Vitals = dialog.Text("vitals");
        record.Assessment = dialog.Text("assessment"); record.TreatmentPlan = dialog.Text("plan"); record.Prescriptions = dialog.Text("prescriptions");
        record.Vaccinations = dialog.Text("vaccinations"); record.MedicalNotes = dialog.Text("notes"); record.FollowUpPlan = dialog.Text("followUp");
        record.ClientInstructions = dialog.Text("instructions"); record.Status = dialog.Text("status");

        if (canDeductInventory)
        {
            var qty = dialog.Number("inventoryQty");
            stockMap.TryGetValue(dialog.Text("inventoryItem"), out var chosenItem);
            InventoryStockService.ApplyConsultationStockUsage(Data.Inventory, record, chosenItem, qty);
        }

        if (existing is null) Data.Consultations.Insert(0, record);
        if (record.Status == "Completed") visit.Status = "Completed";

        if (canScheduleReminder && dialog.Bool("autoReminder"))
        {
            var matchedClient = Data.Clients.FirstOrDefault(x => Same(x.Id, visit.ClientId) || (Same(x.ClientName, record.ClientName) && Same(x.PetName, record.PetName)));
            var followUpSummary = string.IsNullOrWhiteSpace(record.FollowUpPlan)
                ? $"7-day post-visit check-in for {record.PetName} ({record.Assessment})."
                : record.FollowUpPlan.Trim();
            Data.Reminders.Insert(0, new ReminderRecord
            {
                Id = _store.NextId("REM", 813, Data.Reminders.Count),
                ClientId = matchedClient?.Id ?? visit.ClientId,
                ClientName = record.ClientName,
                PetName = record.PetName,
                Type = string.IsNullOrWhiteSpace(record.Vaccinations) ? "Follow-up visit" : "Vaccination booster",
                Channel = "Email",
                DueDate = DateTime.Today.AddDays(7),
                Status = "Scheduled",
                Message = followUpSummary
            });
        }

        var activityDetail = canDeductInventory && record.UsedInventoryQuantity > 0
            ? $"{record.PetName} · {record.Status} · Used {record.StockUsageSummary}"
            : $"{record.PetName} · {record.Status}";
        PersistAndRefresh("consultations", "medical", existing is null ? "Consultation started" : "Consultation updated", activityDetail);
    }

    private static string? ValidateConsultation(IReadOnlyDictionary<string, object?> values)
    {
        if (values["status"]?.ToString() != "Completed") return null;
        if (string.IsNullOrWhiteSpace(values["assessment"]?.ToString())) return "Complete the assessment before signing this consultation as completed.";
        if (string.IsNullOrWhiteSpace(values["plan"]?.ToString())) return "Complete the treatment plan before signing this consultation as completed.";
        if (string.IsNullOrWhiteSpace(values["instructions"]?.ToString())) return "Add client care instructions before signing this consultation as completed.";
        return null;
    }

    private void OpenInventoryDialog(InventoryRecord? existing = null)
    {
        if (!RequireSubscribed("inventory")) return;
        var dialog = new RecordDialog(this, existing is null ? "Add inventory item" : "Update inventory item",
            "Track batch numbers, expiry dates, and stock counts in the local branch database.",
            [
                new("item", "Item name", Value: existing?.ItemName),
                new("category", "Category", FieldKind.Choice, existing?.Category ?? "Treatment", ["Vaccines", "Medication", "Treatment", "Supplies", "Other"]),
                new("batch", "Batch / lot number", Value: existing?.BatchNumber, Required: false, Help: "Optional manufacturer batch or lot code for recall and expiry tracking."),
                new("expiry", "Expiry date", FieldKind.Date, existing?.ExpiryDate, Required: false, Help: "Leave blank for non-perishable items. Expired items are blocked from clinical use."),
                new("quantity", "Quantity", FieldKind.Number, existing?.Quantity ?? 0),
                new("reorder", "Reorder level", FieldKind.Number, existing?.ReorderLevel ?? 5),
                new("unit", "Unit", Value: existing?.Unit ?? "units")
            ],
            validate: values =>
            {
                var qty = int.TryParse(Convert.ToString(values["quantity"]), out var q) ? q : -1;
                var reorder = int.TryParse(Convert.ToString(values["reorder"]), out var r) ? r : -1;
                if (qty < 0 || reorder < 0) return "Quantity and reorder level cannot be negative.";
                return null;
            });
        if (dialog.ShowModal() != true) return;
        var record = existing ?? new InventoryRecord { Id = _store.NextId("INV", 100, Data.Inventory.Count) };
        record.ItemName = dialog.Text("item"); record.Category = dialog.Text("category");
        record.BatchNumber = dialog.Text("batch"); record.ExpiryDate = dialog.Date("expiry");
        record.Quantity = dialog.Number("quantity"); record.ReorderLevel = dialog.Number("reorder");
        record.Unit = dialog.Text("unit"); record.UpdatedUtc = DateTime.UtcNow;
        if (existing is null) Data.Inventory.Insert(0, record);
        var detail = record.ExpiryDate.HasValue
            ? $"{record.ItemName} · {record.Quantity} {record.Unit} · Exp {record.ExpiryDisplay}"
            : $"{record.ItemName} · {record.Quantity} {record.Unit}";
        PersistAndRefresh("inventory", "inventory", existing is null ? "Inventory item added" : "Inventory updated", detail);
    }

}
