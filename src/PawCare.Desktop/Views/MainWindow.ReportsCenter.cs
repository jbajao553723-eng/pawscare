using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

internal sealed record PromotionBiReportRow(
    string Campaign,
    string Code,
    string Audience,
    string Channel,
    DateTime StartDate,
    string Period,
    string Approval,
    string Status,
    int Reach,
    int Claims,
    string Conversion);

internal sealed record OperationalBiReportRow(
    string Metric,
    string Actual,
    string Goal,
    string Status,
    string Records,
    string Meaning);

internal sealed record ServiceBiReportRow(
    string Service,
    int TotalVisits,
    int Completed,
    int Upcoming,
    int Cancelled,
    string CompletionRate);

internal sealed record ExperienceBiReportRow(
    string Area,
    string Category,
    int Total,
    int OpenCount,
    string ScoreSummary,
    string HealthStatus);

public partial class MainWindow
{
    private UIElement BuildBiReportsView(bool includesPromotions)
    {
        var today = DateTime.Today;
        var retention = _biController.GetClientRetention(Data, today);
        var kpis = _biController.GetKpis(Data, _enabledFeatures, today);

        var activeExportName = "clinic-overview";
        Func<(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows)> activeExporter = () => ([], []);

        var root = new StackPanel();
        root.Children.Add(PageHeader("Clinic reports center",
            "Explore plain-English summaries for client retention, clinic services, feedback, and campaigns, then export or print.",
            ActionButton("Export current tab CSV", (_, _) =>
            {
                var (headers, rows) = activeExporter();
                ExportTableReportCsv(activeExportName, headers, rows);
            }, false),
            ActionButton("Export full BI CSV", (_, _) => ExportReport(), false),
            ActionButton("Print full report", (_, _) => PrintReport())));

        var completedVisits = Data.Appointments.Count(x => x.Status == "Completed");
        var upcomingVisits = Data.Appointments.Count(x => x.Status != "Cancelled" && x.Date.Date >= today);
        var avgRating = Data.Feedback.Count == 0 ? 0 : Data.Feedback.Average(x => x.Rating);
        var openCases = Data.Feedback.Count(x => x.Status is "Open" or "Escalated");
        var totalReach = Data.Promotions.Sum(x => x.Reach);
        var totalClaims = Data.Promotions.Sum(x => x.Claims);
        var promoRate = totalReach == 0 ? 0 : totalClaims * 100d / totalReach;
        var resolvedInquiries = Data.Inquiries.Count(x => x.Status is "Resolved" or "Closed");
        var openInquiries = Data.Inquiries.Count - resolvedInquiries;
        var inquiryRate = Data.Inquiries.Count == 0 ? 0 : resolvedInquiries * 100d / Data.Inquiries.Count;

        root.Children.Add(Metrics(
            MetricCard("clients", $"{retention.RetentionRate:0}%", "Client retention",
                $"{retention.ReturningRegulars} regulars · {retention.DueForReturn} due (90+d)", Brush("SageSoftBrush")),
            MetricCard("calendar", Data.Appointments.Count.ToString(), "Total appointments",
                $"{completedVisits} completed · {upcomingVisits} upcoming", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("heart", Data.Feedback.Count == 0 ? "—" : $"{avgRating:0.0}/5", "Client happiness",
                $"{Data.Feedback.Count} review{(Data.Feedback.Count == 1 ? "" : "s")} · {openCases} open", Brush("GoldSoftBrush")),
            includesPromotions
                ? MetricCard("promotion", totalClaims.ToString("N0"), "Promo claims",
                    $"{promoRate:0.0}% claimed of {totalReach:N0} sent", new SolidColorBrush(Color.FromRgb(248, 233, 231)))
                : MetricCard("message", $"{inquiryRate:0}%", "Inquiries answered",
                    $"{openInquiries} still waiting for reply", new SolidColorBrush(Color.FromRgb(248, 233, 231)))));

        // Build each report sub-view with its own live CSV exporter
        var tabs = new List<(string Label, string ExportSlug, UIElement Content, Func<(IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<string>>)> Exporter)>();

        // 1. Overview & KPIs
        {
            var kpiRows = kpis.Select(x => new OperationalBiReportRow(
                x.Name,
                x.DisplayValue,
                x.TargetDisplay,
                x.Status switch
                {
                    BusinessKpiStatus.OnTrack => "On track",
                    BusinessKpiStatus.Watch => "Watch",
                    BusinessKpiStatus.NeedsAttention => "Needs action",
                    _ => "No data"
                },
                x.SampleSize.ToString("N0"),
                x.Formula)).ToArray();
            var kpiView = CollectionViewSource.GetDefaultView(kpiRows);
            var kpiSearch = new TextBox { ToolTip = "Search metric name or explanation", Width = 280, Style = (Style)Application.Current.FindResource("FieldTextBox") };
            var kpiFilter = ChoiceFilter(["All statuses", "On track", "Watch", "Needs action", "No data"]);
            kpiFilter.Width = 155;
            kpiFilter.Margin = new Thickness(10, 0, 0, 0);
            void ApplyKpiFilter()
            {
                var term = kpiSearch.Text.Trim();
                var chosen = kpiFilter.SelectedItem?.ToString();
                kpiView.Filter = item => item is OperationalBiReportRow row
                    && (string.IsNullOrEmpty(term) || Contains(row.Metric, term) || Contains(row.Meaning, term))
                    && (chosen == "All statuses" || row.Status == chosen);
            }
            kpiSearch.TextChanged += (_, _) => ApplyKpiFilter();
            kpiFilter.SelectionChanged += (_, _) => ApplyKpiFilter();

            var panel = new StackPanel();
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            bar.Children.Add(kpiSearch);
            bar.Children.Add(kpiFilter);
            panel.Children.Add(bar);
            panel.Children.Add(Panel(Table(kpiView,
                Column("METRIC", nameof(OperationalBiReportRow.Metric), 190),
                Column("ACTUAL", nameof(OperationalBiReportRow.Actual), 95),
                Column("GOAL", nameof(OperationalBiReportRow.Goal), 95),
                Column("STATUS", nameof(OperationalBiReportRow.Status), 110),
                Column("RECORDS", nameof(OperationalBiReportRow.Records), 85),
                Column("WHAT IT MEANS", nameof(OperationalBiReportRow.Meaning), 340)), new Thickness(0)));

            tabs.Add(("Overview & KPIs", "kpi-overview", panel, () =>
            {
                var visible = kpiView.Cast<OperationalBiReportRow>().ToArray();
                return (["Metric", "Actual", "Goal", "Status", "Records", "What It Means"],
                    visible.Select(r => (IReadOnlyList<string>)[r.Metric, r.Actual, r.Goal, r.Status, r.Records, r.Meaning]).ToArray());
            }));
        }

        // 2. Client Retention Report
        {
            var retRows = retention.Rows.ToArray();
            var retView = CollectionViewSource.GetDefaultView(retRows);
            var retSearch = new TextBox { ToolTip = "Search client name, pet name, or contact", Width = 280, Style = (Style)Application.Current.FindResource("FieldTextBox") };
            var retFilter = ChoiceFilter(["All clients", "Returning regular", "Recent single visit", "Due for return (90+d)", "Never visited yet"]);
            retFilter.Width = 185;
            retFilter.Margin = new Thickness(10, 0, 0, 0);
            var retSummaryText = Text(string.Empty, 9.5, Brush("ForestDarkBrush"), FontWeights.SemiBold);
            void UpdateRetSummary()
            {
                var count = retView.Cast<ClientRetentionRow>().Count();
                retSummaryText.Text = $"Showing {count} of {retRows.Length} registered pet owner{(retRows.Length == 1 ? "" : "s")} · {retention.ReturningRegulars} returning regular{(retention.ReturningRegulars == 1 ? "" : "s")} · {retention.DueForReturn} overdue (90+ days) · {retention.NeverVisited} never visited yet";
            }
            void ApplyRetFilter()
            {
                var term = retSearch.Text.Trim();
                var chosen = retFilter.SelectedItem?.ToString();
                retView.Filter = item => item is ClientRetentionRow row
                    && (string.IsNullOrEmpty(term) || Contains(row.ClientName, term) || Contains(row.PetName, term) || Contains(row.Contact, term))
                    && (chosen == "All clients" || row.Status == chosen);
                UpdateRetSummary();
            }
            retSearch.TextChanged += (_, _) => ApplyRetFilter();
            retFilter.SelectionChanged += (_, _) => ApplyRetFilter();
            UpdateRetSummary();

            var panel = new StackPanel();
            panel.Children.Add(new Border
            {
                Background = Brush("GoldSoftBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = retSummaryText
            });
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            bar.Children.Add(retSearch);
            bar.Children.Add(retFilter);
            panel.Children.Add(bar);
            panel.Children.Add(Panel(Table(retView,
                Column("CLIENT", nameof(ClientRetentionRow.ClientName), 145),
                Column("PATIENT", nameof(ClientRetentionRow.PetName), 95),
                Column("RETENTION STATUS", nameof(ClientRetentionRow.Status), 150),
                Column("VISITS", nameof(ClientRetentionRow.VisitCount), 60),
                Column("PAID SPEND", nameof(ClientRetentionRow.TotalSpentDisplay), 95),
                Column("LAST VISIT", nameof(ClientRetentionRow.LastVisitDisplay), 105),
                Column("NEXT VISIT", nameof(ClientRetentionRow.NextVisitDisplay), 105),
                Column("CONTACT", nameof(ClientRetentionRow.Contact), 155),
                Column("RECOMMENDED NEXT STEP", nameof(ClientRetentionRow.RecommendedAction), 220)), new Thickness(0)));

            tabs.Add(("Client Retention", "client-retention", panel, () =>
            {
                var visible = retView.Cast<ClientRetentionRow>().ToArray();
                return (["Client", "Patient", "Species", "Retention Status", "Visits", "Paid Spend", "Promos Used", "Last Visit", "Next Visit", "Contact", "Recommended Next Step"],
                    visible.Select(r => (IReadOnlyList<string>)[r.ClientName, r.PetName, r.Species, r.Status, r.VisitCount.ToString(), r.TotalSpentDisplay, r.PromoRedemptions.ToString(), r.LastVisitDisplay, r.NextVisitDisplay, r.Contact, r.RecommendedAction]).ToArray());
            }));
        }

        // 2b. Billing & Revenue Report
        {
            var billRows = Data.Billing
                .OrderByDescending(x => x.Date)
                .ThenByDescending(x => x.CreatedUtc)
                .ToArray();
            var billView = CollectionViewSource.GetDefaultView(billRows);
            var billSearch = new TextBox { ToolTip = includesPromotions ? "Search invoice, client, pet, service, or promo code" : "Search invoice, client, pet, or service", Width = 270, Style = (Style)Application.Current.FindResource("FieldTextBox") };
            var billStatus = ChoiceFilter(["All statuses", "Paid", "Unpaid", "Partial", "Voided"]);
            billStatus.Width = 140;
            billStatus.Margin = new Thickness(10, 0, 0, 0);
            var billPeriod = ChoiceFilter(["All periods", "Current month", "Last 30 days", "Last 90 days"]);
            billPeriod.Width = 145;
            billPeriod.Margin = new Thickness(10, 0, 0, 0);
            var billSummaryText = Text(string.Empty, 9.5, Brush("ForestDarkBrush"), FontWeights.SemiBold);

            void UpdateBillSummary()
            {
                var visible = billView.Cast<BillingRecord>().ToArray();
                var collected = visible.Where(x => x.PaymentStatus is "Paid" or "Partial").Sum(x => x.FinalAmount);
                var unpaid = visible.Where(x => x.PaymentStatus == "Unpaid").Sum(x => x.FinalAmount);
                var discounts = visible.Where(x => x.PaymentStatus is "Paid" or "Partial").Sum(x => x.DiscountAmount);
                var promoCount = visible.Count(x => x.PaymentStatus is "Paid" or "Partial" && !string.IsNullOrWhiteSpace(x.PromotionCode));
                billSummaryText.Text = includesPromotions
                    ? $"Showing {visible.Length} bill{(visible.Length == 1 ? "" : "s")} · ₱{collected:N2} collected · ₱{discounts:N2} promo savings ({promoCount} promo redemption{(promoCount == 1 ? "" : "s")})"
                    : $"Showing {visible.Length} bill{(visible.Length == 1 ? "" : "s")} · ₱{collected:N2} collected · ₱{unpaid:N2} unpaid";
            }
            void ApplyBillFilter()
            {
                var term = billSearch.Text.Trim();
                var st = billStatus.SelectedItem?.ToString();
                billView.Filter = item => item is BillingRecord row
                    && (string.IsNullOrEmpty(term) || Contains(row.Id, term) || Contains(row.ClientName, term) || Contains(row.PetName, term) || Contains(row.Service, term) || (includesPromotions && Contains(row.PromotionCode, term)))
                    && (st == "All statuses" || row.PaymentStatus == st)
                    && (billPeriod.SelectedIndex switch
                    {
                        1 => row.Date.Year == today.Year && row.Date.Month == today.Month,
                        2 => row.Date.Date >= today.AddDays(-30),
                        3 => row.Date.Date >= today.AddDays(-90),
                        _ => true
                    });
                UpdateBillSummary();
            }
            billSearch.TextChanged += (_, _) => ApplyBillFilter();
            billStatus.SelectionChanged += (_, _) => ApplyBillFilter();
            billPeriod.SelectionChanged += (_, _) => ApplyBillFilter();
            UpdateBillSummary();

            var panel = new StackPanel();
            panel.Children.Add(new Border
            {
                Background = Brush("SagePaleBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = billSummaryText
            });
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            bar.Children.Add(billSearch);
            bar.Children.Add(billStatus);
            bar.Children.Add(billPeriod);
            panel.Children.Add(bar);
            var billColumns = new List<DataGridColumn>
            {
                Column("INVOICE", nameof(BillingRecord.Id), 90),
                Column("DATE", nameof(BillingRecord.DateDisplay), 105),
                Column("CLIENT & PATIENT", nameof(BillingRecord.ClientPatient), 185),
                Column("SERVICE", nameof(BillingRecord.Service), 175)
            };
            if (includesPromotions)
            {
                billColumns.Add(Column("SUBTOTAL", nameof(BillingRecord.SubtotalDisplay), 95));
                billColumns.Add(Column("PROMO / DISCOUNT", nameof(BillingRecord.PromoDisplay), 150));
            }
            billColumns.Add(Column("TOTAL", nameof(BillingRecord.FinalDisplay), 100));
            billColumns.Add(Column("METHOD", nameof(BillingRecord.PaymentMethod), 95));
            billColumns.Add(Column("STATUS", nameof(BillingRecord.PaymentStatus), 90));
            panel.Children.Add(Panel(Table(billView, billColumns.ToArray()), new Thickness(0)));

            tabs.Add(("Billing & Revenue", "billing-and-revenue", panel, () =>
            {
                var visible = billView.Cast<BillingRecord>().ToArray();
                return includesPromotions
                    ? (["Invoice", "Date", "Client", "Patient", "Service", "Subtotal", "Promo Code", "Discount", "Final Amount", "Method", "Status"],
                        visible.Select(r => (IReadOnlyList<string>)[r.Id, r.DateDisplay, r.ClientName, r.PetName, r.Service, r.SubtotalDisplay, r.PromotionCode, r.DiscountDisplay, r.FinalDisplay, r.PaymentMethod, r.PaymentStatus]).ToArray())
                    : (["Invoice", "Date", "Client", "Patient", "Service", "Total Amount", "Method", "Status"],
                        visible.Select(r => (IReadOnlyList<string>)[r.Id, r.DateDisplay, r.ClientName, r.PetName, r.Service, r.FinalDisplay, r.PaymentMethod, r.PaymentStatus]).ToArray());
            }));
        }

        // 3. Appointments & Services Report
        {
            var svcSearch = new TextBox { ToolTip = "Search service name", Width = 280, Style = (Style)Application.Current.FindResource("FieldTextBox") };
            var svcPeriod = ChoiceFilter(["All time", "Current month", "Last 30 days", "Last 90 days"]);
            svcPeriod.Width = 160;
            svcPeriod.Margin = new Thickness(10, 0, 0, 0);
            var svcTableHost = new ContentControl();
            var svcSummaryText = Text(string.Empty, 9.5, Brush("ForestDarkBrush"), FontWeights.SemiBold);
            ServiceBiReportRow[] currentServiceRows = [];

            void RebuildServices()
            {
                var term = svcSearch.Text.Trim();
                var filteredVisits = Data.Appointments.Where(x => svcPeriod.SelectedIndex switch
                {
                    1 => x.Date.Year == today.Year && x.Date.Month == today.Month,
                    2 => x.Date.Date >= today.AddDays(-30),
                    3 => x.Date.Date >= today.AddDays(-90),
                    _ => true
                });
                currentServiceRows = filteredVisits
                    .GroupBy(x => string.IsNullOrWhiteSpace(x.Service) ? "General visit" : x.Service.Trim())
                    .Where(g => string.IsNullOrEmpty(term) || Contains(g.Key, term))
                    .Select(g =>
                    {
                        var total = g.Count();
                        var comp = g.Count(x => x.Status == "Completed");
                        var up = g.Count(x => x.Status != "Cancelled" && x.Date.Date >= today);
                        var canc = g.Count(x => x.Status == "Cancelled");
                        var rate = total == 0 ? 0 : comp * 100d / total;
                        return new ServiceBiReportRow(g.Key, total, comp, up, canc, $"{rate:0.#}%");
                    })
                    .OrderByDescending(x => x.TotalVisits)
                    .ThenBy(x => x.Service, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                var sumTotal = currentServiceRows.Sum(x => x.TotalVisits);
                var sumCompleted = currentServiceRows.Sum(x => x.Completed);
                var sumCancelled = currentServiceRows.Sum(x => x.Cancelled);
                svcSummaryText.Text = $"{currentServiceRows.Length} service{(currentServiceRows.Length == 1 ? "" : "s")} · {sumTotal} total visit{(sumTotal == 1 ? "" : "s")} · {sumCompleted} completed · {sumCancelled} cancelled";
                svcTableHost.Content = Panel(Table(currentServiceRows,
                    Column("SERVICE", nameof(ServiceBiReportRow.Service), 230),
                    Column("TOTAL VISITS", nameof(ServiceBiReportRow.TotalVisits), 115),
                    Column("COMPLETED", nameof(ServiceBiReportRow.Completed), 110),
                    Column("UPCOMING", nameof(ServiceBiReportRow.Upcoming), 110),
                    Column("CANCELLED", nameof(ServiceBiReportRow.Cancelled), 110),
                    Column("COMPLETION RATE", nameof(ServiceBiReportRow.CompletionRate), 140)), new Thickness(0));
            }
            svcSearch.TextChanged += (_, _) => RebuildServices();
            svcPeriod.SelectionChanged += (_, _) => RebuildServices();
            RebuildServices();

            var panel = new StackPanel();
            panel.Children.Add(new Border
            {
                Background = Brush("SagePaleBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = svcSummaryText
            });
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            bar.Children.Add(svcSearch);
            bar.Children.Add(svcPeriod);
            panel.Children.Add(bar);
            panel.Children.Add(svcTableHost);

            tabs.Add(("Services & Visits", "services-and-visits", panel, () =>
                (["Service", "Total Visits", "Completed", "Upcoming", "Cancelled", "Completion Rate"],
                    currentServiceRows.Select(r => (IReadOnlyList<string>)[r.Service, r.TotalVisits.ToString(), r.Completed.ToString(), r.Upcoming.ToString(), r.Cancelled.ToString(), r.CompletionRate]).ToArray())));
        }

        // 4. Client Feedback & Inquiries Report
        {
            var expRows = new List<ExperienceBiReportRow>();
            foreach (var g in Data.Feedback.GroupBy(x => string.IsNullOrWhiteSpace(x.Category) ? "Unspecified" : x.Category))
            {
                var avg = g.Average(x => x.Rating);
                var open = g.Count(x => x.Status is "Open" or "Escalated");
                var health = avg < 4.0 || open > 0 ? "Needs attention" : "Healthy";
                expRows.Add(new ExperienceBiReportRow("Client feedback", g.Key, g.Count(), open, $"{avg:0.0} / 5 stars", health));
            }
            foreach (var g in Data.Inquiries.GroupBy(x => string.IsNullOrWhiteSpace(x.Category) ? "Unspecified" : x.Category))
            {
                var open = g.Count(x => x.Status is not "Resolved" and not "Closed");
                var answered = g.Count() - open;
                var rate = g.Count() == 0 ? 0 : answered * 100d / g.Count();
                var health = open > 2 || rate < 80 ? "Needs attention" : "Healthy";
                expRows.Add(new ExperienceBiReportRow("Client inquiries", g.Key, g.Count(), open, $"{rate:0}% answered ({answered}/{g.Count()})", health));
            }
            var expArray = expRows.OrderByDescending(x => x.HealthStatus == "Needs attention").ThenByDescending(x => x.OpenCount).ThenBy(x => x.Area).ToArray();
            var expView = CollectionViewSource.GetDefaultView(expArray);
            var expSearch = new TextBox { ToolTip = "Search category or area", Width = 280, Style = (Style)Application.Current.FindResource("FieldTextBox") };
            var expFilter = ChoiceFilter(["All items", "Client feedback", "Client inquiries", "Needs attention"]);
            expFilter.Width = 165;
            expFilter.Margin = new Thickness(10, 0, 0, 0);
            void ApplyExpFilter()
            {
                var term = expSearch.Text.Trim();
                var chosen = expFilter.SelectedItem?.ToString();
                expView.Filter = item => item is ExperienceBiReportRow row
                    && (string.IsNullOrEmpty(term) || Contains(row.Category, term) || Contains(row.Area, term) || Contains(row.ScoreSummary, term))
                    && chosen switch
                    {
                        "Client feedback" => row.Area == "Client feedback",
                        "Client inquiries" => row.Area == "Client inquiries",
                        "Needs attention" => row.HealthStatus == "Needs attention",
                        _ => true
                    };
            }
            expSearch.TextChanged += (_, _) => ApplyExpFilter();
            expFilter.SelectionChanged += (_, _) => ApplyExpFilter();

            var panel = new StackPanel();
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            bar.Children.Add(expSearch);
            bar.Children.Add(expFilter);
            panel.Children.Add(bar);
            panel.Children.Add(Panel(Table(expView,
                Column("AREA", nameof(ExperienceBiReportRow.Area), 140),
                Column("CATEGORY", nameof(ExperienceBiReportRow.Category), 170),
                Column("TOTAL", nameof(ExperienceBiReportRow.Total), 85),
                Column("STILL OPEN", nameof(ExperienceBiReportRow.OpenCount), 95),
                Column("SCORE / ANSWER RATE", nameof(ExperienceBiReportRow.ScoreSummary), 210),
                Column("HEALTH", nameof(ExperienceBiReportRow.HealthStatus), 135)), new Thickness(0)));

            tabs.Add(("Feedback & Inquiries", "feedback-and-inquiries", panel, () =>
            {
                var visible = expView.Cast<ExperienceBiReportRow>().ToArray();
                return (["Area", "Category", "Total", "Still Open", "Score / Answer Rate", "Health"],
                    visible.Select(r => (IReadOnlyList<string>)[r.Area, r.Category, r.Total.ToString(), r.OpenCount.ToString(), r.ScoreSummary, r.HealthStatus]).ToArray());
            }));
        }

        // 5. Promotional Campaigns Report (Promotional / Full Clinic plans only)
        if (includesPromotions)
        {
            var rowsSource = Data.Promotions
                .OrderByDescending(x => x.StartDate)
                .Select(x => new PromotionBiReportRow(x.Name, x.Code, x.Audience, x.Channel, x.StartDate, x.Schedule,
                    x.Approval, x.Status, x.Reach, x.Claims, x.Reach == 0 ? "0%" : $"{x.Claims / (double)x.Reach * 100:0.0}%"))
                .ToArray();
            var view = CollectionViewSource.GetDefaultView(rowsSource);
            var search = new TextBox { ToolTip = "Search campaign, code, audience, or channel", Width = 280, Style = (Style)Application.Current.FindResource("FieldTextBox") };
            var statuses = new[] { "All statuses" }.Concat(rowsSource.Select(x => x.Status).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x)).ToArray();
            var status = new ComboBox { ItemsSource = statuses, SelectedIndex = 0, Width = 150, Style = (Style)Application.Current.FindResource("FieldComboBox"), Margin = new Thickness(10, 0, 0, 0) };
            string[] periods = ["All periods", "Current month", "Last 30 days", "Last 90 days"];
            var period = new ComboBox { ItemsSource = periods, SelectedIndex = 0, Width = 150, Style = (Style)Application.Current.FindResource("FieldComboBox"), Margin = new Thickness(10, 0, 0, 0) };
            var promoTotals = Text(string.Empty, 9.5, Brush("ForestDarkBrush"), FontWeights.SemiBold);

            void UpdatePromoTotals()
            {
                var visible = view.Cast<PromotionBiReportRow>().ToArray();
                var r = visible.Sum(x => x.Reach);
                var c = visible.Sum(x => x.Claims);
                var rate = r == 0 ? 0 : c * 100d / r;
                promoTotals.Text = $"Showing {visible.Length} promo{(visible.Length == 1 ? "" : "s")} · {r:N0} pet owners messaged · {c:N0} claimed · {rate:0.0}% combined claim rate";
            }
            void ApplyFilter()
            {
                var term = search.Text.Trim();
                view.Filter = item => item is PromotionBiReportRow row
                    && (string.IsNullOrWhiteSpace(term) || row.Campaign.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || row.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || row.Audience.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || row.Channel.Contains(term, StringComparison.OrdinalIgnoreCase))
                    && (status.SelectedIndex <= 0 || row.Status == status.SelectedItem?.ToString())
                    && (period.SelectedIndex switch
                    {
                        1 => row.StartDate.Year == today.Year && row.StartDate.Month == today.Month,
                        2 => row.StartDate.Date >= today.AddDays(-30),
                        3 => row.StartDate.Date >= today.AddDays(-90),
                        _ => true
                    });
                UpdatePromoTotals();
            }
            search.TextChanged += (_, _) => ApplyFilter();
            status.SelectionChanged += (_, _) => ApplyFilter();
            period.SelectionChanged += (_, _) => ApplyFilter();
            UpdatePromoTotals();

            var panel = new StackPanel();
            panel.Children.Add(new Border
            {
                Background = Brush("SagePaleBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = promoTotals
            });
            var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            filters.Children.Add(search);
            filters.Children.Add(status);
            filters.Children.Add(period);
            panel.Children.Add(filters);
            panel.Children.Add(Panel(Table(view,
                Column("CAMPAIGN", nameof(PromotionBiReportRow.Campaign), 185),
                Column("CODE", nameof(PromotionBiReportRow.Code), 85),
                Column("AUDIENCE", nameof(PromotionBiReportRow.Audience), 165),
                Column("CHANNEL", nameof(PromotionBiReportRow.Channel), 95),
                Column("PERIOD", nameof(PromotionBiReportRow.Period), 145),
                Column("APPROVAL", nameof(PromotionBiReportRow.Approval), 100),
                Column("STATUS", nameof(PromotionBiReportRow.Status), 90),
                Column("MESSAGED", nameof(PromotionBiReportRow.Reach), 85),
                Column("CLAIMED", nameof(PromotionBiReportRow.Claims), 80),
                Column("CLAIM RATE", nameof(PromotionBiReportRow.Conversion), 95)), new Thickness(0)));

            tabs.Add(("Promotional Campaigns", "promotional-campaigns", panel, () =>
            {
                var visible = view.Cast<PromotionBiReportRow>().ToArray();
                return (["Campaign", "Code", "Audience", "Channel", "Period", "Approval", "Status", "Messaged", "Claimed", "Claim Rate"],
                    visible.Select(r => (IReadOnlyList<string>)[r.Campaign, r.Code, r.Audience, r.Channel, r.Period, r.Approval, r.Status, r.Reach.ToString(), r.Claims.ToString(), r.Conversion]).ToArray());
            }));
        }

        // Sub-tab strip inside Reports Center
        var subTabButtons = new List<Button>();
        var subTabStrip = new WrapPanel();
        var subTabHost = new ContentControl();
        void SelectSubTab(int index)
        {
            var selected = tabs[index];
            subTabHost.Content = selected.Content;
            activeExportName = selected.ExportSlug;
            activeExporter = selected.Exporter;
            for (var i = 0; i < subTabButtons.Count; i++)
            {
                subTabButtons[i].Background = i == index ? Brush("ForestDarkBrush") : Brushes.White;
                subTabButtons[i].BorderBrush = i == index ? Brush("ForestDarkBrush") : Brush("LineBrush");
                subTabButtons[i].Foreground = i == index ? Brushes.White : Brush("ForestDarkBrush");
            }
        }
        for (var i = 0; i < tabs.Count; i++)
        {
            var captured = i;
            var btn = new Button
            {
                Content = tabs[i].Label,
                Style = (Style)Application.Current.FindResource("OutlineButton"),
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(0, 0, 8, 6)
            };
            btn.Click += (_, _) => SelectSubTab(captured);
            subTabButtons.Add(btn);
            subTabStrip.Children.Add(btn);
        }

        root.Children.Add(new Border
        {
            Background = Brush("CreamBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 10, 10, 4),
            Margin = new Thickness(0, 0, 0, 16),
            Child = subTabStrip
        });
        root.Children.Add(subTabHost);
        SelectSubTab(0);
        return root;
    }

}
