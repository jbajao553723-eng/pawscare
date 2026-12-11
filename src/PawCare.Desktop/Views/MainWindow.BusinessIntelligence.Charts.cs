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
    private Border BuildBiChartCard(BusinessIntelligenceChart chart, int index, int totalCharts)
    {
        var content = new StackPanel();

        var badgeRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        badgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        badgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        badgeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        badgeRow.Children.Add(new Border
        {
            Background = Brush("SageSoftBrush"),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 3, 8, 3),
            Child = Text($"GRAPH {index} OF {totalCharts}", 8, Brush("ForestDarkBrush"), FontWeights.SemiBold)
        });
        var ownerBadge = new Border
        {
            Background = Brush("GoldSoftBrush"),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 3, 8, 3),
            Child = Text($"Used by: {chart.DecisionOwner}", 8, Brush("ForestDarkBrush"), FontWeights.SemiBold)
        };
        Grid.SetColumn(ownerBadge, 2);
        badgeRow.Children.Add(ownerBadge);
        content.Children.Add(badgeRow);

        content.Children.Add(new TextBlock
        {
            Text = chart.Title,
            FontFamily = DisplayFont,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("ForestDarkBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        var subtitle = Text(chart.Subtitle, 10, Brush("MutedBrush"));
        subtitle.Margin = new Thickness(0, 3, 0, 0);
        content.Children.Add(subtitle);
        var question = Text(chart.BusinessQuestion, 11, Brush("InkBrush"), FontWeights.SemiBold);
        question.Margin = new Thickness(0, 10, 0, 4);
        content.Children.Add(question);
        var source = Text($"Based on {chart.SampleSize:N0} records · From: {chart.Source}", 9, Brush("MutedBrush"));
        source.Margin = new Thickness(0, 0, 0, 10);
        content.Children.Add(source);

        const string defaultReadout = "Point over any bar or dot for details · Click any item to view its exact clinic records.";
        var hoverText = Text(defaultReadout, 9, Brush("MutedBrush"));
        var hoverPill = new Border
        {
            Background = Brush("CreamBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 12),
            Child = hoverText
        };
        content.Children.Add(hoverPill);

        content.Children.Add(BuildBiChartVisual(chart,
            onHover: info =>
            {
                hoverText.Text = $"{info}  ·  Click to view records";
                hoverText.Foreground = Brush("ForestDarkBrush");
                hoverText.FontWeight = FontWeights.SemiBold;
                hoverPill.Background = Brush("GoldSoftBrush");
                hoverPill.BorderBrush = Brush("GoldBrush");
            },
            onLeave: () =>
            {
                hoverText.Text = defaultReadout;
                hoverText.Foreground = Brush("MutedBrush");
                hoverText.FontWeight = FontWeights.Normal;
                hoverPill.Background = Brush("CreamBrush");
                hoverPill.BorderBrush = Brush("LineBrush");
            },
            onSelect: point => ShowBiDrillDownDialog(chart.Title, point.Label)));

        var interpretation = new StackPanel();
        interpretation.Children.Add(BiNarrative("What this shows", chart.Finding));
        var action = BiNarrative("What you can do", chart.RecommendedAction);
        action.Margin = new Thickness(0, 7, 0, 0);
        interpretation.Children.Add(action);
        content.Children.Add(new Border
        {
            Background = Brush("SagePaleBrush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 14, 0, 0),
            Child = interpretation
        });

        if (!string.IsNullOrWhiteSpace(chart.DecisionRationale) || !string.IsNullOrWhiteSpace(chart.DecisionThreshold))
        {
            var rationalePanel = new StackPanel();
            if (!string.IsNullOrWhiteSpace(chart.DecisionRationale))
                rationalePanel.Children.Add(BiNarrative("Why this helps your clinic", chart.DecisionRationale));
            if (!string.IsNullOrWhiteSpace(chart.DecisionThreshold))
            {
                var trigger = BiNarrative("When to take action", chart.DecisionThreshold);
                trigger.Margin = new Thickness(0, 6, 0, 0);
                rationalePanel.Children.Add(trigger);
            }
            if (!string.IsNullOrWhiteSpace(chart.Formula))
            {
                var formula = BiNarrative("How it's counted", chart.Formula);
                formula.Margin = new Thickness(0, 6, 0, 0);
                rationalePanel.Children.Add(formula);
            }
            content.Children.Add(new Border
            {
                Background = Brush("CreamBrush"),
                BorderBrush = Brush("LineBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 10, 0, 0),
                Child = rationalePanel
            });
        }

        var panel = Panel(content, new Thickness(18));
        panel.MinHeight = 460;
        return panel;
    }

    private static TextBlock BiNarrative(string label, string value)
    {
        var text = new TextBlock { FontSize = 10, Foreground = Brush("InkBrush"), TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        text.Inlines.Add(new System.Windows.Documents.Run(label + ": ") { FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush") });
        text.Inlines.Add(new System.Windows.Documents.Run(value));
        return text;
    }

    private static UIElement BuildBiChartVisual(BusinessIntelligenceChart chart, Action<string>? onHover = null, Action? onLeave = null, Action<BusinessIntelligencePoint>? onSelect = null)
    {
        if (chart.Points.Count == 0)
        {
            return new Border
            {
                Height = 180,
                Background = new SolidColorBrush(Color.FromRgb(248, 249, 247)),
                CornerRadius = new CornerRadius(10),
                Child = new TextBlock
                {
                    Text = "Not enough recorded data to draw this graph yet.",
                    Foreground = Brush("MutedBrush"),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(24)
                }
            };
        }
        return chart.ChartType switch
        {
            BusinessChartType.Line => BuildBiLineChart(chart, onHover, onLeave, onSelect),
            BusinessChartType.Column => BuildBiColumnChart(chart, onHover, onLeave, onSelect),
            BusinessChartType.StackedHorizontal => BuildBiStackedChart(chart, onHover, onLeave, onSelect),
            _ => BuildBiHorizontalChart(chart, onHover, onLeave, onSelect)
        };
    }

    private static UIElement BuildBiLineChart(BusinessIntelligenceChart chart, Action<string>? onHover, Action? onLeave, Action<BusinessIntelligencePoint>? onSelect)
    {
        const double width = 560;
        const double height = 196;
        const double left = 40;
        const double right = 14;
        const double top = 20;
        const double bottom = 36;
        var canvas = new Canvas { Width = width, Height = height, Background = Brushes.Transparent };
        var plotWidth = width - left - right;
        var plotHeight = height - top - bottom;
        var maximum = Math.Max(1, chart.Points.Max(x => x.PrimaryValue));
        var totalVolume = chart.Points.Sum(x => x.PrimaryValue);
        for (var line = 0; line <= 3; line++)
        {
            var y = top + plotHeight * line / 3d;
            canvas.Children.Add(new Line { X1 = left, X2 = width - right, Y1 = y, Y2 = y, Stroke = new SolidColorBrush(Color.FromRgb(229, 234, 230)), StrokeThickness = 1 });
            var tickValue = Math.Round(maximum * (3 - line) / 3d);
            var tick = new TextBlock { Text = tickValue.ToString("0"), FontSize = 8, Foreground = Brush("MutedBrush"), Width = 32, TextAlignment = TextAlignment.Right };
            Canvas.SetLeft(tick, 2);
            Canvas.SetTop(tick, y - 6);
            canvas.Children.Add(tick);
        }
        var crosshair = new Line
        {
            Y1 = top,
            Y2 = top + plotHeight,
            Stroke = Brush("GoldBrush"),
            StrokeThickness = 1.5,
            StrokeDashArray = [4, 3],
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        var polyline = new Polyline { Stroke = Brush("ForestBrush"), StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
        var area = new Polygon { Fill = new SolidColorBrush(Color.FromArgb(34, 127, 139, 108)), IsHitTestVisible = false };
        area.Points.Add(new Point(left, top + plotHeight));

        var hitOverlays = new List<UIElement>();
        var dots = new List<UIElement>();
        var slotWidth = chart.Points.Count <= 1 ? plotWidth : plotWidth / Math.Max(1, chart.Points.Count - 1);

        for (var index = 0; index < chart.Points.Count; index++)
        {
            var point = chart.Points[index];
            var x = left + (chart.Points.Count == 1 ? plotWidth / 2 : plotWidth * index / (chart.Points.Count - 1d));
            var y = top + plotHeight - point.PrimaryValue / maximum * plotHeight;
            polyline.Points.Add(new Point(x, y));
            area.Points.Add(new Point(x, y));
            var isPeak = point.PrimaryValue > 0 && Math.Abs(point.PrimaryValue - maximum) < 0.001;
            var baseSize = isPeak ? 11d : 9d;
            var baseFill = isPeak ? Brush("GoldBrush") : Brushes.White;
            var dot = new Ellipse
            {
                Width = baseSize,
                Height = baseSize,
                Fill = baseFill,
                Stroke = Brush("ForestDarkBrush"),
                StrokeThickness = 2,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(dot, x - baseSize / 2);
            Canvas.SetTop(dot, y - baseSize / 2);
            dots.Add(dot);

            var value = new TextBlock { Text = point.PrimaryValue.ToString("0"), FontSize = 9, Foreground = Brush("ForestDarkBrush"), FontWeight = FontWeights.SemiBold, IsHitTestVisible = false };
            Canvas.SetLeft(value, x - 7); Canvas.SetTop(value, Math.Max(0, y - 19)); canvas.Children.Add(value);
            var label = new TextBlock { Text = point.Label, FontSize = 8, Foreground = Brush("MutedBrush"), Width = 55, TextAlignment = TextAlignment.Center, IsHitTestVisible = false };
            Canvas.SetLeft(label, x - 27.5); Canvas.SetTop(label, height - 25); canvas.Children.Add(label);

            var share = totalVolume <= 0 ? 0 : point.PrimaryValue / totalVolume * 100;
            var hoverSummary = $"Week of {point.Label}: {point.PrimaryValue:0} {chart.Unit} ({share:0.#}% of 9-week load){(isPeak ? " · Peak week" : "")}";
            var hitZone = new Rectangle
            {
                Width = Math.Max(28, slotWidth * 0.85),
                Height = plotHeight + 24,
                Fill = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            Canvas.SetLeft(hitZone, Math.Max(left - 8, x - hitZone.Width / 2));
            Canvas.SetTop(hitZone, top - 12);
            AttachRichToolTip(hitZone,
                $"{chart.Title} — Week of {point.Label}",
                $"{point.PrimaryValue:0} {chart.Unit}",
                string.IsNullOrWhiteSpace(point.Detail) ? null! : point.Detail,
                $"Share of window: {share:0.#}%{(isPeak ? " (Peak load)" : "")}");
            var capturedX = x;
            var capturedY = y;
            hitZone.MouseEnter += (_, _) =>
            {
                crosshair.X1 = capturedX;
                crosshair.X2 = capturedX;
                crosshair.Visibility = Visibility.Visible;
                dot.Width = 14;
                dot.Height = 14;
                dot.Fill = Brush("GoldBrush");
                Canvas.SetLeft(dot, capturedX - 7);
                Canvas.SetTop(dot, capturedY - 7);
                onHover?.Invoke(hoverSummary);
            };
            hitZone.MouseLeave += (_, _) =>
            {
                crosshair.Visibility = Visibility.Collapsed;
                dot.Width = baseSize;
                dot.Height = baseSize;
                dot.Fill = baseFill;
                Canvas.SetLeft(dot, capturedX - baseSize / 2);
                Canvas.SetTop(dot, capturedY - baseSize / 2);
                onLeave?.Invoke();
            };
            if (onSelect is not null)
                hitZone.MouseLeftButtonUp += (_, _) => onSelect(point);
            hitOverlays.Add(hitZone);
        }
        area.Points.Add(new Point(width - right, top + plotHeight));
        canvas.Children.Insert(8, area);
        canvas.Children.Add(crosshair);
        canvas.Children.Add(polyline);
        foreach (var d in dots) canvas.Children.Add(d);
        foreach (var h in hitOverlays) canvas.Children.Add(h);
        return new Viewbox { Height = 196, Stretch = Stretch.Fill, Child = canvas };
    }

    private static UIElement BuildBiColumnChart(BusinessIntelligenceChart chart, Action<string>? onHover, Action? onLeave, Action<BusinessIntelligencePoint>? onSelect)
    {
        var maximum = Math.Max(1, chart.Points.Max(x => x.PrimaryValue));
        var total = chart.Points.Sum(x => x.PrimaryValue);
        var container = new StackPanel();
        var grid = new UniformGrid { Columns = chart.Points.Count, Height = 188 };
        foreach (var point in chart.Points)
        {
            var barColor = point.Label switch
            {
                "Needs review" or "Pending" or "Due for return (90+d)" => Brush("GoldBrush"),
                "Rejected" or "Cancelled" or "Never visited yet" => new SolidColorBrush(Color.FromRgb(196, 108, 96)),
                "Approved" or "Completed" or "Returning regular" => Brush("ForestBrush"),
                _ => Brush("SageBrush")
            };
            var share = total <= 0 ? 0 : point.PrimaryValue / total * 100;
            var bar = new Border
            {
                Height = Math.Max(4, point.PrimaryValue / maximum * 114),
                Background = barColor,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(5, 5, 1, 1)
            };
            var column = new Grid();
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var barStack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            barStack.Children.Add(new TextBlock { Text = point.PrimaryValue.ToString("0"), FontSize = 10, Foreground = Brush("ForestDarkBrush"), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });
            barStack.Children.Add(bar);
            column.Children.Add(barStack);
            var label = new TextBlock { Text = point.Label, FontSize = 8.5, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 7, 0, 0), MaxHeight = 34 };
            Grid.SetRow(label, 1); column.Children.Add(label);

            var columnHost = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4, 4, 4, 2),
                Margin = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                Child = column
            };
            var hoverSummary = $"{point.Label}: {point.PrimaryValue:0} {chart.Unit} ({share:0.#}% of total) — {point.Detail}";
            AttachRichToolTip(columnHost,
                $"{chart.Title} — {point.Label}",
                $"{point.PrimaryValue:0} {chart.Unit} ({share:0.#}%)",
                point.Detail,
                $"Total in chart: {total:0} {chart.Unit}");
            columnHost.MouseEnter += (_, _) =>
            {
                columnHost.Background = Brush("SagePaleBrush");
                bar.BorderBrush = Brush("ForestDarkBrush");
                onHover?.Invoke(hoverSummary);
            };
            columnHost.MouseLeave += (_, _) =>
            {
                columnHost.Background = Brushes.Transparent;
                bar.BorderBrush = Brushes.Transparent;
                onLeave?.Invoke();
            };
            if (onSelect is not null)
                columnHost.MouseLeftButtonUp += (_, _) => onSelect(point);
            grid.Children.Add(columnHost);
        }
        container.Children.Add(grid);
        container.Children.Add(new Border { Height = 1, Background = Brush("LineBrush"), Margin = new Thickness(0, 2, 0, 0) });
        return container;
    }

    private static UIElement BuildBiHorizontalChart(BusinessIntelligenceChart chart, Action<string>? onHover, Action? onLeave, Action<BusinessIntelligencePoint>? onSelect)
    {
        var panel = new StackPanel();
        var maximum = chart.Unit == "%" ? 100 : Math.Max(1, chart.Points.Max(x => x.PrimaryValue));
        if (chart.BenchmarkTarget is { } target)
        {
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            legend.Children.Add(BiLegend(Brush("ForestBrush"), $"Meets target (>= {target:0.#}{chart.Unit})"));
            legend.Children.Add(BiLegend(Brush("GoldBrush"), "Watch"));
            legend.Children.Add(BiLegend(new SolidColorBrush(Color.FromRgb(196, 108, 96)), "Needs action"));
            panel.Children.Add(legend);
        }
        foreach (var point in chart.Points)
        {
            var barBrush = chart.BenchmarkTarget is { } benchmark
                ? (point.PrimaryValue >= benchmark ? Brush("ForestBrush")
                    : point.PrimaryValue >= benchmark * 0.75 ? Brush("GoldBrush")
                    : new SolidColorBrush(Color.FromRgb(196, 108, 96)))
                : Brush("SageBrush");
            var benchmarkNote = chart.BenchmarkTarget is { } tgt
                ? (point.PrimaryValue >= tgt
                    ? $"+{point.PrimaryValue - tgt:0.#}{chart.Unit} above {tgt:0.#}{chart.Unit} target"
                    : $"{tgt - point.PrimaryValue:0.#}{chart.Unit} below {tgt:0.#}{chart.Unit} target")
                : string.Empty;
            var formattedValue = chart.Unit == "%" ? $"{point.PrimaryValue:0.#}%" : $"{point.PrimaryValue:0} {chart.Unit}";
            var clamped = Math.Clamp(point.PrimaryValue, 0, maximum);
            var row = new StackPanel();
            var meta = new Grid();
            meta.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            meta.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            meta.Children.Add(new TextBlock { Text = point.Label, FontSize = 9.5, Foreground = Brush("InkBrush"), FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis });
            var value = new TextBlock { Text = chart.Unit == "%" ? $"{point.PrimaryValue:0.#}%" : $"{point.PrimaryValue:0}", FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = Brush("ForestDarkBrush") };
            Grid.SetColumn(value, 1); meta.Children.Add(value); row.Children.Add(meta);
            var bar = new Grid { Height = 10, Margin = new Thickness(0, 5, 0, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, clamped), GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, maximum - clamped), GridUnitType.Star) });
            bar.Children.Add(new Border { Background = barBrush, CornerRadius = new CornerRadius(5) });
            var track = new Border { Background = new SolidColorBrush(Color.FromRgb(237, 240, 236)), CornerRadius = new CornerRadius(5) };
            Grid.SetColumn(track, 1); bar.Children.Add(track); row.Children.Add(bar);
            if (!string.IsNullOrWhiteSpace(point.Detail))
            {
                var detail = Text(point.Detail, 8, Brush("MutedBrush")); detail.Margin = new Thickness(0, 3, 0, 0); row.Children.Add(detail);
            }

            var rowHost = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 5, 8, 6),
                Margin = new Thickness(-8, 0, -8, 4),
                Cursor = Cursors.Hand,
                Child = row
            };
            var hoverSummary = string.IsNullOrWhiteSpace(benchmarkNote)
                ? $"{point.Label}: {formattedValue} — {point.Detail}"
                : $"{point.Label}: {formattedValue} ({benchmarkNote}) — {point.Detail}";
            AttachRichToolTip(rowHost,
                $"{chart.Title} — {point.Label}",
                formattedValue,
                benchmarkNote,
                point.Detail);
            rowHost.MouseEnter += (_, _) =>
            {
                rowHost.Background = Brush("SagePaleBrush");
                rowHost.BorderBrush = Brush("GoldBrush");
                onHover?.Invoke(hoverSummary);
            };
            rowHost.MouseLeave += (_, _) =>
            {
                rowHost.Background = Brushes.Transparent;
                rowHost.BorderBrush = Brushes.Transparent;
                onLeave?.Invoke();
            };
            if (onSelect is not null)
                rowHost.MouseLeftButtonUp += (_, _) => onSelect(point);
            panel.Children.Add(rowHost);
        }
        return panel;
    }

    private static UIElement BuildBiStackedChart(BusinessIntelligenceChart chart, Action<string>? onHover, Action? onLeave, Action<BusinessIntelligencePoint>? onSelect)
    {
        var panel = new StackPanel();
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        legend.Children.Add(BiLegend(Brush("SageBrush"), chart.PrimaryMetric));
        legend.Children.Add(BiLegend(Brush("GoldBrush"), chart.SecondaryMetric));
        panel.Children.Add(legend);
        var maxTotal = Math.Max(1, chart.Points.Max(x => x.PrimaryValue + x.SecondaryValue));
        foreach (var point in chart.Points)
        {
            var total = point.PrimaryValue + point.SecondaryValue;
            var remainder = Math.Max(0, maxTotal - total);
            var primaryPct = total <= 0 ? 0 : point.PrimaryValue / total * 100;
            var secondaryPct = total <= 0 ? 0 : point.SecondaryValue / total * 100;

            var row = new StackPanel();
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock { Text = point.Label, FontSize = 9.5, Foreground = Brush("InkBrush"), FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis });
            var totalLabel = new TextBlock { Text = $"{total:0} {chart.Unit}", FontSize = 9, Foreground = Brush("ForestDarkBrush"), FontWeight = FontWeights.SemiBold };
            Grid.SetColumn(totalLabel, 1);
            header.Children.Add(totalLabel);
            row.Children.Add(header);

            var bar = new Grid { Height = 10, Margin = new Thickness(0, 5, 0, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, point.PrimaryValue), GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, point.SecondaryValue), GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, remainder), GridUnitType.Star) });
            bar.Children.Add(new Border { Background = Brush("SageBrush"), CornerRadius = point.SecondaryValue == 0 ? new CornerRadius(5) : new CornerRadius(5, 0, 0, 5) });
            var secondaryBar = new Border { Background = Brush("GoldBrush"), CornerRadius = point.PrimaryValue == 0 ? new CornerRadius(5) : new CornerRadius(0, 5, 5, 0) };
            Grid.SetColumn(secondaryBar, 1); bar.Children.Add(secondaryBar);
            var track = new Border { Background = new SolidColorBrush(Color.FromRgb(237, 240, 236)), CornerRadius = total == 0 ? new CornerRadius(5) : new CornerRadius(0, 5, 5, 0) };
            Grid.SetColumn(track, 2); bar.Children.Add(track);
            row.Children.Add(bar);

            var detailText = string.IsNullOrWhiteSpace(point.Detail)
                ? $"{point.PrimaryValue:0} {chart.PrimaryMetric.ToLowerInvariant()} · {point.SecondaryValue:0} {chart.SecondaryMetric.ToLowerInvariant()} · {total:0} total"
                : point.Detail;
            var detail = Text(detailText, 8, Brush("MutedBrush"));
            detail.Margin = new Thickness(0, 3, 0, 0); row.Children.Add(detail);

            var rowHost = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 5, 8, 6),
                Margin = new Thickness(-8, 0, -8, 5),
                Cursor = Cursors.Hand,
                Child = row
            };
            var hoverSummary = $"{point.Label}: {total:0} total — {point.PrimaryValue:0} {chart.PrimaryMetric.ToLowerInvariant()} ({primaryPct:0.#}%) · {point.SecondaryValue:0} {chart.SecondaryMetric.ToLowerInvariant()} ({secondaryPct:0.#}%)";
            AttachRichToolTip(rowHost,
                $"{chart.Title} — {point.Label}",
                $"{total:0} {chart.Unit}",
                $"{chart.PrimaryMetric}: {point.PrimaryValue:0} ({primaryPct:0.#}%)",
                $"{chart.SecondaryMetric}: {point.SecondaryValue:0} ({secondaryPct:0.#}%)",
                point.Detail);
            rowHost.MouseEnter += (_, _) =>
            {
                rowHost.Background = Brush("SagePaleBrush");
                rowHost.BorderBrush = Brush("GoldBrush");
                onHover?.Invoke(hoverSummary);
            };
            rowHost.MouseLeave += (_, _) =>
            {
                rowHost.Background = Brushes.Transparent;
                rowHost.BorderBrush = Brushes.Transparent;
                onLeave?.Invoke();
            };
            if (onSelect is not null)
                rowHost.MouseLeftButtonUp += (_, _) => onSelect(point);
            panel.Children.Add(rowHost);
        }
        return panel;
    }

    private void ShowBiDrillDownDialog(string chartTitle, string sliceLabel)
    {
        var result = _biController.GetDrillDown(Data, chartTitle, sliceLabel, DateTime.Today);
        var dialog = new Window
        {
            Owner = this,
            Title = $"{result.ChartTitle} — {result.SliceLabel}",
            Width = 880,
            MaxHeight = 660,
            MinHeight = 360,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            ShowInTaskbar = false,
            Background = Brushes.Transparent
        };

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var headerStack = new StackPanel();
        headerStack.Children.Add(Text(result.ChartTitle.ToUpperInvariant(), 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
        headerStack.Children.Add(new TextBlock
        {
            Text = result.SliceLabel,
            FontFamily = DisplayFont,
            FontSize = 21,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("ForestDarkBrush"),
            Margin = new Thickness(0, 3, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        var summaryText = Text(result.Summary, 11, Brush("InkBrush"));
        summaryText.Margin = new Thickness(0, 4, 0, 0);
        headerStack.Children.Add(summaryText);

        var header = new Border
        {
            Padding = new Thickness(24, 20, 24, 14),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = headerStack
        };
        layout.Children.Add(header);

        var body = new StackPanel { Margin = new Thickness(24, 14, 24, 14) };
        body.Children.Add(new Border
        {
            Background = Brush("GoldSoftBrush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 0, 12),
            Child = Text($"Tip: {result.ActionTip}", 9.5, Brush("ForestDarkBrush"))
        });

        if (result.Rows.Count == 0)
        {
            body.Children.Add(EmptyState("check", $"No records in \"{result.SliceLabel}\"",
                "There are currently zero clinic records matching this bar."));
        }
        else
        {
            var table = Table(result.Rows,
                Column(result.Header1, nameof(BiDrillDownRow.Col1), 165),
                Column(result.Header2, nameof(BiDrillDownRow.Col2), 165),
                Column(result.Header3, nameof(BiDrillDownRow.Col3), 210),
                Column(result.Header4, nameof(BiDrillDownRow.Col4), 130),
                Column(result.Header5, nameof(BiDrillDownRow.Col5), 140));
            table.MaxHeight = 330;
            body.Children.Add(new Border
            {
                BorderBrush = Brush("LineBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Child = table
            });
        }

        Grid.SetRow(body, 1);
        layout.Children.Add(body);

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 6, 24, 20) };
        if (string.Equals(result.ChartTitle, "Client retention & repeat visits", StringComparison.OrdinalIgnoreCase) && PageIncluded("reminders"))
        {
            var remindersBtn = ActionButton("Open Reminders", (_, _) => { dialog.Close(); Navigate("reminders"); }, false);
            remindersBtn.Margin = new Thickness(0, 0, 8, 0);
            footer.Children.Add(remindersBtn);
        }
        if (!string.IsNullOrWhiteSpace(result.TargetPage) && PageIncluded(result.TargetPage))
        {
            var navBtn = ActionButton(result.TargetPageLabel, (_, _) => { dialog.Close(); Navigate(result.TargetPage); });
            navBtn.Margin = new Thickness(0, 0, 8, 0);
            footer.Children.Add(navBtn);
        }
        var closeBtn = ActionButton("Close", (_, _) => dialog.Close(), false);
        footer.Children.Add(closeBtn);
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);

        dialog.Content = new Border
        {
            Margin = new Thickness(16),
            Background = Brushes.White,
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Color.FromRgb(16, 29, 22),
                BlurRadius = 28,
                ShadowDepth = 8,
                Opacity = 0.24
            },
            Child = layout
        };
        dialog.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            dialog.Close();
            args.Handled = true;
        };

        SetModalState(true);
        try { dialog.ShowDialog(); }
        finally { SetModalState(false); }
    }

    private static Border BiLegend(Brush color, string label) => new()
    {
        Margin = new Thickness(0, 0, 14, 0),
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new Border { Width = 9, Height = 9, Background = color, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 1, 5, 0) },
                new TextBlock { Text = label, FontSize = 8, Foreground = Brush("MutedBrush") }
            }
        }
    };
}
