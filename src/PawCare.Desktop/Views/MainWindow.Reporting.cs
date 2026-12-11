using System.IO;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private IReadOnlyList<(string Metric, string Value)> ReportRows()
    {
        var hasPromotions = _enabledFeatures.HasFlag(SubscriptionFeatures.Promotions);
        var average = Data.Feedback.Count == 0 ? 0 : Data.Feedback.Average(x => x.Rating);
        var retention = _biController.GetClientRetention(Data, DateTime.Today);
        var paidBills = Data.Billing.Where(x => x.PaymentStatus is "Paid" or "Partial").ToArray();
        var collectedRevenue = paidBills.Sum(x => x.FinalAmount);
        var promoSavings = paidBills.Sum(x => x.DiscountAmount);
        var rows = new List<(string Metric, string Value)>
        {
            ("Organization", _session.TenantName),
            ("Report date", DateTime.Now.ToString("yyyy-MM-dd HH:mm")),
            ("Registered clients", retention.TotalClients.ToString()),
            ("Client retention rate", $"{retention.RetentionRate:0}% ({retention.ReturningRegulars} returning regulars · {retention.DueForReturn} overdue 90+d)"),
            ("Total collected revenue", $"₱{collectedRevenue:N2} across {paidBills.Length} paid bill(s)"),
            ("Upcoming appointments", Data.Appointments.Count(x => x.Date >= DateTime.Today && x.Status != "Cancelled").ToString()),
            ("Completed appointments", Data.Appointments.Count(x => x.Status == "Completed").ToString()),
            ("Open inquiries", Data.Inquiries.Count(x => x.Status is not "Resolved" and not "Closed").ToString()),
            ("Open complaints and feedback", Data.Feedback.Count(x => x.Status is "Open" or "Escalated").ToString()),
            ("Average satisfaction", $"{average:0.0}/5")
        };
        if (hasPromotions)
        {
            rows.Insert(5, ("Promo discounts redeemed", $"₱{promoSavings:N2}"));
            rows.Add(("Active promotions", Data.Promotions.Count(x => PromotionWorkflowService.CanDeliver(x, DateTime.Today)).ToString()));
        }
        return rows;
    }

    private void ExportTableReportCsv(string reportSlug, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        if (!RequireSubscribed("reports")) return;
        var dialog = new SaveFileDialog
        {
            Title = "Export current report tab",
            Filter = "CSV file (*.csv)|*.csv",
            FileName = $"PawCare-{reportSlug}-{DateTime.Today:yyyy-MM-dd}.csv"
        };
        if (dialog.ShowDialog(this) != true) return;
        static string Csv(string value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
        var lines = new List<string> { string.Join(",", headers.Select(Csv)) };
        lines.AddRange(rows.Select(row => string.Join(",", row.Select(Csv))));
        File.WriteAllText(dialog.FileName, string.Join(Environment.NewLine, lines), new UTF8Encoding(true));
        MessageBox.Show(this, $"Exported {rows.Count} row{(rows.Count == 1 ? "" : "s")} from the current report tab to CSV.", "PawCare reports", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ExportReport()
    {
        if (!RequireSubscribed("reports")) return;
        var dialog = new SaveFileDialog { Title = "Export business intelligence report", Filter = "CSV file (*.csv)|*.csv", FileName = $"PawCare-business-intelligence-{DateTime.Today:yyyy-MM-dd}.csv" };
        if (dialog.ShowDialog(this) != true) return;
        static string Csv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
        var charts = _biController.GetCharts(Data, _enabledFeatures, DateTime.Today);
        var kpis = _biController.GetKpis(Data, _enabledFeatures, DateTime.Today);
        var retention = _biController.GetClientRetention(Data, DateTime.Today);
        var lines = new List<string>
        {
            "RecordType,Chart,Dimension,PrimaryMetric,PrimaryValue,SecondaryMetric,SecondaryValue,Unit,Detail"
        };
        lines.AddRange(ReportRows().Select(row =>
            $"Summary,,{Csv(row.Metric)},{Csv("Value")},{Csv(row.Value)},,,,"));
        lines.AddRange(kpis.Select(kpi =>
            $"KPI,,{Csv(kpi.Name)},{Csv("Actual")},{Csv(kpi.DisplayValue)},{Csv("Target")},{Csv(kpi.TargetDisplay)},,{Csv($"{kpi.Status} · {kpi.Period} · {kpi.Formula} · n={kpi.SampleSize}")}"));
        lines.AddRange(retention.Rows.Select(row => string.Join(",",
            "Retention",
            Csv("Client retention & repeat visits"),
            Csv($"{row.ClientName} ({row.PetName})"),
            Csv("Visits"),
            row.VisitCount.ToString(CultureInfo.InvariantCulture),
            Csv("PaidSpend"),
            row.TotalSpent.ToString("0.00", CultureInfo.InvariantCulture),
            Csv("PHP"),
            Csv($"{row.Status} · Last: {row.LastVisitDisplay} · Next: {row.NextVisitDisplay} · {row.Contact} · {row.RecommendedAction}"))));
        lines.AddRange(Data.Billing.OrderByDescending(x => x.Date).Select(bill => string.Join(",",
            "Billing",
            Csv("Billing & revenue"),
            Csv($"{bill.Id} · {bill.ClientPatient}"),
            Csv("FinalAmount"),
            bill.FinalAmount.ToString("0.00", CultureInfo.InvariantCulture),
            Csv("Discount"),
            bill.DiscountAmount.ToString("0.00", CultureInfo.InvariantCulture),
            Csv("PHP"),
            Csv($"{bill.DateDisplay} · {bill.Service} · Promo: {bill.PromoDisplay} · {bill.PaymentMethod} · {bill.PaymentStatus}"))));
        if (_enabledFeatures.HasFlag(SubscriptionFeatures.Promotions))
        {
            lines.AddRange(Data.Promotions.OrderByDescending(x => x.StartDate).Select(promotion => string.Join(",",
                "Campaign",
                Csv("Campaign performance"),
                Csv(promotion.Name),
                Csv("Reach"),
                promotion.Reach.ToString(CultureInfo.InvariantCulture),
                Csv("Claims"),
                promotion.Claims.ToString(CultureInfo.InvariantCulture),
                Csv("clients"),
                Csv($"{promotion.Code} · {promotion.Audience} · {promotion.Channel} · {promotion.Schedule} · {promotion.Approval} · {promotion.Status}"))));
        }
        foreach (var chart in charts)
        {
            lines.Add($"Metadata,{Csv(chart.Title)},{Csv("Business question")},,,,{Csv("")},,{Csv(chart.BusinessQuestion)}");
            lines.Add($"Metadata,{Csv(chart.Title)},{Csv("Decision rationale")},,,,{Csv("")},,{Csv(chart.DecisionRationale)}");
            lines.Add($"Metadata,{Csv(chart.Title)},{Csv("Decision owner")},,,,{Csv("")},,{Csv(chart.DecisionOwner)}");
            lines.Add($"Metadata,{Csv(chart.Title)},{Csv("Action trigger")},,,,{Csv("")},,{Csv(chart.DecisionThreshold)}");
            lines.Add($"Metadata,{Csv(chart.Title)},{Csv("Formula")},,,,{Csv("")},,{Csv(chart.Formula)}");
            lines.Add($"Metadata,{Csv(chart.Title)},{Csv("Finding")},,,,{Csv("")},,{Csv(chart.Finding)}");
            lines.Add($"Metadata,{Csv(chart.Title)},{Csv("Recommended action")},,,,{Csv("")},,{Csv(chart.RecommendedAction)}");
            lines.Add($"Metadata,{Csv(chart.Title)},{Csv("Source")},,,,{Csv("")},,{Csv(chart.Source)}");
            lines.AddRange(chart.Points.Select(point => string.Join(",",
                "Data",
                Csv(chart.Title),
                Csv(point.Label),
                Csv(chart.PrimaryMetric),
                point.PrimaryValue.ToString("0.##", CultureInfo.InvariantCulture),
                Csv(chart.SecondaryMetric),
                point.SecondaryValue.ToString("0.##", CultureInfo.InvariantCulture),
                Csv(chart.Unit),
                Csv(point.Detail))));
        }
        File.WriteAllText(dialog.FileName, string.Join(Environment.NewLine, lines), new UTF8Encoding(true));
        MessageBox.Show(this, $"The full BI report was exported successfully with all {charts.Count} graph datasets, client retention breakdown, findings, and actions.", "PawCare business intelligence", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void PrintReport()
    {
        if (!RequireSubscribed("reports")) return;
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;
        var charts = _biController.GetCharts(Data, _enabledFeatures, DateTime.Today);
        var kpis = _biController.GetKpis(Data, _enabledFeatures, DateTime.Today);
        var retention = _biController.GetClientRetention(Data, DateTime.Today);
        var document = new FlowDocument { PagePadding = new Thickness(45), FontSize = 10, FontFamily = (FontFamily)Application.Current.FindResource("UiFont") };
        document.Blocks.Add(new Paragraph(new Run("PawCare clinic performance & retention report")) { FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("ForestDarkBrush") });
        document.Blocks.Add(new Paragraph(new Run($"{_session.TenantName} · generated {DateTime.Now:MMM d, yyyy h:mm tt} · operational clinic data")) { Foreground = Brush("MutedBrush") });
        foreach (var row in ReportRows())
            document.Blocks.Add(new Paragraph(new Run($"{row.Metric}: ") { FontWeight = FontWeights.SemiBold }) { Inlines = { new Run(row.Value) }, Margin = new Thickness(0, 2, 0, 2) });

        document.Blocks.Add(new Paragraph(new Run("Client retention summary")) { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush"), Margin = new Thickness(0, 18, 0, 5) });
        document.Blocks.Add(new Paragraph(new Run($"Active retention: {retention.RetentionRate:0}% · Returning regulars: {retention.ReturningRegulars} · Recent single visits: {retention.RecentSingleVisit} · Due for return (90+d): {retention.DueForReturn} · Never visited yet: {retention.NeverVisited}"))
            { Margin = new Thickness(0, 0, 0, 6), FontWeight = FontWeights.SemiBold, Foreground = Brush("InkBrush") });
        foreach (var client in retention.Rows)
            document.Blocks.Add(new Paragraph(new Run($"{client.ClientName} ({client.PetName}) — {client.Status} · {client.VisitCount} visit(s) · Paid: {client.TotalSpentDisplay} · Last: {client.LastVisitDisplay} · Next: {client.NextVisitDisplay}"))
                { Margin = new Thickness(12, 1, 0, 1), Foreground = Brush("InkBrush") });

        var hasPromotions = _enabledFeatures.HasFlag(SubscriptionFeatures.Promotions);
        document.Blocks.Add(new Paragraph(new Run(hasPromotions ? "Billing & promotion redemptions" : "Billing & revenue summary")) { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush"), Margin = new Thickness(0, 18, 0, 5) });
        foreach (var bill in Data.Billing.OrderByDescending(x => x.Date).Take(15))
        {
            var line = hasPromotions
                ? $"{bill.Id} ({bill.DateDisplay}) — {bill.ClientPatient} · {bill.Service} · Subtotal {bill.SubtotalDisplay} · Promo {bill.PromoDisplay} · Total {bill.FinalDisplay} · {bill.PaymentMethod} ({bill.PaymentStatus})"
                : $"{bill.Id} ({bill.DateDisplay}) — {bill.ClientPatient} · {bill.Service} · Total {bill.FinalDisplay} · {bill.PaymentMethod} ({bill.PaymentStatus})";
            document.Blocks.Add(new Paragraph(new Run(line))
                { Margin = new Thickness(12, 1, 0, 1), Foreground = Brush("InkBrush") });
        }

        document.Blocks.Add(new Paragraph(new Run("Key performance indicators")) { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush"), Margin = new Thickness(0, 18, 0, 5) });
        foreach (var kpi in kpis)
            document.Blocks.Add(new Paragraph(new Run($"{kpi.Name}: {kpi.DisplayValue} · goal {kpi.TargetDisplay} · {kpi.Status} · {kpi.Formula} · n={kpi.SampleSize}"))
                { Margin = new Thickness(0, 2, 0, 2), Foreground = Brush("InkBrush") });
        foreach (var chart in charts)
        {
            document.Blocks.Add(new Paragraph(new Run(chart.Title)) { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush"), Margin = new Thickness(0, 18, 0, 3), BreakPageBefore = false });
            document.Blocks.Add(new Paragraph(new Run(chart.BusinessQuestion)) { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) });
            if (!string.IsNullOrWhiteSpace(chart.DecisionRationale))
                document.Blocks.Add(new Paragraph(new Run($"Why this helps ({chart.DecisionOwner}): {chart.DecisionRationale}")) { Margin = new Thickness(0, 0, 0, 2), Foreground = Brush("MutedBrush") });
            if (!string.IsNullOrWhiteSpace(chart.DecisionThreshold))
                document.Blocks.Add(new Paragraph(new Run($"When to act: {chart.DecisionThreshold} · Counted as: {chart.Formula}")) { FontSize = 9, Margin = new Thickness(0, 0, 0, 4), Foreground = Brush("MutedBrush") });
            document.Blocks.Add(new Paragraph(new Run($"What this shows: {chart.Finding}")) { Margin = new Thickness(0, 0, 0, 3) });
            document.Blocks.Add(new Paragraph(new Run($"Recommended action: {chart.RecommendedAction}")) { Margin = new Thickness(0, 0, 0, 6) });
            foreach (var point in chart.Points)
            {
                var secondary = string.IsNullOrWhiteSpace(chart.SecondaryMetric) ? "" : $" · {chart.SecondaryMetric}: {point.SecondaryValue:0.##}";
                document.Blocks.Add(new Paragraph(new Run($"{point.Label} — {chart.PrimaryMetric}: {point.PrimaryValue:0.##}{secondary} {chart.Unit} · {point.Detail}"))
                    { Margin = new Thickness(12, 1, 0, 1), Foreground = Brush("InkBrush") });
            }
            document.Blocks.Add(new Paragraph(new Run($"Source: {chart.Source} · n={chart.SampleSize:N0}")) { FontSize = 8, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 4, 0, 0) });
        }
        document.PageWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, "PawCare clinic performance and retention report");
    }
}
