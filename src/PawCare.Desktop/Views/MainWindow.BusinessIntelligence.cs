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

public partial class MainWindow
{
    private UIElement BuildBusinessIntelligenceReportsPage()
    {
        var page = new BusinessIntelligenceView();
        var includesPromotions = _enabledFeatures.HasFlag(SubscriptionFeatures.Promotions);
        var charts = _biController.GetCharts(Data, _enabledFeatures, DateTime.Today);
        var kpis = _biController.GetKpis(Data, _enabledFeatures, DateTime.Today);

        page.SubtitleText.Text = includesPromotions
            ? "Decision support for promotional performance, client retention, and revenue, organized into KPI, clickable graphs, and reports."
            : "Branch decision support for clinic operations, client retention, and revenue, organized into KPI, clickable graphs, and reports.";

        var views = new UIElement[3];
        Button[] buttons = [page.KpiTabButton, page.GraphsTabButton, page.ReportsTabButton];
        void Activate(int selected)
        {
            page.TabContentHost.Content = views[selected];
            for (var index = 0; index < buttons.Length; index++)
            {
                buttons[index].Background = index == selected ? Brush("GoldBrush") : Brushes.White;
                buttons[index].BorderBrush = index == selected ? Brush("GoldBrush") : Brush("LineBrush");
                buttons[index].Foreground = Brush("ForestDarkBrush");
            }
        }
        views[0] = BuildBiKpiView(kpis, includesPromotions, () => Activate(1));
        views[1] = BuildBiDashboardView(charts, includesPromotions);
        views[2] = BuildBiReportsView(includesPromotions);

        for (var index = 0; index < buttons.Length; index++)
        {
            var selected = index;
            buttons[index].Click += (_, _) => Activate(selected);
        }
        Activate(0);
        return page;
    }

    private UIElement BuildBiKpiView(IReadOnlyList<BusinessKpi> kpis, bool includesPromotions, Action onOpenGraphs)
    {
        var root = new StackPanel();
        root.Children.Add(SectionHeading("Clinic performance summary",
            includesPromotions
                ? "Six key clinic numbers at a glance. Hover over any card for details, or click a card to open the interactive graphs."
                : "Six key clinic numbers at a glance. Hover over any card for details, or click a card to open the interactive graphs."));

        const string defaultKpiHint = "Point your mouse over any card below to see a plain-English explanation, or click any card to jump to the clickable Graphs tab.";
        var hoverReadout = Text(defaultKpiHint, 9.5, Brush("ForestDarkBrush"));
        var hoverBanner = new Border
        {
            Background = Brush("GoldSoftBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 16),
            Child = hoverReadout
        };
        root.Children.Add(hoverBanner);

        var grid = new Grid();
        for (var column = 0; column < 3; column++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var row = 0; row < 2; row++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var index = 0; index < kpis.Count; index++)
        {
            var card = BuildBiKpiCard(kpis[index],
                onHover: text =>
                {
                    hoverReadout.Text = text;
                    hoverBanner.BorderBrush = Brush("GoldBrush");
                },
                onLeave: () =>
                {
                    hoverReadout.Text = defaultKpiHint;
                    hoverBanner.BorderBrush = Brush("LineBrush");
                },
                onClick: onOpenGraphs);
            card.Margin = new Thickness(index % 3 == 0 ? 0 : 12, index < 3 ? 0 : 12, 0, 0);
            Grid.SetColumn(card, index % 3);
            Grid.SetRow(card, index / 3);
            grid.Children.Add(card);
        }
        root.Children.Add(grid);
        return root;
    }

    private static Border BuildBiKpiCard(BusinessKpi kpi, Action<string>? onHover = null, Action? onLeave = null, Action? onClick = null)
    {
        var statusText = kpi.Status switch
        {
            BusinessKpiStatus.OnTrack => "On track",
            BusinessKpiStatus.Watch => "Watch",
            BusinessKpiStatus.NeedsAttention => "Needs action",
            _ => "No data"
        };
        var statusMeaning = kpi.Status switch
        {
            BusinessKpiStatus.OnTrack => "Doing great — this meets your clinic's goal.",
            BusinessKpiStatus.Watch => "Close to your goal — worth keeping an eye on.",
            BusinessKpiStatus.NeedsAttention => "Below your clinic's goal — open the Graphs tab to see what to improve.",
            _ => "Not enough clinic records yet to measure this."
        };
        var statusBackground = kpi.Status switch
        {
            BusinessKpiStatus.OnTrack => Brush("SageSoftBrush"),
            BusinessKpiStatus.Watch => Brush("GoldSoftBrush"),
            BusinessKpiStatus.NeedsAttention => new SolidColorBrush(Color.FromRgb(248, 233, 231)),
            _ => Brush("SagePaleBrush")
        };
        var statusForeground = kpi.Status == BusinessKpiStatus.NeedsAttention ? Brush("DangerBrush") : Brush("ForestDarkBrush");
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(Text(kpi.Name, 11, Brush("InkBrush"), FontWeights.SemiBold));
        var chip = new Border
        {
            Background = statusBackground,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 4, 8, 4),
            Child = Text(statusText, 8, statusForeground, FontWeights.SemiBold)
        };
        Grid.SetColumn(chip, 1);
        top.Children.Add(chip);

        var body = new StackPanel();
        body.Children.Add(top);
        body.Children.Add(new TextBlock
        {
            Text = kpi.DisplayValue,
            FontFamily = DisplayFont,
            FontSize = 29,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("ForestDarkBrush"),
            Margin = new Thickness(0, 15, 0, 11)
        });
        body.Children.Add(BiKpiDetail("Goal", kpi.TargetDisplay));
        body.Children.Add(BiKpiDetail("Covers", kpi.Period));
        body.Children.Add(BiKpiDetail("What it means", kpi.Formula));
        body.Children.Add(BiKpiDetail("Records counted", kpi.SampleSize.ToString("N0")));

        var card = Panel(body, new Thickness(17));
        card.MinHeight = 220;
        card.Cursor = Cursors.Hand;
        AttachRichToolTip(card,
            kpi.Name,
            $"{kpi.DisplayValue}  ({statusText})",
            $"Goal: {kpi.TargetDisplay} · Based on {kpi.SampleSize:N0} records",
            $"Covers: {kpi.Period}",
            kpi.Formula,
            statusMeaning);
        card.MouseEnter += (_, _) =>
        {
            card.BorderBrush = Brush("GoldBrush");
            card.BorderThickness = new Thickness(1.5);
            card.Background = new SolidColorBrush(Color.FromRgb(252, 251, 247));
            onHover?.Invoke($"{kpi.Name}: {kpi.DisplayValue} ({statusText} · goal {kpi.TargetDisplay}) — {kpi.Formula} {statusMeaning}");
        };
        card.MouseLeave += (_, _) =>
        {
            card.BorderBrush = Brush("LineBrush");
            card.BorderThickness = new Thickness(1);
            card.Background = Brushes.White;
            onLeave?.Invoke();
        };
        if (onClick is not null)
            card.MouseLeftButtonUp += (_, _) => onClick();
        return card;
    }

    private static void AttachRichToolTip(FrameworkElement target, string title, string headline, params string[] lines)
    {
        var stack = new StackPanel { MaxWidth = 300 };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(235, 240, 236)),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = headline,
            FontFamily = DisplayFont,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("GoldBrush"),
            Margin = new Thickness(0, 3, 0, 5),
            TextWrapping = TextWrapping.Wrap
        });
        foreach (var line in lines.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            stack.Children.Add(new TextBlock
            {
                Text = line,
                FontSize = 9,
                Foreground = new SolidColorBrush(Color.FromRgb(215, 224, 218)),
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
        }
        var tooltip = new ToolTip
        {
            Background = Brush("ForestDarkBrush"),
            BorderBrush = Brush("GoldBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 9, 12, 9),
            Content = stack
        };
        target.ToolTip = tooltip;
        ToolTipService.SetInitialShowDelay(target, 80);
        ToolTipService.SetBetweenShowDelay(target, 0);
        ToolTipService.SetShowDuration(target, 15000);
    }

    private static TextBlock BiKpiDetail(string label, string value)
    {
        var text = new TextBlock { FontSize = 9, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        text.Inlines.Add(new System.Windows.Documents.Run(label + ": ") { FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush") });
        text.Inlines.Add(new System.Windows.Documents.Run(value));
        return text;
    }

    private UIElement BuildBiDashboardView(IReadOnlyList<BusinessIntelligenceChart> charts, bool includesPromotions)
    {
        var root = new StackPanel();
        var heading = SectionHeading($"{charts.Count} clinic graphs",
            $"{(includesPromotions ? "Promos, client happiness & retention" : "Daily clinic operations & client retention")} · {_session.TenantName} · updated {DateTime.Now:MMM d, yyyy h:mm tt}");
        heading.Margin = new Thickness(0, 4, 0, 10);
        root.Children.Add(heading);

        root.Children.Add(new Border
        {
            Background = Brush("GoldSoftBrush"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 16),
            Child = Text(includesPromotions
                ? "How these 6 graphs help your clinic: they show (1) how many pet owners used your promos, (2) which pet-owner groups respond best, (3) Gmail promo performance, (4) client happiness, (5) top-converting offers, and (6) client retention & repeat visits. Hover over any bar for numbers, or click any bar to inspect the exact clinic records."
                : "How these 7 graphs help your clinic: they show (1) busiest weeks ahead, (2) whether appointments finish or get cancelled, (3) most booked services, (4) open client questions, (5) answer rate by source, (6) client happiness, and (7) client retention & repeat visits. Hover over any bar or dot for numbers, or click it to inspect the exact clinic records.",
                9.5, Brush("ForestDarkBrush"))
        });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var rowCount = (charts.Count + 1) / 2;
        for (var row = 0; row < rowCount; row++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var index = 0; index < charts.Count; index++)
        {
            var card = BuildBiChartCard(charts[index], index + 1, charts.Count);
            card.Margin = new Thickness(0, 0, 0, 18);
            Grid.SetRow(card, index / 2);
            var isSoloLastRow = index == charts.Count - 1 && charts.Count % 2 == 1;
            if (isSoloLastRow)
            {
                Grid.SetColumn(card, 0);
                Grid.SetColumnSpan(card, 3);
            }
            else
            {
                Grid.SetColumn(card, index % 2 == 0 ? 0 : 2);
            }
            grid.Children.Add(card);
        }
        root.Children.Add(grid);
        return root;
    }

}
