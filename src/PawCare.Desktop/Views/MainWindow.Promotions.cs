using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private string _promotionStageTab = "All";
    private string? _selectedPromotionId;

    private void NavigatePromotions(string stageTab, string? selectPromotionId = null)
    {
        _promotionStageTab = stageTab;
        if (selectPromotionId is not null) _selectedPromotionId = selectPromotionId;
        Navigate("promotions");
    }

    private UIElement BuildPromotionsPage()
    {
        var today = DateTime.Today;
        var isAdmin = _session.Role == UserRole.Admin;
        var isReadOnlyManager = _session.Role == UserRole.Manager;
        var root = VerticalPage();

        var headerActions = new List<UIElement>();
        if (isAdmin)
            headerActions.Add(ActionButton("Email settings", (_, _) => OpenEmailSettingsDialog(), false));
        if ((isAdmin || isReadOnlyManager) && PageIncluded("reports"))
            headerActions.Add(ActionButton("View BI analytics", (_, _) => Navigate("reports"), false));
        if (!isReadOnlyManager)
        {
            headerActions.Add(ActionButton("Archived campaigns", (_, _) => OpenArchivedPromotions(), false));
            headerActions.Add(ActionButton("＋ New campaign", (_, _) => OpenPromotionDialog()));
        }

        root.Children.Add(PageHeader(
            isAdmin ? "Promotions & campaign approvals" : isReadOnlyManager ? "Promotional oversight" : "Promotional offers",
            isAdmin
                ? "Review submitted offers, enforce marketing consent, oversee active delivery, and track conversion."
                : isReadOnlyManager
                    ? "Monitor active campaigns, consent pools, reach, and promo conversions (read-only oversight)."
                    : "Create consent-aware offers, submit drafts for administrator approval, deliver active campaigns, and log verified claims.",
            headerActions.ToArray()));

        var activeDeliverable = Data.Promotions.Count(x => PromotionWorkflowService.CanDeliver(x, today));
        var waitingReview = Data.Promotions.Count(x => x.Approval == "Needs review");
        var rejectedCount = Data.Promotions.Count(x => x.Approval == "Rejected");
        var readyToStart = Data.Promotions.Count(x => PromotionWorkflowService.CanStart(x, _session.Role, today));
        var expiredActive = Data.Promotions.Count(x => x.Approval == "Approved" && x.Status == "Active" && today > x.EndDate.Date);
        var totalReach = Data.Promotions.Sum(x => x.Reach);
        var totalClaims = Data.Promotions.Sum(x => x.Claims);
        var conversion = totalReach == 0 ? 0 : (int)Math.Round(totalClaims * 100d / totalReach);

        var activeSubtitle = readyToStart > 0
            ? $"{readyToStart} scheduled ready to start"
            : expiredActive > 0
                ? $"{expiredActive} past end date"
                : "Within active schedule";
        root.Children.Add(Metrics(
            MetricCard("promotion", activeDeliverable.ToString(), "Deliverable today", activeSubtitle, Brush("SageSoftBrush")),
            MetricCard("audit", waitingReview.ToString(), "Waiting for review", isAdmin ? "Needs your decision" : "Pending admin review", Brush("GoldSoftBrush")),
            MetricCard("clients", totalReach.ToString(), "Clients reached", $"{totalClaims} verified claims", new SolidColorBrush(Color.FromRgb(232, 242, 244))),
            MetricCard("reports", $"{conversion}%", "Portfolio conversion", "Claims divided by reach", Brush("SageSoftBrush"))));

        // Role-aware attention banner for immediate navigation to priority work
        var attentionBanner = BuildPromotionAttentionBanner(isAdmin, waitingReview, rejectedCount, readyToStart, expiredActive);
        if (attentionBanner is not null) root.Children.Add(attentionBanner);

        // Stage tabs with live counts
        var tabDefinitions = new (string Key, string Label, int Count)[]
        {
            ("All", "All campaigns", Data.Promotions.Count),
            ("Needs review", "Needs review", waitingReview),
            ("Active", "Active", Data.Promotions.Count(x => x.Approval == "Approved" && x.Status == "Active")),
            ("Drafts & revisions", "Drafts & revisions", Data.Promotions.Count(x => x.Approval is "Draft" or "Rejected")),
            ("Scheduled", "Scheduled", Data.Promotions.Count(x => x.Approval == "Approved" && x.Status == "Scheduled")),
            ("Completed", "Completed", Data.Promotions.Count(x => x.Status == "Completed"))
        };
        if (tabDefinitions.All(x => x.Key != _promotionStageTab)) _promotionStageTab = "All";

        var tabButtons = new Dictionary<string, Button>(StringComparer.Ordinal);
        var tabStrip = new WrapPanel { Orientation = Orientation.Horizontal };

        var search = new TextBox { ToolTip = "Search campaign, code, audience, creator or reviewer" };
        var channelFilter = ChoiceFilter(new[] { "All channels" }.Concat(PromotionWorkflowService.SupportedChannels));
        var audienceFilter = ChoiceFilter(new[] { "All audiences" }.Concat(PromotionWorkflowService.SupportedAudiences));
        var resultSummary = Text(string.Empty, 9, Brush("MutedBrush"));
        resultSummary.VerticalAlignment = VerticalAlignment.Bottom;
        resultSummary.Margin = new Thickness(12, 0, 0, 9);

        var table = Table(Data.Promotions,
            Column("CAMPAIGN", nameof(PromotionRecord.Name), 165),
            Column("OFFER & CODE", nameof(PromotionRecord.OfferSummary), 135),
            Column("SCHEDULE", nameof(PromotionRecord.Schedule), 140),
            Column("STATUS", nameof(PromotionRecord.EffectiveStatus), 88),
            Column("REVIEW", nameof(PromotionRecord.ReviewStatus), 150),
            Column("PERFORMANCE", nameof(PromotionRecord.Performance), 165));
        table.MinHeight = 360;

        var inspectorHost = new ContentControl();
        var view = ResetView(Data.Promotions);

        void RenderInspector(PromotionRecord? selected)
        {
            _selectedPromotionId = selected?.Id;
            inspectorHost.Content = BuildPromotionInspector(selected, today, isAdmin);
        }

        void UpdateTabVisuals()
        {
            foreach (var pair in tabButtons)
            {
                var isActive = pair.Key == _promotionStageTab;
                var highlightPending = !isActive && ((isAdmin && pair.Key == "Needs review" && waitingReview > 0) ||
                                                     (!isAdmin && pair.Key == "Drafts & revisions" && rejectedCount > 0));
                pair.Value.Background = isActive ? Brush("GoldBrush") : highlightPending ? Brush("GoldSoftBrush") : Brushes.White;
                pair.Value.BorderBrush = isActive ? Brush("GoldBrush") : highlightPending ? Brush("GoldBrush") : Brush("LineBrush");
                pair.Value.Foreground = Brush("ForestDarkBrush");
            }
        }

        void ApplyFilters()
        {
            var term = search.Text.Trim();
            var channel = channelFilter.SelectedItem?.ToString();
            var audience = audienceFilter.SelectedItem?.ToString();
            view.Filter = item => item is PromotionRecord p &&
                MatchesPromotionStage(p, _promotionStageTab) &&
                (string.IsNullOrEmpty(term) || Contains(p.Name, term) || Contains(p.Code, term) || Contains(p.OfferValue, term) ||
                 Contains(p.Audience, term) || Contains(p.CreatedBy, term) || Contains(p.SubmittedBy, term) || Contains(p.ApprovedBy, term)) &&
                (channel == "All channels" || p.Channel == channel) &&
                (audience == "All audiences" || p.Audience == audience);

            var visible = view.Cast<PromotionRecord>().ToArray();
            resultSummary.Text = visible.Length == 1 ? "Showing 1 campaign" : $"Showing {visible.Length} campaigns";

            var nextSelection = visible.FirstOrDefault(x => x.Id == _selectedPromotionId) ?? visible.FirstOrDefault();
            if (!ReferenceEquals(table.SelectedItem, nextSelection))
                table.SelectedItem = nextSelection;
            RenderInspector(nextSelection);
        }

        foreach (var tab in tabDefinitions)
        {
            var key = tab.Key;
            var button = new Button
            {
                Content = $"{tab.Label} ({tab.Count})",
                Style = (Style)Application.Current.FindResource("OutlineButton"),
                Padding = new Thickness(12, 7, 12, 7),
                MinHeight = 34,
                MinWidth = 0,
                FontSize = 11,
                Margin = new Thickness(0, 0, 8, 4)
            };
            button.Click += (_, _) =>
            {
                _promotionStageTab = key;
                UpdateTabVisuals();
                ApplyFilters();
            };
            tabButtons[key] = button;
            tabStrip.Children.Add(button);
        }

        root.Children.Add(new Border
        {
            Background = Brush("SagePaleBrush"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8, 8, 8, 4),
            Margin = new Thickness(0, 0, 0, 12),
            Child = tabStrip
        });

        search.TextChanged += (_, _) => ApplyFilters();
        channelFilter.SelectionChanged += (_, _) => ApplyFilters();
        audienceFilter.SelectionChanged += (_, _) => ApplyFilters();
        table.SelectionChanged += (_, _) => RenderInspector(table.SelectedItem as PromotionRecord);
        table.MouseDoubleClick += (_, _) =>
        {
            if (!isReadOnlyManager && table.SelectedItem is PromotionRecord record)
                OpenPromotionDialog(record);
        };

        root.Children.Add(BuildPromotionFilterBar(search, channelFilter, audienceFilter, resultSummary));

        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.42, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.98, GridUnitType.Star), MinWidth = 340 });

        var tablePanel = Panel(table, new Thickness(0));
        tablePanel.VerticalAlignment = VerticalAlignment.Top;
        split.Children.Add(tablePanel);

        Grid.SetColumn(inspectorHost, 2);
        split.Children.Add(inspectorHost);
        root.Children.Add(split);

        UpdateTabVisuals();
        ApplyFilters();
        return root;
    }

    private Border? BuildPromotionAttentionBanner(bool isAdmin, int waitingReview, int rejectedCount, int readyToStart, int expiredActive)
    {
        string? title = null;
        string? detail = null;
        string? buttonLabel = null;
        string? targetTab = null;
        Brush bg = Brush("GoldSoftBrush");

        if (isAdmin && waitingReview > 0)
        {
            title = $"{waitingReview} campaign{(waitingReview == 1 ? "" : "s")} waiting for administrator review";
            detail = "Approve ready offers or request clear revisions before front-desk delivery can begin.";
            buttonLabel = "Open review queue";
            targetTab = "Needs review";
        }
        else if (!isAdmin && rejectedCount > 0)
        {
            title = $"{rejectedCount} campaign{(rejectedCount == 1 ? "" : "s")} returned with requested changes";
            detail = "Review the administrator note, update the campaign terms, and submit again for approval.";
            buttonLabel = "View revisions needed";
            targetTab = "Drafts & revisions";
            bg = new SolidColorBrush(Color.FromRgb(248, 233, 231));
        }
        else if (readyToStart > 0)
        {
            title = $"{readyToStart} approved campaign{(readyToStart == 1 ? " is" : "s are")} ready to start today";
            detail = "Open the Scheduled tab to launch the campaign and unlock consented audience delivery.";
            buttonLabel = "View scheduled";
            targetTab = "Scheduled";
        }
        else if (expiredActive > 0)
        {
            title = $"{expiredActive} active campaign{(expiredActive == 1 ? " has" : "s have")} passed the scheduled end date";
            detail = "Complete expired campaigns to close delivery while preserving verified reach and claim metrics.";
            buttonLabel = "Review active";
            targetTab = "Active";
        }

        if (title is null || targetTab is null) return null;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(Text(title, 11, Brush("ForestDarkBrush"), FontWeights.SemiBold));
        copy.Children.Add(Text(detail!, 9.5, Brush("InkBrush")));
        grid.Children.Add(copy);

        var jump = ActionButton(buttonLabel!, (_, _) => NavigatePromotions(targetTab), false);
        jump.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(jump, 1);
        grid.Children.Add(jump);

        return new Border
        {
            Background = bg,
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 14),
            Child = grid
        };
    }

    private static Border BuildPromotionFilterBar(TextBox search, ComboBox channelFilter, ComboBox audienceFilter, TextBlock resultSummary)
    {
        var toolbar = new Grid();
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var controls = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };

        search.Style = (Style)Application.Current.FindResource("FieldTextBox");
        search.Width = 280;
        search.Height = 38;
        search.Padding = new Thickness(36, 8, 12, 8);
        var searchHost = new Grid { Margin = new Thickness(0, 5, 0, 0) };
        searchHost.Children.Add(search);
        var searchIcon = CreateIcon("search", Brush("MutedBrush"), 15);
        searchIcon.HorizontalAlignment = HorizontalAlignment.Left;
        searchIcon.Margin = new Thickness(12, 0, 0, 0);
        searchIcon.IsHitTestVisible = false;
        searchHost.Children.Add(searchIcon);
        var watermark = Text(search.ToolTip?.ToString() ?? "Search campaigns", 10, Brush("MutedBrush"));
        watermark.VerticalAlignment = VerticalAlignment.Center;
        watermark.Margin = new Thickness(37, 0, 10, 0);
        watermark.IsHitTestVisible = false;
        searchHost.Children.Add(watermark);
        search.TextChanged += (_, _) => watermark.Visibility = string.IsNullOrWhiteSpace(search.Text) ? Visibility.Visible : Visibility.Collapsed;

        var searchGroup = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        searchGroup.Children.Add(Text("SEARCH CAMPAIGNS", 8, Brush("MutedBrush"), FontWeights.SemiBold));
        searchGroup.Children.Add(searchHost);
        controls.Children.Add(searchGroup);

        channelFilter.Style = (Style)Application.Current.FindResource("FieldComboBox");
        channelFilter.Width = 140;
        channelFilter.Height = 38;
        channelFilter.Margin = new Thickness(0, 5, 0, 0);
        var channelGroup = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        channelGroup.Children.Add(Text("CHANNEL", 8, Brush("MutedBrush"), FontWeights.SemiBold));
        channelGroup.Children.Add(channelFilter);
        controls.Children.Add(channelGroup);

        audienceFilter.Style = (Style)Application.Current.FindResource("FieldComboBox");
        audienceFilter.Width = 195;
        audienceFilter.Height = 38;
        audienceFilter.Margin = new Thickness(0, 5, 0, 0);
        var audienceGroup = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        audienceGroup.Children.Add(Text("AUDIENCE", 8, Brush("MutedBrush"), FontWeights.SemiBold));
        audienceGroup.Children.Add(audienceFilter);
        controls.Children.Add(audienceGroup);

        toolbar.Children.Add(controls);
        Grid.SetColumn(resultSummary, 1);
        toolbar.Children.Add(resultSummary);

        return new Border
        {
            Background = Brushes.White,
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 11, 14, 11),
            Margin = new Thickness(0, 0, 0, 12),
            Child = toolbar
        };
    }

    private Border BuildPromotionInspector(PromotionRecord? record, DateTime today, bool isAdmin)
    {
        if (record is null)
        {
            var empty = new StackPanel();
            empty.Children.Add(EmptyState("promotion", "No campaign selected", "Select a campaign from the list or create a new draft to see details and workflow actions."));
            var create = ActionButton("＋ Create campaign", (_, _) => OpenPromotionDialog());
            create.HorizontalAlignment = HorizontalAlignment.Center;
            create.Margin = new Thickness(0, 4, 0, 8);
            empty.Children.Add(create);
            var emptyPanel = Panel(empty);
            emptyPanel.VerticalAlignment = VerticalAlignment.Top;
            return emptyPanel;
        }

        var stats = PromotionWorkflowService.GetAudienceStats(Data, record, today);
        var canEdit = PromotionWorkflowService.CanEdit(record, _session.Role);
        var canSubmit = PromotionWorkflowService.CanSubmit(record, _session.Role);
        var canDecide = PromotionWorkflowService.CanApproveOrReject(record, _session.Role);
        var canStart = PromotionWorkflowService.CanStart(record, _session.Role, today);
        var canComplete = PromotionWorkflowService.CanComplete(record, _session.Role, today);
        var canDeliver = PromotionWorkflowService.CanDeliver(record, today);
        var canDeliverEmail = PromotionWorkflowService.CanDeliverEmail(record, today);
        var canRecordMetrics = PromotionWorkflowService.CanRecordMetrics(record, _session.Role);
        var canArchive = PromotionWorkflowService.CanArchive(record, _session.Role);
        var isExpiredActive = record.Approval == "Approved" && record.Status == "Active" && today > record.EndDate.Date;

        var panel = new StackPanel();

        // 1. Header & badges
        var badges = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        badges.Children.Add(StatusPill(record.EffectiveStatus, record.EffectiveStatus switch
        {
            "Active" => Brush("SageSoftBrush"),
            "Expired" => new SolidColorBrush(Color.FromRgb(248, 233, 231)),
            "Scheduled" => new SolidColorBrush(Color.FromRgb(232, 242, 244)),
            "Completed" => Brush("SagePaleBrush"),
            _ => Brush("SagePaleBrush")
        }, record.EffectiveStatus == "Expired" ? Brush("DangerBrush") : Brush("ForestDarkBrush")));
        badges.Children.Add(StatusPill(record.Approval, record.Approval switch
        {
            "Approved" => Brush("SageSoftBrush"),
            "Needs review" => Brush("GoldSoftBrush"),
            "Rejected" => new SolidColorBrush(Color.FromRgb(248, 233, 231)),
            _ => Brush("SagePaleBrush")
        }, record.Approval == "Rejected" ? Brush("DangerBrush") : Brush("ForestDarkBrush")));
        badges.Children.Add(StatusPill(record.Code, Brush("ForestBrush"), Brushes.White));
        panel.Children.Add(badges);

        panel.Children.Add(new TextBlock
        {
            Text = record.Name,
            FontFamily = DisplayFont,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("ForestDarkBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        var offerSubtitle = Text($"{record.OfferValue} · {record.Channel} · {record.Schedule}", 10, Brush("MutedBrush"));
        offerSubtitle.Margin = new Thickness(0, 3, 0, 12);
        panel.Children.Add(offerSubtitle);

        // 2. Review feedback or lifecycle notice
        if (record.Approval == "Rejected" && !string.IsNullOrWhiteSpace(record.RejectionReason))
        {
            var note = new StackPanel();
            note.Children.Add(Text($"Changes requested by {EmptyLabel(record.ApprovedBy)}", 9.5, Brush("DangerBrush"), FontWeights.SemiBold));
            var reasonText = Text(record.RejectionReason, 10, Brush("InkBrush"));
            reasonText.Margin = new Thickness(0, 3, 0, 0);
            note.Children.Add(reasonText);
            panel.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(252, 240, 239)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(232, 196, 192)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 12),
                Child = note
            });
        }
        else if (record.Approval == "Needs review")
        {
            var submittedTime = record.SubmittedUtc?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? "Recently";
            panel.Children.Add(new Border
            {
                Background = Brush("GoldSoftBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = Text(isAdmin
                    ? $"Submitted by {EmptyLabel(record.SubmittedBy)} ({submittedTime}). Review terms below, then approve or request changes."
                    : $"Submitted by {EmptyLabel(record.SubmittedBy)} ({submittedTime}). Waiting for a branch administrator to review.",
                    9.5, Brush("ForestDarkBrush"))
            });
        }
        else if (record.Status == "Scheduled" && today < record.StartDate.Date)
        {
            var daysUntil = (record.StartDate.Date - today).Days;
            panel.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(232, 242, 244)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = Text($"Approved by {EmptyLabel(record.ApprovedBy)}. Scheduled to start on {record.StartDate:MMMM d, yyyy} ({daysUntil} day{(daysUntil == 1 ? "" : "s")} away).",
                    9.5, Brush("ForestDarkBrush"))
            });
        }
        else if (isExpiredActive)
        {
            panel.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(252, 240, 239)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = Text($"Delivery ended on {record.EndDate:MMMM d, yyyy}. Complete this campaign to finalize its lifecycle; verified claims can still be reconciled afterward.",
                    9.5, Brush("DangerBrush"))
            });
        }

        // 3. Key details & Goal
        var detailsCard = new StackPanel();
        detailsCard.Children.Add(InspectorMetaRow("Audience", record.Audience));
        detailsCard.Children.Add(InspectorMetaRow("Created by", EmptyLabel(record.CreatedBy)));
        if (!string.IsNullOrWhiteSpace(record.ApprovedBy) && record.Approval == "Approved")
            detailsCard.Children.Add(InspectorMetaRow("Approved by", $"{record.ApprovedBy} ({record.ApprovedUtc?.ToLocalTime():MMM d, yyyy})"));
        if (record.LaunchedUtc is not null)
            detailsCard.Children.Add(InspectorMetaRow("Launched", record.LaunchedUtc.Value.ToLocalTime().ToString("MMM d, yyyy h:mm tt")));
        if (record.CompletedUtc is not null)
            detailsCard.Children.Add(InspectorMetaRow("Completed", record.CompletedUtc.Value.ToLocalTime().ToString("MMM d, yyyy h:mm tt")));
        var goalHeader = Text("GOAL", 8, Brush("MutedBrush"), FontWeights.SemiBold);
        goalHeader.Margin = new Thickness(0, 8, 0, 3);
        detailsCard.Children.Add(goalHeader);
        detailsCard.Children.Add(Text(string.IsNullOrWhiteSpace(record.Goal) ? "No campaign goal recorded." : record.Goal, 10, Brush("InkBrush")));
        panel.Children.Add(new Border
        {
            Background = Brush("CreamBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 12),
            Child = detailsCard
        });

        // 4. Audience Readiness & Measured Performance
        var perfSection = new StackPanel();
        var audienceTop = new Grid();
        audienceTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        audienceTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        audienceTop.Children.Add(Text("CONSENTED AUDIENCE & RESULTS", 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
        var previewLink = new Button
        {
            Content = "Audience breakdown",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brush("ForestBrush"),
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand,
            Padding = new Thickness(4, 0, 4, 0)
        };
        previewLink.Click += (_, _) => PreviewPromotionAudience(record);
        Grid.SetColumn(previewLink, 1);
        audienceTop.Children.Add(previewLink);
        perfSection.Children.Add(audienceTop);

        var readiness = Text($"{stats.EligibleCount} consented eligible · {stats.RemainingEmailCount} Gmail / email ready", 9.5, Brush("InkBrush"));
        readiness.Margin = new Thickness(0, 5, 0, 8);
        perfSection.Children.Add(readiness);

        perfSection.Children.Add(ProgressRow(
            $"Conversion ({record.Claims} claims / {record.Reach} reached)",
            Math.Clamp(record.Conversion, 0, 100), 100, record.Conversion >= 15, true));
        panel.Children.Add(new Border
        {
            Background = Brush("SagePaleBrush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10, 12, 8),
            Margin = new Thickness(0, 0, 0, 14),
            Child = perfSection
        });

        // 5. Contextual Next Step & Grouped Actions
        if (_session.Role == UserRole.Manager)
        {
            panel.Children.Add(Text("MANAGER OVERSIGHT", 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
            var managerHint = Text("Read-only campaign monitor. Receptionists draft and send approved batches, while Branch Admin approves offers.", 9.5, Brush("MutedBrush"));
            managerHint.Margin = new Thickness(0, 6, 0, 10);
            panel.Children.Add(managerHint);
            if (PageIncluded("reports"))
                panel.Children.Add(CompactButton("Open BI conversion graphs", (_, _) => Navigate("reports"), true));
            return Panel(panel, new Thickness(18));
        }

        panel.Children.Add(Text("NEXT STEP", 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
        var primaryActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
        var completeShownAsPrimary = false;

        if (canDecide)
        {
            primaryActions.Children.Add(CompactButton("Approve campaign", (_, _) => DecidePromotion(record, true), true));
            primaryActions.Children.Add(CompactButton("Request changes", (_, _) => DecidePromotion(record, false), false));
        }
        else if (canSubmit)
        {
            primaryActions.Children.Add(CompactButton(record.Approval == "Rejected" ? "Resubmit for approval" : "Submit for approval", (_, _) => SubmitPromotion(record), true));
        }
        else if (canStart)
        {
            primaryActions.Children.Add(CompactButton("Start campaign now", (_, _) => StartPromotion(record), true));
        }
        else if (canDeliver)
        {
            var smtpReady = EmailDeliveryService.IsConfigured;
            var deliverLabel = $"{(smtpReady ? "Send Gmail batch" : "Prepare email batch")} ({stats.RemainingEmailCount})";
            primaryActions.Children.Add(CompactButton(deliverLabel, (_, _) => OpenCampaignDelivery(record), true));
        }
        else if (canComplete && (isExpiredActive || record.Status == "Scheduled"))
        {
            primaryActions.Children.Add(CompactButton("Complete campaign", (_, _) => CompletePromotion(record), true));
            completeShownAsPrimary = true;
        }
        else
        {
            var statusHint = record.Approval == "Needs review"
                ? "Waiting for administrator decision."
                : record.Status == "Scheduled"
                    ? $"Ready to launch on {record.StartDate:MMM d, yyyy}."
                    : "Campaign completed. Duplicate it to run a new cycle.";
            primaryActions.Children.Add(Text(statusHint, 10, Brush("MutedBrush")));
        }
        panel.Children.Add(primaryActions);

        // Delivery & Performance actions (only when approved Active / Completed)
        if (canRecordMetrics)
        {
            panel.Children.Add(Text("DELIVERY & PERFORMANCE", 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
            var metricActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
            if (canDeliverEmail)
                metricActions.Children.Add(CompactButton("Email one client", (_, _) => OpenPromotionEmail(record), false));
            metricActions.Children.Add(CompactButton("Record claim", (_, _) => RecordPromotionMetric(record, true), false));
            metricActions.Children.Add(CompactButton("Record external reach", (_, _) => RecordPromotionMetric(record, false), false));
            if (canComplete && !completeShownAsPrimary)
                metricActions.Children.Add(CompactButton("Complete campaign", (_, _) => CompletePromotion(record), false));
            panel.Children.Add(metricActions);
        }

        // Manage actions
        panel.Children.Add(Text("MANAGE CAMPAIGN", 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
        var manageActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (canEdit)
            manageActions.Children.Add(CompactButton("Edit terms", (_, _) => OpenPromotionDialog(record), false));
        else
            manageActions.Children.Add(CompactButton("View summary", (_, _) => OpenPromotionSummary(record), false));
        manageActions.Children.Add(CompactButton("Duplicate as draft", (_, _) => OpenPromotionDialog(duplicateFrom: record), false));
        if (canArchive)
            manageActions.Children.Add(CompactButton("Archive", (_, _) => ArchivePromotion(record), false));
        panel.Children.Add(manageActions);

        var border = Panel(panel, new Thickness(18));
        border.VerticalAlignment = VerticalAlignment.Top;
        return border;
    }

    private static bool MatchesPromotionStage(PromotionRecord promotion, string stage) => stage switch
    {
        "Needs review" => promotion.Approval == "Needs review",
        "Active" => promotion.Approval == "Approved" && promotion.Status == "Active",
        "Drafts & revisions" => promotion.Approval is "Draft" or "Rejected",
        "Scheduled" => promotion.Approval == "Approved" && promotion.Status == "Scheduled",
        "Completed" => promotion.Status == "Completed",
        _ => true
    };

    private static Border StatusPill(string label, Brush background, Brush foreground) => new()
    {
        Background = background,
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(9, 4, 9, 4),
        Margin = new Thickness(0, 0, 6, 4),
        Child = Text(label, 8.5, foreground, FontWeights.SemiBold)
    };

    private static Grid InspectorMetaRow(string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(Text(label, 9, Brush("MutedBrush"), FontWeights.SemiBold));
        var val = Text(value, 9.5, Brush("InkBrush"));
        Grid.SetColumn(val, 1);
        grid.Children.Add(val);
        return grid;
    }

    private static Button CompactButton(string label, RoutedEventHandler handler, bool primary)
    {
        var button = new Button
        {
            Content = label,
            Style = (Style)Application.Current.FindResource(primary ? "PrimaryButton" : "OutlineButton"),
            Padding = new Thickness(12, 7, 12, 7),
            MinHeight = 34,
            MinWidth = 0,
            FontSize = 11,
            Margin = new Thickness(0, 0, 8, 8)
        };
        button.Click += handler;
        return button;
    }

    private void OpenPromotionDialog(PromotionRecord? existing = null, PromotionRecord? duplicateFrom = null)
    {
        if (!RequireSubscribed("promotions")) return;
        if (_session.Role is not (UserRole.Receptionist or UserRole.Admin)) return;
        if (existing?.Status is "Active" or "Completed")
        {
            OpenPromotionSummary(existing);
            return;
        }

        var source = existing ?? duplicateFrom;
        var suggestedCode = existing?.Code ?? (duplicateFrom is null ? string.Empty : SuggestDuplicateCode(duplicateFrom.Code));
        var suggestedStart = existing?.StartDate ?? DateTime.Today.AddDays(2);
        var suggestedEnd = existing?.EndDate ?? DateTime.Today.AddDays(32);

        var subtitle = existing switch
        {
            { Approval: "Rejected" } => $"Revise the campaign and save, then resubmit it for review. Reviewer note: {existing.RejectionReason}",
            { Approval: "Needs review" } => "Changing campaign terms returns this submitted offer to Draft so it can be re-reviewed cleanly.",
            { Approval: "Approved" } => "Changing terms on a scheduled campaign returns it to Draft for a new administrator approval.",
            _ => duplicateFrom is not null
                ? $"Creating a fresh draft based on {duplicateFrom.Name}. Choose a unique offer code and updated dates."
                : "Define a measurable, consent-aware campaign, save it as a draft, then submit it for approval."
        };

        var dialog = new RecordDialog(this,
            existing is null ? (duplicateFrom is null ? "Create promotional campaign" : "Duplicate campaign as draft") : "Edit promotional campaign",
            subtitle,
            [
                new("name", "Campaign name", Value: existing?.Name ?? (duplicateFrom is null ? null : $"{duplicateFrom.Name} (Copy)")),
                new("code", "Offer code", Value: suggestedCode, Help: "3–24 letters, numbers, hyphens, or underscores (must be unique)."),
                new("value", "Offer value", Value: source?.OfferValue, Help: "Example: 20% off or ₱500 off"),
                new("audience", "Audience segment", FieldKind.Choice, source?.Audience ?? PromotionWorkflowService.SupportedAudiences[0], PromotionWorkflowService.SupportedAudiences),
                new("channel", "Delivery channel", FieldKind.Choice, source?.Channel ?? PromotionWorkflowService.SupportedChannels[0], PromotionWorkflowService.SupportedChannels),
                new("status", "Delivery status", FieldKind.ReadOnly, existing?.Status ?? "Draft"),
                new("start", "Start date", FieldKind.Date, suggestedStart),
                new("end", "End date", FieldKind.Date, suggestedEnd),
                new("approval", "Review status", FieldKind.ReadOnly, existing?.ReviewStatus ?? "Draft"),
                new("createdBy", "Created by", FieldKind.ReadOnly, existing?.CreatedBy ?? _session.Name),
                new("goal", "Campaign goal", FieldKind.Multiline, source?.Goal, SpanColumns: true),
                new("consent", "Send only to clients with valid communication consent for the selected channel.", FieldKind.CheckBox, true, SpanColumns: true)
            ],
            confirmLabel: existing is null ? "Save draft" : "Save changes",
            validate: values =>
            {
                if (values["consent"] is not true) return "Confirm that this campaign will use only consented client records.";
                var candidate = new PromotionRecord
                {
                    Id = existing?.Id ?? string.Empty,
                    Name = Convert.ToString(values["name"])?.Trim() ?? string.Empty,
                    Code = (Convert.ToString(values["code"]) ?? string.Empty).Trim().ToUpperInvariant(),
                    OfferValue = Convert.ToString(values["value"])?.Trim() ?? string.Empty,
                    Audience = Convert.ToString(values["audience"]) ?? string.Empty,
                    Channel = Convert.ToString(values["channel"]) ?? string.Empty,
                    StartDate = values["start"] as DateTime? ?? DateTime.Today,
                    EndDate = values["end"] as DateTime? ?? DateTime.Today,
                    Goal = Convert.ToString(values["goal"])?.Trim() ?? string.Empty
                };
                return PromotionWorkflowService.ValidateForSubmission(candidate, Data.Promotions, DateTime.Today);
            });
        if (dialog.ShowModal() != true) return;

        var start = (dialog.Date("start") ?? DateTime.Today).Date;
        var end = (dialog.Date("end") ?? DateTime.Today.AddDays(30)).Date;
        var updatedSnapshot = new PromotionRecord
        {
            Name = dialog.Text("name"),
            Code = dialog.Text("code").ToUpperInvariant(),
            OfferValue = dialog.Text("value"),
            Audience = dialog.Text("audience"),
            Channel = dialog.Text("channel"),
            StartDate = start,
            EndDate = end,
            Goal = dialog.Text("goal")
        };

        var record = existing ?? new PromotionRecord
        {
            Id = _store.NextId("PRO", 111, Data.Promotions.Count),
            Approval = "Draft",
            Status = "Draft",
            CreatedBy = _session.Name
        };
        var changedTerms = existing is not null && PromotionWorkflowService.HasMaterialChanges(record, updatedSnapshot);
        record.Name = updatedSnapshot.Name;
        record.Code = updatedSnapshot.Code;
        record.OfferValue = updatedSnapshot.OfferValue;
        record.Audience = updatedSnapshot.Audience;
        record.Channel = updatedSnapshot.Channel;
        record.StartDate = start;
        record.EndDate = end;
        record.Goal = updatedSnapshot.Goal;
        if (changedTerms && record.Approval != "Draft")
            PromotionWorkflowService.ResetAfterMaterialEdit(record);
        if (existing is null)
            Data.Promotions.Insert(0, record);

        _selectedPromotionId = record.Id;
        PersistAndRefresh("promotions", "promotion", existing is null ? "Campaign draft created" : "Campaign draft updated", $"{record.Name} · {record.Audience}");
    }

    private string SuggestDuplicateCode(string baseCode)
    {
        var clean = new string((baseCode ?? string.Empty).Trim().ToUpperInvariant()
            .Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_').ToArray());
        if (clean.Length > 20) clean = clean[..20];
        if (clean.Length < 3) clean = "OFFER";
        for (var i = 2; i < 99; i++)
        {
            var candidate = $"{clean}{i}";
            if (Data.Promotions.All(x => !string.Equals(x.Code?.Trim(), candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }
        return $"{clean}NEW";
    }

    private void OpenPromotionSummary(PromotionRecord record)
    {
        var review = record.Approval == "Rejected" ? record.RejectionReason : record.ReviewStatus;
        var stats = PromotionWorkflowService.GetAudienceStats(Data, record, DateTime.Today);
        var dialog = new RecordDialog(this, record.Name, "Review campaign terms, delivery state, audience eligibility, and measured performance.",
            [
                new("code", "Offer code", FieldKind.ReadOnly, record.Code),
                new("offer", "Offer", FieldKind.ReadOnly, record.OfferValue),
                new("audience", "Audience", FieldKind.ReadOnly, record.Audience),
                new("channel", "Channel", FieldKind.ReadOnly, record.Channel),
                new("schedule", "Schedule", FieldKind.ReadOnly, record.Schedule),
                new("status", "Delivery status", FieldKind.ReadOnly, record.EffectiveStatus),
                new("review", "Review status", FieldKind.ReadOnly, review, SpanColumns: true),
                new("goal", "Campaign goal", FieldKind.ReadOnlyMultiline, record.Goal, SpanColumns: true),
                new("eligible", "Consented audience", FieldKind.ReadOnly, $"{stats.EligibleCount} eligible ({stats.RemainingTotalCount} remaining)"),
                new("reach", "Clients reached", FieldKind.ReadOnly, record.Reach),
                new("claims", "Verified claims", FieldKind.ReadOnly, record.Claims),
                new("conversion", "Conversion", FieldKind.ReadOnly, $"{record.Conversion}%")
            ], "Close", showCancel: false);
        dialog.ShowModal();
    }

    private void DecidePromotion(PromotionRecord? record, bool approve)
    {
        if (!RequireSubscribed("promotions")) return;
        if (_session.Role != UserRole.Admin) return;
        if (record is null) { ShowSelectionRequired("promotional offer"); return; }
        if (record.Approval != "Needs review")
        {
            MessageBox.Show(this, "Select a campaign that is waiting for review.", "Campaign review", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            if (!approve)
            {
                var reason = new RecordDialog(this, "Request campaign changes", "Explain clearly what must change before this campaign can be submitted again.",
                    [new("reason", "Required changes", FieldKind.Multiline, record.RejectionReason, SpanColumns: true)], "Request changes");
                if (reason.ShowModal() != true) return;
                PromotionWorkflowService.Reject(record, _session.Name, reason.Text("reason"), DateTime.Now);
            }
            else
            {
                PromotionWorkflowService.Approve(record, Data.Promotions, _session.Name, DateTime.Now);
            }
            _selectedPromotionId = record.Id;
            PersistAndRefresh("promotions", "check", approve ? "Campaign approved" : "Campaign changes requested", $"{record.Name} · {_session.Name}");
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(this, exception.Message, "Campaign review", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SubmitPromotion(PromotionRecord? record)
    {
        if (!RequireSubscribed("promotions")) return;
        if (_session.Role is not (UserRole.Receptionist or UserRole.Admin)) return;
        if (record is null) { ShowSelectionRequired("campaign draft"); return; }
        try
        {
            PromotionWorkflowService.Submit(record, Data.Promotions, _session.Name, DateTime.Now);
            _selectedPromotionId = record.Id;
            PersistAndRefresh("promotions", "promotion", "Campaign submitted for review", $"{record.Name} · {_session.Name}");
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(this, exception.Message, "Submit campaign", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StartPromotion(PromotionRecord? record)
    {
        if (!RequireSubscribed("promotions")) return;
        if (_session.Role is not (UserRole.Receptionist or UserRole.Admin)) return;
        if (record is null) { ShowSelectionRequired("approved campaign"); return; }
        try
        {
            PromotionWorkflowService.Start(record, DateTime.Now);
            _selectedPromotionId = record.Id;
            PersistAndRefresh("promotions", "promotion", "Campaign started", record.Name);
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(this, exception.Message, "Start campaign", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CompletePromotion(PromotionRecord? record)
    {
        if (!RequireSubscribed("promotions")) return;
        if (_session.Role is not (UserRole.Receptionist or UserRole.Admin)) return;
        if (record is null) { ShowSelectionRequired("active campaign"); return; }
        if (MessageBox.Show(this,
            $"Mark \"{record.Name}\" as completed? Delivery will stop, while verified claims and external reach can still be reconciled.",
            "Complete campaign", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            PromotionWorkflowService.Complete(record, DateTime.Now);
            _selectedPromotionId = record.Id;
            PersistAndRefresh("promotions", "check", "Campaign completed", $"{record.Name} · {record.Performance}");
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(this, exception.Message, "Complete campaign", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ArchivePromotion(PromotionRecord? record)
    {
        if (!RequireSubscribed("promotions")) return;
        if (record is null) { ShowSelectionRequired("promotional campaign"); return; }
        if (!PromotionWorkflowService.CanArchive(record, _session.Role))
        {
            var msg = record.Status == "Active"
                ? "Complete this active campaign before archiving it."
                : "Only a branch administrator can archive an approved, scheduled, or completed campaign.";
            ShowWorkflowNotice("Cannot archive campaign", msg);
            return;
        }
        if (MessageBox.Show(this,
            $"Archive \"{record.Name}\" ({record.Code})? It will be hidden from the active queue and can be restored from Archived campaigns.",
            "Archive campaign", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        Data.Promotions.Remove(record);
        _selectedPromotionId = null;
        PersistAndRefresh("promotions", "records", "Campaign archived", $"{record.Name} · {record.Code}");
    }

    private void OpenArchivedPromotions()
    {
        if (!RequireSubscribed("promotions")) return;
        var archived = _store.GetArchivedPromotions();
        if (_session.Role != UserRole.Admin)
            archived = archived.Where(x => x.Approval is "Draft" or "Rejected").ToArray();
        if (archived.Count == 0)
        {
            ShowWorkflowNotice("No archived campaigns", "Archived campaigns appear here and can be restored with their full history.");
            return;
        }

        var labels = archived.ToDictionary(
            x => $"{x.Name} · {x.Code} · {x.Status} ({x.Approval}) · {x.Id}",
            x => x,
            StringComparer.Ordinal);
        var dialog = new RecordDialog(this, "Archived campaigns",
            "Choose a campaign to restore to the Promotions workspace. Offer codes must remain unique.",
            [
                new("campaign", "Archived campaign", FieldKind.Choice, labels.Keys.First(), labels.Keys.ToArray(),
                    Help: $"{archived.Count} archived {(archived.Count == 1 ? "campaign" : "campaigns")} available.", SpanColumns: true),
                new("result", "Restore behavior", FieldKind.ReadOnly,
                    "Returns the campaign to the workspace with its audit trail intact.", SpanColumns: true)
            ], "Restore campaign");
        if (dialog.ShowModal() != true) return;

        var record = labels[dialog.Text("campaign")];
        if (Data.Promotions.Any(x => string.Equals(x.Code?.Trim(), record.Code?.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            ShowWorkflowNotice("Offer code already in use",
                $"Another active campaign already uses code {record.Code}. Archive or rename the conflicting code before restoring \"{record.Name}\".");
            return;
        }
        Data.Promotions.Insert(0, record);
        _selectedPromotionId = record.Id;
        PersistAndRefresh("promotions", "promotion", "Campaign restored", $"{record.Name} · {record.Code}");
    }

    private void PreviewPromotionAudience(PromotionRecord? record)
    {
        if (record is null) { ShowSelectionRequired("promotional offer"); return; }
        var audience = PromotionWorkflowService.MatchingAudience(Data, record, DateTime.Today);
        var stats = PromotionWorkflowService.GetAudienceStats(Data, record, DateTime.Today);
        var sampleNames = audience.Count == 0
            ? "No consented clients currently match this segment."
            : string.Join(Environment.NewLine, audience.Take(10).Select(c =>
            {
                var contacted = record.ContactedClientIds?.Contains(c.Id, StringComparer.Ordinal) == true ? " [Contacted]" : string.Empty;
                var email = ClientEmailService.IsValidAddress(c.Email) ? c.Email.Trim() : "no email";
                var phone = PromotionWorkflowService.HasValidPhone(c.Phone) ? c.Phone.Trim() : "no phone";
                return $"• {c.ClientName} ({c.PetName}) — {email} · {phone}{contacted}";
            })) + (audience.Count > 10 ? $"{Environment.NewLine}…and {audience.Count - 10} more consented client(s)." : string.Empty);

        var dialog = new RecordDialog(this, "Campaign audience breakdown", $"Live eligibility for {record.Audience}. No message is sent from this preview.",
            [
                new("eligible", "Consented clients", FieldKind.ReadOnly, stats.EligibleCount),
                new("reached", "Already contacted", FieldKind.ReadOnly, stats.ContactedCount),
                new("email", "Remaining for Gmail / Email", FieldKind.ReadOnly, $"{stats.RemainingEmailCount} of {stats.ValidEmailCount} valid"),
                new("rule", "Segment rule", FieldKind.ReadOnlyMultiline, PromotionWorkflowService.AudienceRule(record.Audience), SpanColumns: true),
                new("preview", "Matching consented clients", FieldKind.ReadOnlyMultiline, sampleNames, SpanColumns: true)
            ], "Close", showCancel: false);
        dialog.ShowModal();
    }

    private void RecordPromotionMetric(PromotionRecord? record, bool claim)
    {
        if (!RequireSubscribed("promotions")) return;
        if (_session.Role is not (UserRole.Receptionist or UserRole.Admin)) return;
        if (record is null) { ShowSelectionRequired("promotional offer"); return; }
        var remainingClaimCapacity = Math.Max(0, record.Reach - record.Claims);
        var dialog = new RecordDialog(this, claim ? "Record verified claims" : "Record external reach",
            claim
                ? $"Enter redemptions verified against offer code {record.Code}. Currently {record.Claims} claims out of {record.Reach} reached ({remainingClaimCapacity} remaining capacity)."
                : "Add clients contacted outside the prepared Gmail / email batches (for example, walk-in outreach).",
            [
                new("campaign", "Campaign", FieldKind.ReadOnly, $"{record.Name} ({record.Code})", SpanColumns: true),
                new("count", "Number to add", FieldKind.Number, 1)
            ], "Record");
        if (dialog.ShowModal() != true) return;
        var count = dialog.Number("count");
        try
        {
            if (claim) PromotionWorkflowService.RecordClaims(record, count);
            else PromotionWorkflowService.RecordReach(record, count);
            _selectedPromotionId = record.Id;
            PersistAndRefresh("promotions", "promotion", claim ? "Campaign claims recorded" : "External campaign reach recorded", $"{record.Name} · {record.Performance}");
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(this, exception.Message, "Campaign performance", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
