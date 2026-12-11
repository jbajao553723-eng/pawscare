using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private UIElement BuildBillingPage()
    {
        var page = new BillingView();
        var hasPromotions = _enabledFeatures.HasFlag(SubscriptionFeatures.Promotions);
        var ordered = Data.Billing
            .OrderByDescending(x => x.Date)
            .ThenByDescending(x => x.CreatedUtc)
            .ToArray();

        page.SubtitleText.Text = hasPromotions
            ? "Record clinic checkouts, apply active approved promo codes automatically, update client retention, and print receipts."
            : "Record clinic checkouts, track paid and unpaid balances, update client retention, and print receipts.";

        page.SubtotalColumn.Visibility = hasPromotions ? Visibility.Visible : Visibility.Collapsed;
        page.PromoColumn.Visibility = hasPromotions ? Visibility.Visible : Visibility.Collapsed;
        page.PromoFilterGroup.Visibility = hasPromotions ? Visibility.Visible : Visibility.Collapsed;
        page.SearchBox.ToolTip = hasPromotions
            ? "Search invoice ID, client, pet, service, or promo code"
            : "Search invoice ID, client, pet, service, or payment method";

        page.PoliciesButton.Click += (_, _) => OpenClinicPoliciesDialog();
        page.PrintReceiptButton.Click += (_, _) => { if (page.RecordsGrid.SelectedItem is BillingRecord record) PrintBillingReceipt(record); else ShowSelectionRequired("billing transaction"); };
        page.UpdateButton.Click += (_, _) => { if (page.RecordsGrid.SelectedItem is BillingRecord record) OpenBillingDialog(record); else ShowSelectionRequired("billing transaction"); };
        page.RefundButton.Click += (_, _) => OpenRefundOrVoidBillingDialog(page.RecordsGrid.SelectedItem as BillingRecord);
        page.ArchiveButton.Click += (_, _) => ArchiveSelected(Data.Billing, page.RecordsGrid.SelectedItem as BillingRecord, "billing", "billing transaction");
        page.ArchivedButton.Click += (_, _) => OpenArchivedBilling();
        page.NewBillButton.Click += (_, _) => OpenBillingDialog();

        var paidBills = ordered.Where(x => x.PaymentStatus is "Paid" or "Partial").ToArray();
        var totalCollected = paidBills.Sum(x => x.NetCollectedAmount);
        var todayCollected = paidBills.Where(x => x.Date.Date == DateTime.Today).Sum(x => x.NetCollectedAmount);
        var averageBill = paidBills.Length == 0 ? 0m : totalCollected / paidBills.Length;
        var promoBills = paidBills.Where(x => !string.IsNullOrWhiteSpace(x.PromotionId) || x.DiscountAmount > 0).ToArray();
        var totalDiscounts = promoBills.Sum(x => x.DiscountAmount);
        var unpaidBills = ordered.Where(x => x.PaymentStatus == "Unpaid").ToArray();
        var unpaidTotal = unpaidBills.Sum(x => x.FinalAmount);
        var refundedCount = ordered.Count(x => x.PaymentStatus == "Refunded");

        page.Kpi1Value.Text = $"₱{totalCollected:N2}";
        page.Kpi1Sub.Text = refundedCount > 0
            ? $"{paidBills.Length} paid · {refundedCount} refunded"
            : $"{paidBills.Length} paid / partial bill{(paidBills.Length == 1 ? "" : "s")}";
        page.Kpi2Value.Text = $"₱{todayCollected:N2}";
        page.Kpi2Sub.Text = DateTime.Today.ToString("MMM d, yyyy");
        if (hasPromotions)
        {
            page.Kpi3Value.Text = $"₱{totalDiscounts:N2}";
            page.Kpi3Label.Text = "Promo savings given";
            page.Kpi3Sub.Text = $"{promoBills.Length} promo bill{(promoBills.Length == 1 ? "" : "s")} redeemed";
        }
        else
        {
            page.Kpi3Value.Text = $"₱{averageBill:N2}";
            page.Kpi3Label.Text = "Average paid bill";
            page.Kpi3Sub.Text = "Per completed visit";
        }
        page.Kpi4Value.Text = $"₱{unpaidTotal:N2}";
        page.Kpi4Sub.Text = $"{unpaidBills.Length} unpaid bill{(unpaidBills.Length == 1 ? "" : "s")}";

        page.StatusCombo.ItemsSource = new[] { "All statuses", "Paid", "Unpaid", "Partial", "Refunded", "Voided" };
        page.StatusCombo.SelectedIndex = 0;
        page.MethodCombo.ItemsSource = new[] { "All methods", "Cash", "GCash", "Card", "Bank transfer" };
        page.MethodCombo.SelectedIndex = 0;
        page.DateRangeCombo.ItemsSource = new[] { "All dates", "Today", "Last 7 days", "Last 30 days", "This month" };
        page.DateRangeCombo.SelectedIndex = 0;
        page.PromoCombo.ItemsSource = new[] { "All bills", "With promo applied", "No promo" };
        page.PromoCombo.SelectedIndex = 0;
        page.SortCombo.ItemsSource = new[] { "Date (newest)", "Date (oldest)", "Total (highest)", "Total (lowest)", "Client (A–Z)", "Status" };
        page.SortCombo.SelectedIndex = 0;

        var view = CollectionViewSource.GetDefaultView(ordered);
        page.RecordsGrid.ItemsSource = view;
        page.RecordsGrid.MouseDoubleClick += (_, _) => { if (page.RecordsGrid.SelectedItem is BillingRecord record) OpenBillingDialog(record); };
        void Apply()
        {
            var term = page.SearchBox.Text.Trim();
            var status = page.StatusCombo.SelectedItem?.ToString();
            var method = page.MethodCombo.SelectedItem?.ToString();
            var range = page.DateRangeCombo.SelectedItem?.ToString();
            var promoMode = page.PromoCombo.SelectedItem?.ToString();
            var sort = page.SortCombo.SelectedItem?.ToString();
            var today = DateTime.Today;

            view.Filter = item => item is BillingRecord record
                && (string.IsNullOrEmpty(term) || Contains(record.Id, term) || Contains(record.ClientName, term) || Contains(record.PetName, term) || Contains(record.Service, term) || (hasPromotions && Contains(record.PromotionCode, term)) || Contains(record.PaymentMethod, term) || Contains(record.RefundReason, term))
                && (status == "All statuses" || record.PaymentStatus == status)
                && (method == "All methods" || Same(record.PaymentMethod, method))
                && range switch
                {
                    "Today" => record.Date.Date == today,
                    "Last 7 days" => record.Date.Date >= today.AddDays(-7),
                    "Last 30 days" => record.Date.Date >= today.AddDays(-30),
                    "This month" => record.Date.Year == today.Year && record.Date.Month == today.Month,
                    _ => true
                }
                && (!hasPromotions || promoMode switch
                {
                    "With promo applied" => !string.IsNullOrWhiteSpace(record.PromotionCode) || record.DiscountAmount > 0,
                    "No promo" => string.IsNullOrWhiteSpace(record.PromotionCode) && record.DiscountAmount == 0,
                    _ => true
                });

            switch (sort)
            {
                case "Date (oldest)":
                    ApplyViewSort(view, (nameof(BillingRecord.Date), System.ComponentModel.ListSortDirection.Ascending));
                    break;
                case "Total (highest)":
                    ApplyViewSort(view, (nameof(BillingRecord.FinalAmount), System.ComponentModel.ListSortDirection.Descending));
                    break;
                case "Total (lowest)":
                    ApplyViewSort(view, (nameof(BillingRecord.FinalAmount), System.ComponentModel.ListSortDirection.Ascending));
                    break;
                case "Client (A–Z)":
                    ApplyViewSort(view, (nameof(BillingRecord.ClientName), System.ComponentModel.ListSortDirection.Ascending));
                    break;
                case "Status":
                    ApplyViewSort(view, (nameof(BillingRecord.PaymentStatus), System.ComponentModel.ListSortDirection.Ascending), (nameof(BillingRecord.Date), System.ComponentModel.ListSortDirection.Descending));
                    break;
                default:
                    ApplyViewSort(view, (nameof(BillingRecord.Date), System.ComponentModel.ListSortDirection.Descending), (nameof(BillingRecord.CreatedUtc), System.ComponentModel.ListSortDirection.Descending));
                    break;
            }
            page.ResultCountText.Text = FormatFilterSummary(view, ordered.Length, "invoice");
        }
        page.SearchBox.TextChanged += (_, _) => Apply();
        page.StatusCombo.SelectionChanged += (_, _) => Apply();
        page.MethodCombo.SelectionChanged += (_, _) => Apply();
        page.DateRangeCombo.SelectionChanged += (_, _) => Apply();
        page.PromoCombo.SelectionChanged += (_, _) => Apply();
        page.SortCombo.SelectionChanged += (_, _) => Apply();
        page.ClearFiltersButton.Click += (_, _) =>
        {
            page.SearchBox.Text = string.Empty;
            page.StatusCombo.SelectedIndex = 0;
            page.MethodCombo.SelectedIndex = 0;
            page.DateRangeCombo.SelectedIndex = 0;
            page.PromoCombo.SelectedIndex = 0;
            page.SortCombo.SelectedIndex = 0;
            Apply();
        };
        Apply();
        return page;
    }

    private void OpenBillingDialog(BillingRecord? existing = null, AppointmentRecord? preselectedAppointment = null)
    {
        if (!RequireSubscribed("billing")) return;
        if (_session.Role is not (UserRole.Receptionist or UserRole.Manager or UserRole.Admin)) return;
        if (Data.Clients.Count == 0)
        {
            MessageBox.Show(this, "Add a client and patient profile before creating a billing transaction.", "Client profile needed", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var hasPromotions = _enabledFeatures.HasFlag(SubscriptionFeatures.Promotions);
        const string noAppointmentOption = "(Walk-in / no linked appointment)";
        var appointmentMap = new Dictionary<string, AppointmentRecord>(StringComparer.Ordinal);
        var appointmentOptions = new List<string> { noAppointmentOption };
        var selectedAppointment = noAppointmentOption;
        var targetAppointmentId = existing?.AppointmentId ?? preselectedAppointment?.Id ?? string.Empty;
        foreach (var appt in Data.Appointments.Where(x => x.Status is not ("Cancelled" or "No-show")).OrderByDescending(x => x.Date).ThenBy(x => x.Time))
        {
            var label = $"{appt.Id} · {appt.Date:MMM d} · {appt.ClientName} — {appt.PetName} ({appt.Service})";
            if (!appointmentMap.ContainsKey(label))
            {
                appointmentMap[label] = appt;
                appointmentOptions.Add(label);
                if (!string.IsNullOrWhiteSpace(targetAppointmentId) && Same(targetAppointmentId, appt.Id))
                    selectedAppointment = label;
            }
        }

        var clientMap = Data.Clients.ToDictionary(x => $"{x.ClientName} — {x.PetName} ({x.Id})", x => x, StringComparer.Ordinal);
        var selectedClient = existing is not null
            ? clientMap.FirstOrDefault(x => Same(x.Value.Id, existing.ClientId) || Same(x.Value.ClientName, existing.ClientName)).Key ?? clientMap.Keys.First()
            : preselectedAppointment is not null
                ? clientMap.FirstOrDefault(x => Same(x.Value.Id, preselectedAppointment.ClientId) || (Same(x.Value.ClientName, preselectedAppointment.ClientName) && Same(x.Value.PetName, preselectedAppointment.PetName))).Key ?? clientMap.Keys.First()
                : clientMap.Keys.First();

        var serviceOptions = BillingWorkflowService.ServiceCatalog.Keys
            .Append(existing?.Service ?? string.Empty)
            .Append(preselectedAppointment?.Service ?? string.Empty)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var selectedService = existing?.Service is { Length: > 0 } svc
            ? svc
            : preselectedAppointment?.Service is { Length: > 0 } apptSvc
                ? apptSvc
                : serviceOptions[0];
        var initialSubtotal = existing?.SubtotalAmount ?? BillingWorkflowService.DefaultPriceForService(selectedService);

        const string noPromoOption = "(No promo applied)";
        var promoMap = new Dictionary<string, PromotionRecord>(StringComparer.Ordinal);
        var promoOptions = new List<string> { noPromoOption };
        var selectedPromoLabel = noPromoOption;
        if (hasPromotions)
        {
            var billDate = existing?.Date ?? DateTime.Today;
            foreach (var promo in Data.Promotions
                .Where(x => PromotionWorkflowService.CanDeliver(x, billDate) || (existing is not null && Same(existing.PromotionId, x.Id)))
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var label = $"{promo.Code} · {promo.Name} ({promo.OfferValue})";
                if (!promoMap.ContainsKey(label))
                {
                    promoMap[label] = promo;
                    promoOptions.Add(label);
                    if (existing is not null && Same(existing.PromotionId, promo.Id))
                        selectedPromoLabel = label;
                }
            }
        }

        var fields = new List<FieldDefinition>
        {
            new("appointment", "Linked appointment (optional auto-fill)", FieldKind.Choice, selectedAppointment, appointmentOptions, Required: false,
                Help: "Pick a booked visit to auto-fill client, pet, service, and standard clinic price.", SpanColumns: true),
            new("client", "Client & patient", FieldKind.Choice, selectedClient, clientMap.Keys.ToArray()),
            new("date", "Billing date", FieldKind.Date, existing?.Date ?? DateTime.Today),
            new("service", "Service", FieldKind.Choice, selectedService, serviceOptions),
            new("subtotal", hasPromotions ? "Subtotal (₱)" : "Amount (₱)", FieldKind.Text, initialSubtotal.ToString("0.00", CultureInfo.InvariantCulture),
                Help: hasPromotions ? "Standard service fee before any promo discount." : "Standard clinic fee for this visit.")
        };
        if (hasPromotions)
        {
            fields.Add(new("promotion", "Active promotion (optional)", FieldKind.Choice, selectedPromoLabel, promoOptions, Required: false,
                Help: "Only approved active promos appear here. Redeeming a promo on a paid bill automatically updates campaign claims & conversion."));
            fields.Add(new("discount", "Discount amount (₱)", FieldKind.Text, (existing?.DiscountAmount ?? 0m).ToString("0.00", CultureInfo.InvariantCulture), Required: false,
                Help: "Auto-calculated when you choose a promo above (or enter 0.00 for no discount)."));
        }
        fields.Add(new("method", "Payment method", FieldKind.Choice, existing?.PaymentMethod ?? "Cash", ["Cash", "GCash", "Card", "Bank transfer"]));
        fields.Add(new("status", "Payment status", FieldKind.Choice, existing?.PaymentStatus ?? "Paid", ["Paid", "Unpaid", "Partial", "Voided"]));
        fields.Add(new("description", "Itemized description", FieldKind.Text, existing?.Description ?? selectedService, Required: false, SpanColumns: true));
        fields.Add(new("notes", "Billing notes", FieldKind.Multiline, existing?.Notes, Required: false, SpanColumns: true));

        static bool TryParsePeso(object? raw, out decimal value)
        {
            var text = (Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty).Replace("₱", string.Empty).Replace(",", string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text)) { value = 0m; return true; }
            return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
        }

        var dialog = new RecordDialog(this,
            existing is null ? "New billing transaction" : $"Update invoice {existing.Id}",
            hasPromotions
                ? "Checkout saves to SQL Server, applies approved promo discounts, updates promo claims, and updates client retention."
                : "Checkout saves to SQL Server and updates client retention and appointment completion.",
            fields,
            confirmLabel: existing is null ? "Record payment" : "Save invoice",
            validate: values =>
            {
                if (!TryParsePeso(values["subtotal"], out var sub))
                    return hasPromotions ? "Enter a valid peso amount for Subtotal (for example, 1200.00)." : "Enter a valid peso amount (for example, 1200.00).";
                var disc = 0m;
                if (hasPromotions && !TryParsePeso(values["discount"], out disc))
                    return "Enter a valid peso amount for Discount (for example, 240.00).";
                PromotionRecord? chosenPromo = null;
                if (hasPromotions && values.TryGetValue("promotion", out var promoObj))
                    promoMap.TryGetValue(Convert.ToString(promoObj) ?? noPromoOption, out chosenPromo);
                var status = Convert.ToString(values["status"]) ?? "Paid";
                var dt = values["date"] as DateTime? ?? DateTime.Today;
                return BillingWorkflowService.ValidateBilling(sub, disc, chosenPromo, status, existing, dt);
            },
            onFieldChanged: (key, dlg) =>
            {
                void RecalculatePromoDiscount()
                {
                    if (!hasPromotions) return;
                    if (!TryParsePeso(dlg.CurrentText("subtotal"), out var currentSub)) return;
                    if (promoMap.TryGetValue(dlg.CurrentText("promotion"), out var promo))
                        dlg.SetText("discount", BillingWorkflowService.CalculateDiscount(currentSub, promo.OfferValue).ToString("0.00", CultureInfo.InvariantCulture));
                    else
                        dlg.SetText("discount", "0.00");
                }

                if (key == "appointment" && appointmentMap.TryGetValue(dlg.CurrentText("appointment"), out var appt))
                {
                    var matchedClient = clientMap.FirstOrDefault(x => Same(x.Value.Id, appt.ClientId) || Same(x.Value.ClientName, appt.ClientName)).Key;
                    if (matchedClient is not null) dlg.SetChoice("client", matchedClient);
                    if (!string.IsNullOrWhiteSpace(appt.Service))
                    {
                        dlg.SetChoice("service", appt.Service);
                        dlg.SetText("description", appt.Service);
                        dlg.SetText("subtotal", BillingWorkflowService.DefaultPriceForService(appt.Service).ToString("0.00", CultureInfo.InvariantCulture));
                        RecalculatePromoDiscount();
                    }
                }
                else if (key == "service")
                {
                    var svc = dlg.CurrentText("service");
                    if (!string.IsNullOrWhiteSpace(svc))
                    {
                        dlg.SetText("subtotal", BillingWorkflowService.DefaultPriceForService(svc).ToString("0.00", CultureInfo.InvariantCulture));
                        dlg.SetText("description", svc);
                        RecalculatePromoDiscount();
                    }
                }
                else if (key == "promotion")
                {
                    RecalculatePromoDiscount();
                }
            });

        if (dialog.ShowModal() != true) return;

        var client = clientMap[dialog.Text("client")];
        appointmentMap.TryGetValue(dialog.Text("appointment"), out var linkedAppt);
        if (existing is null && linkedAppt is not null)
        {
            var duplicatePaid = Data.Billing.FirstOrDefault(x => Same(x.AppointmentId, linkedAppt.Id) && x.PaymentStatus is "Paid" or "Partial");
            if (duplicatePaid is not null && MessageBox.Show(this,
                $"Appointment {linkedAppt.Id} already has a {duplicatePaid.PaymentStatus.ToLowerInvariant()} bill ({duplicatePaid.Id} for {duplicatePaid.FinalDisplay}).\n\nCreate another invoice for this visit anyway?",
                "Appointment already billed", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
        }
        PromotionRecord? selectedPromo = null;
        if (hasPromotions)
            promoMap.TryGetValue(dialog.Text("promotion"), out selectedPromo);

        TryParsePeso(dialog.Text("subtotal"), out var subtotal);
        var discount = 0m;
        if (hasPromotions)
            TryParsePeso(dialog.Text("discount"), out discount);

        var record = existing ?? new BillingRecord { Id = _store.NextId("BIL", 1001, Data.Billing.Count), CreatedUtc = DateTime.UtcNow };
        record.Date = dialog.Date("date") ?? DateTime.Today;
        record.ClientId = client.Id;
        record.ClientName = client.ClientName;
        record.PetName = client.PetName;
        record.AppointmentId = linkedAppt?.Id ?? string.Empty;
        record.Service = dialog.Text("service");
        record.Description = string.IsNullOrWhiteSpace(dialog.Text("description")) ? record.Service : dialog.Text("description");
        record.SubtotalAmount = Math.Round(subtotal, 2, MidpointRounding.AwayFromZero);
        record.DiscountAmount = Math.Round(discount, 2, MidpointRounding.AwayFromZero);
        record.PaymentMethod = dialog.Text("method");
        record.PaymentStatus = dialog.Text("status");
        record.HandledBy = _session.Name;
        record.Notes = dialog.Text("notes");

        BillingWorkflowService.ApplyBillingTransaction(Data, record, selectedPromo);
        if (existing is null) Data.Billing.Insert(0, record);

        var detail = string.IsNullOrWhiteSpace(record.PromotionCode)
            ? $"{record.ClientPatient} · {record.FinalDisplay} ({record.PaymentStatus})"
            : $"{record.ClientPatient} · {record.FinalDisplay} · Promo {record.PromotionCode} ({record.PaymentStatus})";
        PersistAndRefresh("billing", "₱", existing is null ? "Billing transaction recorded" : "Billing transaction updated", detail);
    }

    private void PrintBillingReceipt(BillingRecord bill)
    {
        if (!RequireSubscribed("billing")) return;
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;

        var document = new FlowDocument
        {
            PagePadding = new Thickness(48),
            FontSize = 11,
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont")
        };
        document.Blocks.Add(new Paragraph(new Run("PawCare Veterinary Clinic")) { FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("ForestDarkBrush"), Margin = new Thickness(0, 0, 0, 2) });
        document.Blocks.Add(new Paragraph(new Run($"{_session.TenantName} · Official Clinic Receipt")) { Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 0, 0, 14) });

        void AddLine(string label, string value, bool bold = false)
        {
            var p = new Paragraph { Margin = new Thickness(0, 3, 0, 3) };
            p.Inlines.Add(new Run(label + ": ") { FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush") });
            p.Inlines.Add(new Run(value) { FontWeight = bold ? FontWeights.Bold : FontWeights.Normal });
            document.Blocks.Add(p);
        }

        AddLine("Invoice #", bill.Id, true);
        AddLine("Date", bill.DateDisplay);
        AddLine("Client & Patient", bill.ClientPatient);
        if (!string.IsNullOrWhiteSpace(bill.AppointmentId))
            AddLine("Appointment Ref", bill.AppointmentId);
        AddLine("Service", bill.Service);
        if (!string.IsNullOrWhiteSpace(bill.Description) && !Same(bill.Description, bill.Service))
            AddLine("Details", bill.Description);
        var hasPromotions = _enabledFeatures.HasFlag(SubscriptionFeatures.Promotions);
        document.Blocks.Add(new Paragraph(new Run("────────────────────────────────────────")) { Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 8, 0, 8) });
        if (hasPromotions && (!string.IsNullOrWhiteSpace(bill.PromotionCode) || bill.DiscountAmount > 0))
        {
            AddLine("Subtotal", bill.SubtotalDisplay);
            AddLine("Promotion / Discount", string.IsNullOrWhiteSpace(bill.PromotionCode) ? bill.DiscountDisplay : $"{bill.PromotionCode} ({bill.PromotionName}) · {bill.DiscountDisplay}");
        }
        AddLine("Total Amount", bill.FinalDisplay, true);
        AddLine("Payment Method", bill.PaymentMethod);
        AddLine("Payment Status", bill.PaymentStatus, true);
        if (bill.PaymentStatus is "Refunded" or "Voided")
        {
            if (bill.RefundedAmount > 0)
                AddLine("Refunded Amount", $"₱{bill.RefundedAmount:N2}", true);
            if (!string.IsNullOrWhiteSpace(bill.RefundReason))
                AddLine("Refund / Void Reason", bill.RefundReason);
            if (!string.IsNullOrWhiteSpace(bill.RefundedBy))
                AddLine("Approved By", bill.RefundedBy);
        }
        AddLine("Handled By", string.IsNullOrWhiteSpace(bill.HandledBy) ? _session.Name : bill.HandledBy);
        if (!string.IsNullOrWhiteSpace(bill.Notes))
            AddLine("Notes", bill.Notes);
        document.Blocks.Add(new Paragraph(new Run("Thank you for trusting PawCare with your pet's health!")) { Margin = new Thickness(0, 18, 0, 0), FontStyle = FontStyles.Italic, Foreground = Brush("MutedBrush") });

        document.PageWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, $"PawCare Receipt {bill.Id}");
    }

    private void OpenArchivedBilling()
    {
        if (!RequireSubscribed("billing")) return;
        var archived = _recordController.GetArchivedBilling();
        if (archived.Count == 0)
        {
            ShowWorkflowNotice("No archived bills", "Archived billing transactions will appear here and can be restored to active invoices.");
            return;
        }

        var labels = archived.ToDictionary(
            x => $"{x.Id} · {x.DateDisplay} · {x.ClientPatient} · {x.FinalDisplay} ({x.PaymentStatus})",
            x => x,
            StringComparer.Ordinal);
        var dialog = new RecordDialog(this, "Archived billing transactions",
            "Choose an archived invoice to restore to Billing & payments. Its original amounts and promo link will be preserved.",
            [
                new("bill", "Invoice", FieldKind.Choice, labels.Keys.First(), labels.Keys.ToArray(),
                    Help: $"{archived.Count} archived {(archived.Count == 1 ? "invoice" : "invoices")} in this branch.", SpanColumns: true),
                new("result", "Restore behavior", FieldKind.ReadOnly,
                    "Returns the invoice to Billing & payments and refreshes client retention totals.", SpanColumns: true)
            ], "Restore invoice");
        if (dialog.ShowModal() != true) return;

        var record = labels[dialog.Text("bill")];
        Data.Billing.Insert(0, record);
        PersistAndRefresh("billing", "₱", "Billing transaction restored", $"{record.Id} · {record.ClientPatient}");
    }
}
