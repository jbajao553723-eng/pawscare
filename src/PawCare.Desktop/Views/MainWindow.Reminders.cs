using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PawCare.Desktop.Controls;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;

namespace PawCare.Desktop.Views;

public partial class MainWindow
{
    private string _reminderStageTab = "All";
    private string? _selectedReminderId;

    private void NavigateReminders(string stageTab, string? selectReminderId = null)
    {
        _reminderStageTab = stageTab;
        if (selectReminderId is not null) _selectedReminderId = selectReminderId;
        Navigate("reminders");
    }

    private UIElement BuildRemindersPage()
    {
        var today = DateTime.Today;
        var root = VerticalPage();

        var dueEmailCount = Data.Reminders.Count(x =>
            x.Status != "Sent" && x.DueDate.Date <= today && x.Channel == "Email" &&
            ResolveReminderClient(x) is { } client && ClientEmailService.IsValidAddress(client.Email));

        var headerActions = new List<UIElement>
        {
            ActionButton("Archived reminders", (_, _) => OpenArchivedReminders(), false)
        };
        if (EmailDeliveryService.IsConfigured)
            headerActions.Add(ActionButton(
                dueEmailCount > 0 ? $"Send due emails ({dueEmailCount})" : "Send due emails",
                (_, _) => SendDueReminderEmailsAsync(),
                false));
        headerActions.Add(ActionButton("＋ New reminder", (_, _) => OpenReminderDialog()));

        root.Children.Add(PageHeader(
            "Reminders & follow-ups",
            "Track overdue and upcoming touchpoints, search and link registered clients, and deliver follow-ups by email or handoff.",
            headerActions.ToArray()));

        var overdueCount = Data.Reminders.Count(x => x.Status != "Sent" && x.DueDate.Date < today);
        var dueTodayCount = Data.Reminders.Count(x => x.Status != "Sent" && x.DueDate.Date == today);
        var upcomingCount = Data.Reminders.Count(x => x.Status != "Sent" && x.DueDate.Date > today);
        var pendingCount = Data.Reminders.Count(x => x.Status == "Pending");
        var sentCount = Data.Reminders.Count(x => x.Status == "Sent");
        var dueAndOverdueCount = overdueCount + dueTodayCount;

        root.Children.Add(Metrics(
            MetricCard("feedback", overdueCount.ToString(), "Overdue", overdueCount > 0 ? "Needs action now" : "All caught up",
                overdueCount > 0 ? new SolidColorBrush(Color.FromRgb(248, 233, 231)) : Brush("SageSoftBrush")),
            MetricCard("reminder", dueTodayCount.ToString(), "Due today", dueTodayCount > 0 ? "Today's queue" : "Nothing due today", Brush("GoldSoftBrush")),
            MetricCard("calendar", upcomingCount.ToString(), "Upcoming", "Scheduled ahead", Brush("SageSoftBrush")),
            MetricCard("check", sentCount.ToString(), "Completed / sent", "Recorded deliveries", new SolidColorBrush(Color.FromRgb(232, 242, 244)))));

        // Attention banner for overdue / due-today reminders
        if (dueAndOverdueCount > 0)
        {
            var bannerGrid = new Grid();
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            copy.Children.Add(Text(
                overdueCount > 0
                    ? $"{overdueCount} overdue and {dueTodayCount} due-today reminder{(dueAndOverdueCount == 1 ? "" : "s")} need follow-through"
                    : $"{dueTodayCount} reminder{(dueTodayCount == 1 ? " is" : "s are")} due today",
                11, Brush("ForestDarkBrush"), FontWeights.SemiBold));
            copy.Children.Add(Text(
                dueEmailCount > 0 && EmailDeliveryService.IsConfigured
                    ? $"{dueEmailCount} due email reminder{(dueEmailCount == 1 ? "" : "s")} can be sent automatically via Gmail SMTP."
                    : "Review the Due & overdue tab to send emails or copy SMS/phone handoffs.",
                9.5, Brush("InkBrush")));
            bannerGrid.Children.Add(copy);

            var bannerButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (dueEmailCount > 0 && EmailDeliveryService.IsConfigured)
                bannerButtons.Children.Add(ActionButton($"Send {dueEmailCount} due email{(dueEmailCount == 1 ? "" : "s")}", (_, _) => SendDueReminderEmailsAsync()));
            bannerButtons.Children.Add(ActionButton("Review due queue", (_, _) => NavigateReminders("Due & overdue"), false));
            Grid.SetColumn(bannerButtons, 1);
            bannerGrid.Children.Add(bannerButtons);

            root.Children.Add(new Border
            {
                Background = overdueCount > 0 ? new SolidColorBrush(Color.FromRgb(252, 240, 239)) : Brush("GoldSoftBrush"),
                BorderBrush = Brush("LineBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 14),
                Child = bannerGrid
            });
        }

        // Stage tabs with live counts
        var tabDefinitions = new (string Key, string Label, int Count)[]
        {
            ("All", "All reminders", Data.Reminders.Count),
            ("Due & overdue", "Due & overdue", dueAndOverdueCount),
            ("Upcoming", "Upcoming", upcomingCount),
            ("Pending", "Pending", pendingCount),
            ("Sent", "Sent", sentCount)
        };
        if (tabDefinitions.All(x => x.Key != _reminderStageTab)) _reminderStageTab = "All";

        var tabButtons = new Dictionary<string, Button>(StringComparer.Ordinal);
        var tabStrip = new WrapPanel { Orientation = Orientation.Horizontal };

        var search = new TextBox { ToolTip = "Search client, patient, reminder type, channel or message" };
        var channelFilter = ChoiceFilter(new[] { "All channels" }.Concat(ReminderEditorDialog.ReminderChannels));
        var typeFilter = ChoiceFilter(new[] { "All types" }.Concat(ReminderEditorDialog.ReminderTypes));
        var resultSummary = Text(string.Empty, 9, Brush("MutedBrush"));
        resultSummary.VerticalAlignment = VerticalAlignment.Bottom;
        resultSummary.Margin = new Thickness(12, 0, 0, 9);

        var sortedReminders = Data.Reminders
            .OrderBy(x => x.Status == "Sent" ? 2 : x.DueDate.Date <= today ? 0 : 1)
            .ThenBy(x => x.Status == "Sent" ? DateTime.MaxValue : x.DueDate.Date)
            .ThenByDescending(x => x.SentUtc ?? DateTime.MinValue)
            .ToArray();

        var table = Table(sortedReminders,
            Column("DUE DATE", nameof(ReminderRecord.DueDisplay), 115),
            Column("CLIENT & PATIENT", nameof(ReminderRecord.ClientPatient), 185),
            Column("TYPE", nameof(ReminderRecord.Type), 165),
            Column("CHANNEL", nameof(ReminderRecord.Channel), 95),
            Column("STATUS", nameof(ReminderRecord.ScheduleState), 100));
        table.MinHeight = 360;

        var inspectorHost = new ContentControl();
        var view = ResetView(sortedReminders);

        void RenderInspector(ReminderRecord? selected)
        {
            _selectedReminderId = selected?.Id;
            inspectorHost.Content = BuildReminderInspector(selected, today);
        }

        void UpdateTabVisuals()
        {
            foreach (var pair in tabButtons)
            {
                var isActive = pair.Key == _reminderStageTab;
                var highlightDue = !isActive && pair.Key == "Due & overdue" && dueAndOverdueCount > 0;
                pair.Value.Background = isActive ? Brush("GoldBrush") : highlightDue ? Brush("GoldSoftBrush") : Brushes.White;
                pair.Value.BorderBrush = isActive ? Brush("GoldBrush") : highlightDue ? Brush("GoldBrush") : Brush("LineBrush");
                pair.Value.Foreground = Brush("ForestDarkBrush");
            }
        }

        void ApplyFilters()
        {
            var term = search.Text.Trim();
            var channel = channelFilter.SelectedItem?.ToString();
            var type = typeFilter.SelectedItem?.ToString();
            view.Filter = item => item is ReminderRecord r &&
                MatchesReminderStage(r, _reminderStageTab, today) &&
                (string.IsNullOrEmpty(term) || Contains(r.ClientName, term) || Contains(r.PetName, term) ||
                 Contains(r.Type, term) || Contains(r.Channel, term) || Contains(r.Message, term) || Contains(r.Id, term)) &&
                (channel == "All channels" || r.Channel == channel) &&
                (type == "All types" || r.Type == type);

            var visible = view.Cast<ReminderRecord>().ToArray();
            resultSummary.Text = visible.Length == 1 ? "Showing 1 reminder" : $"Showing {visible.Length} reminders";

            var nextSelection = visible.FirstOrDefault(x => x.Id == _selectedReminderId) ?? visible.FirstOrDefault();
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
                _reminderStageTab = key;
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
        search.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                ApplyFilters();
                args.Handled = true;
            }
        };
        channelFilter.SelectionChanged += (_, _) => ApplyFilters();
        typeFilter.SelectionChanged += (_, _) => ApplyFilters();
        table.SelectionChanged += (_, _) => RenderInspector(table.SelectedItem as ReminderRecord);
        table.MouseDoubleClick += (_, _) =>
        {
            if (table.SelectedItem is ReminderRecord record)
                OpenReminderDialog(record);
        };

        root.Children.Add(BuildReminderFilterBar(search, channelFilter, typeFilter, resultSummary, ApplyFilters));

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

    private static Border BuildReminderFilterBar(
        TextBox search,
        ComboBox channelFilter,
        ComboBox typeFilter,
        TextBlock resultSummary,
        Action applyFilters)
    {
        var toolbar = new Grid();
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var controls = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };

        search.Style = (Style)Application.Current.FindResource("FieldTextBox");
        search.Width = 240;
        search.Height = 38;
        search.Padding = new Thickness(36, 8, 12, 8);
        var searchHost = new Grid { Margin = new Thickness(0, 5, 0, 0) };
        searchHost.Children.Add(search);
        var searchIcon = CreateIcon("search", Brush("MutedBrush"), 15);
        searchIcon.HorizontalAlignment = HorizontalAlignment.Left;
        searchIcon.Margin = new Thickness(12, 0, 0, 0);
        searchIcon.IsHitTestVisible = false;
        searchHost.Children.Add(searchIcon);
        var watermark = Text("Search client, pet, or type", 10, Brush("MutedBrush"));
        watermark.VerticalAlignment = VerticalAlignment.Center;
        watermark.Margin = new Thickness(37, 0, 10, 0);
        watermark.IsHitTestVisible = false;
        searchHost.Children.Add(watermark);
        search.TextChanged += (_, _) => watermark.Visibility = string.IsNullOrWhiteSpace(search.Text) ? Visibility.Visible : Visibility.Collapsed;

        var searchRow = new StackPanel { Orientation = Orientation.Horizontal };
        searchRow.Children.Add(searchHost);
        var searchBtn = new Button
        {
            Content = "Search",
            Style = (Style)Application.Current.FindResource("SecondaryButton"),
            Height = 38,
            MinHeight = 38,
            MinWidth = 76,
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(6, 5, 0, 0)
        };
        searchBtn.Click += (_, _) => applyFilters();
        searchRow.Children.Add(searchBtn);

        var clearBtn = new Button
        {
            Content = "Clear",
            Style = (Style)Application.Current.FindResource("OutlineButton"),
            Height = 38,
            MinHeight = 38,
            MinWidth = 64,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(6, 5, 0, 0)
        };
        clearBtn.Click += (_, _) =>
        {
            search.Text = string.Empty;
            channelFilter.SelectedIndex = 0;
            typeFilter.SelectedIndex = 0;
            applyFilters();
        };
        searchRow.Children.Add(clearBtn);

        var searchGroup = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        searchGroup.Children.Add(Text("SEARCH REMINDERS", 8, Brush("MutedBrush"), FontWeights.SemiBold));
        searchGroup.Children.Add(searchRow);
        controls.Children.Add(searchGroup);

        channelFilter.Style = (Style)Application.Current.FindResource("FieldComboBox");
        channelFilter.Width = 130;
        channelFilter.Height = 38;
        channelFilter.Margin = new Thickness(0, 5, 0, 0);
        var channelGroup = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        channelGroup.Children.Add(Text("CHANNEL", 8, Brush("MutedBrush"), FontWeights.SemiBold));
        channelGroup.Children.Add(channelFilter);
        controls.Children.Add(channelGroup);

        typeFilter.Style = (Style)Application.Current.FindResource("FieldComboBox");
        typeFilter.Width = 175;
        typeFilter.Height = 38;
        typeFilter.Margin = new Thickness(0, 5, 0, 0);
        var typeGroup = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        typeGroup.Children.Add(Text("REMINDER TYPE", 8, Brush("MutedBrush"), FontWeights.SemiBold));
        typeGroup.Children.Add(typeFilter);
        controls.Children.Add(typeGroup);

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

    private Border BuildReminderInspector(ReminderRecord? record, DateTime today)
    {
        if (record is null)
        {
            var empty = new StackPanel();
            empty.Children.Add(EmptyState("reminder", "No reminder selected", "Select a reminder from the list or schedule a new follow-up to see details and delivery actions."));
            var create = ActionButton("＋ Schedule reminder", (_, _) => OpenReminderDialog());
            create.HorizontalAlignment = HorizontalAlignment.Center;
            create.Margin = new Thickness(0, 4, 0, 8);
            empty.Children.Add(create);
            var emptyPanel = Panel(empty);
            emptyPanel.VerticalAlignment = VerticalAlignment.Top;
            return emptyPanel;
        }

        var client = ResolveReminderClient(record);
        var state = record.ScheduleState;
        var isSent = record.Status == "Sent";
        var isOverdue = !isSent && record.DueDate.Date < today;
        var hasValidEmail = client is not null && ClientEmailService.IsValidAddress(client.Email);
        var hasValidPhone = client is not null && PromotionWorkflowService.HasValidPhone(client.Phone);

        var panel = new StackPanel();

        // Status pills
        var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        pills.Children.Add(StatusPill(state, state switch
        {
            "Overdue" => new SolidColorBrush(Color.FromRgb(248, 233, 231)),
            "Due today" => Brush("GoldSoftBrush"),
            "Sent" => Brush("SageSoftBrush"),
            _ => new SolidColorBrush(Color.FromRgb(232, 242, 244))
        }, state == "Overdue" ? Brush("DangerBrush") : Brush("ForestDarkBrush")));
        pills.Children.Add(StatusPill(record.Channel, Brush("ForestBrush"), Brushes.White));
        pills.Children.Add(StatusPill(record.Id, Brush("SagePaleBrush"), Brush("MutedBrush")));
        panel.Children.Add(pills);

        panel.Children.Add(new TextBlock
        {
            Text = record.Type,
            FontFamily = DisplayFont,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("ForestDarkBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        var sub = Text($"{record.ClientName} · {record.PetName} · Due {record.DueDisplay}", 10, Brush("MutedBrush"));
        sub.Margin = new Thickness(0, 3, 0, 12);
        panel.Children.Add(sub);

        // Alert if overdue or missing channel contact
        if (isOverdue)
        {
            var daysLate = (today - record.DueDate.Date).Days;
            panel.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(252, 240, 239)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(232, 196, 192)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = Text($"This reminder is {daysLate} day{(daysLate == 1 ? "" : "s")} overdue. Send it now or reschedule to a new date.", 9.5, Brush("DangerBrush"))
            });
        }
        else if (!isSent && record.Channel == "Email" && !hasValidEmail)
        {
            panel.Children.Add(new Border
            {
                Background = Brush("GoldSoftBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = Text("No valid email address is linked to this client. Edit the client profile or switch the reminder channel to SMS/Phone.", 9.5, Brush("ForestDarkBrush"))
            });
        }
        else if (!isSent && record.Channel is "SMS" or "Phone" && !hasValidPhone)
        {
            panel.Children.Add(new Border
            {
                Background = Brush("GoldSoftBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12),
                Child = Text("No valid phone number is linked to this client. Edit the client profile or switch the reminder channel to Email.", 9.5, Brush("ForestDarkBrush"))
            });
        }

        // Client & Delivery details card
        var meta = new StackPanel();
        meta.Children.Add(InspectorMetaRow("Client", record.ClientName));
        meta.Children.Add(InspectorMetaRow("Patient", record.PetName));
        meta.Children.Add(InspectorMetaRow("Phone", hasValidPhone ? client!.Phone.Trim() : "Not recorded"));
        meta.Children.Add(InspectorMetaRow("Email", hasValidEmail ? client!.Email.Trim() : "Not recorded"));
        meta.Children.Add(InspectorMetaRow("Due date", record.DueDisplay));
        if (isSent)
            meta.Children.Add(InspectorMetaRow("Delivered", record.SentDisplay));
        panel.Children.Add(new Border
        {
            Background = Brush("CreamBrush"),
            BorderBrush = Brush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 12),
            Child = meta
        });

        // Message card
        var msgStack = new StackPanel();
        msgStack.Children.Add(Text("MESSAGE", 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
        var msgBody = Text(string.IsNullOrWhiteSpace(record.Message) ? "No message recorded." : record.Message, 10, Brush("InkBrush"));
        msgBody.Margin = new Thickness(0, 5, 0, 0);
        msgStack.Children.Add(msgBody);
        panel.Children.Add(new Border
        {
            Background = Brush("SagePaleBrush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 14),
            Child = msgStack
        });

        // Contextual Next Step
        panel.Children.Add(Text("NEXT STEP", 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
        var primaryActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
        if (!isSent)
        {
            if (record.Channel == "Email")
                primaryActions.Children.Add(CompactButton(EmailDeliveryService.IsConfigured ? "Send email now" : "Open email draft", (_, _) => OpenReminderEmail(record), true));
            else
                primaryActions.Children.Add(CompactButton($"Copy {record.Channel} handoff", (_, _) => CopyReminderHandoff(record, client), true));

            primaryActions.Children.Add(CompactButton("Mark as sent", (_, _) => MarkReminderSent(record), false));
        }
        else
        {
            primaryActions.Children.Add(CompactButton("Schedule next follow-up", (_, _) => OpenReminderDialog(duplicateFrom: record), true));
        }
        panel.Children.Add(primaryActions);

        // Manage group
        panel.Children.Add(Text("MANAGE REMINDER", 8.5, Brush("MutedBrush"), FontWeights.SemiBold));
        var manageActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        manageActions.Children.Add(CompactButton("Edit reminder", (_, _) => OpenReminderDialog(record), false));
        if (!isSent)
            manageActions.Children.Add(CompactButton("Snooze +1 day", (_, _) => SnoozeReminder(record), false));
        manageActions.Children.Add(CompactButton("Duplicate", (_, _) => OpenReminderDialog(duplicateFrom: record), false));
        manageActions.Children.Add(CompactButton("Archive", (_, _) => ArchiveReminder(record), false));
        panel.Children.Add(manageActions);

        var border = Panel(panel, new Thickness(18));
        border.VerticalAlignment = VerticalAlignment.Top;
        return border;
    }

    private static bool MatchesReminderStage(ReminderRecord reminder, string stage, DateTime today) => stage switch
    {
        "Due & overdue" => reminder.Status != "Sent" && reminder.DueDate.Date <= today,
        "Upcoming" => reminder.Status != "Sent" && reminder.DueDate.Date > today,
        "Pending" => reminder.Status == "Pending",
        "Sent" => reminder.Status == "Sent",
        _ => true
    };

    private ClientRecord? ResolveReminderClient(ReminderRecord reminder) =>
        (!string.IsNullOrWhiteSpace(reminder.ClientId) ? Data.Clients.FirstOrDefault(x => x.Id == reminder.ClientId) : null)
        ?? Data.Clients.FirstOrDefault(x => Same(x.ClientName, reminder.ClientName) && Same(x.PetName, reminder.PetName))
        ?? Data.Clients.FirstOrDefault(x => Same(x.ClientName, reminder.ClientName));

    private void OpenReminderDialog(ReminderRecord? existing = null, ReminderRecord? duplicateFrom = null)
    {
        if (!RequireSubscribed("reminders")) return;
        var dialog = new ReminderEditorDialog(this, Data.Clients.ToArray(), existing, duplicateFrom, EmailDeliveryService.IsConfigured);
        if (dialog.ShowModal() != true) return;

        var record = existing ?? new ReminderRecord { Id = _store.NextId("REM", 813, Data.Reminders.Count) };
        record.ClientId = dialog.ResultClientId;
        record.ClientName = dialog.ResultClientName;
        record.PetName = dialog.ResultPetName;
        record.Type = dialog.ResultType;
        record.Channel = dialog.ResultChannel;
        record.DueDate = dialog.ResultDueDate;
        record.Status = dialog.ResultStatus;
        record.Message = dialog.ResultMessage;
        if (record.Status == "Sent") record.SentUtc ??= DateTime.UtcNow;
        else record.SentUtc = null;

        if (existing is null) Data.Reminders.Insert(0, record);
        _selectedReminderId = record.Id;
        PersistAndRefresh("reminders", "♢", existing is null ? "Reminder scheduled" : "Reminder updated", $"{record.ClientName} · {record.Type}");

        if (dialog.SendEmailNow && record.Channel == "Email" && record.Status != "Sent")
            OpenReminderEmail(record);
    }

    private void MarkReminderSent(ReminderRecord record)
    {
        if (!RequireSubscribed("reminders")) return;
        if (record.Status == "Sent")
        {
            ShowWorkflowNotice("Already sent", $"This reminder was already recorded as sent ({record.SentDisplay}).");
            return;
        }
        if (MessageBox.Show(this, $"Mark \"{record.Type}\" for {record.ClientName} ({record.PetName}) as sent via {record.Channel}?",
            "Record reminder delivery", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        record.Status = "Sent";
        record.SentUtc = DateTime.UtcNow;
        _selectedReminderId = record.Id;
        PersistAndRefresh("reminders", "♢", "Reminder sent", $"{record.Type} · {record.ClientName}");
    }

    private void SnoozeReminder(ReminderRecord record)
    {
        if (!RequireSubscribed("reminders")) return;
        var baseDate = record.DueDate.Date < DateTime.Today ? DateTime.Today : record.DueDate.Date;
        record.DueDate = baseDate.AddDays(1);
        if (record.Status == "Pending") record.Status = "Scheduled";
        _selectedReminderId = record.Id;
        PersistAndRefresh("reminders", "calendar", "Reminder rescheduled", $"{record.ClientName} · {record.DueDisplay}");
    }

    private void CopyReminderHandoff(ReminderRecord record, ClientRecord? client)
    {
        var destination = record.Channel is "SMS" or "Phone"
            ? (client is not null && PromotionWorkflowService.HasValidPhone(client.Phone) ? client.Phone.Trim() : "Phone not recorded")
            : record.ClientName;
        var handoff = $"{record.Channel} to {record.ClientName} ({destination})\r\nPatient: {record.PetName}\r\nType: {record.Type}\r\n\r\n{record.Message}";
        try
        {
            Clipboard.SetText(handoff);
        }
        catch (ExternalException)
        {
            ShowWorkflowNotice("Clipboard unavailable", "PawCare could not copy the reminder handoff. Copy the message from the inspector instead.");
            return;
        }

        var sent = MessageBox.Show(this,
            $"Copied the {record.Channel} details and message for {record.ClientName}.\n\nAfter sending it through your {record.Channel} channel, choose Yes to mark this reminder as Sent.",
            "Reminder handoff copied", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (sent != MessageBoxResult.Yes) return;
        record.Status = "Sent";
        record.SentUtc = DateTime.UtcNow;
        _selectedReminderId = record.Id;
        PersistAndRefresh("reminders", "♢", "Reminder sent", $"{record.Type} · {record.ClientName} ({record.Channel})");
    }

    private async void SendDueReminderEmailsAsync()
    {
        if (!RequireSubscribed("reminders")) return;
        var settings = EmailSettingsStore.Load();
        if (!settings.IsConfigured)
        {
            ShowEmailNotice("Automated Gmail SMTP is not configured. Ask an administrator to configure Email settings first.", MessageBoxImage.Warning);
            return;
        }

        var today = DateTime.Today;
        var candidates = Data.Reminders
            .Where(x => x.Status != "Sent" && x.DueDate.Date <= today && x.Channel == "Email")
            .Select(x => (Reminder: x, Client: ResolveReminderClient(x)))
            .Where(x => x.Client is not null && ClientEmailService.IsValidAddress(x.Client.Email))
            .ToArray();

        if (candidates.Length == 0)
        {
            ShowWorkflowNotice("No due email reminders", "There are no overdue or due-today Email reminders linked to clients with valid email addresses.");
            return;
        }

        var preview = string.Join(Environment.NewLine, candidates.Take(10).Select(x => $"• {x.Reminder.ClientName} ({x.Reminder.PetName}) <{x.Client!.Email.Trim()}> — {x.Reminder.Type}"))
            + (candidates.Length > 10 ? $"{Environment.NewLine}…and {candidates.Length - 10} more." : string.Empty);
        var confirm = new RecordDialog(this, "Send due email reminders",
            $"PawCare will automatically send {candidates.Length} due email reminder{(candidates.Length == 1 ? "" : "s")} from {settings.SenderName} <{settings.SenderEmail}> and mark each delivered reminder as Sent.",
            [new("queue", "Due reminders to send", FieldKind.ReadOnlyMultiline, preview, SpanColumns: true)],
            "Send all now");
        if (confirm.ShowModal() != true) return;

        var sentCount = 0;
        var failures = new List<string>();
        var previousCursor = Cursor;
        Cursor = Cursors.Wait;
        try
        {
            foreach (var item in candidates)
            {
                var draft = ClientEmailService.Reminder(item.Client!, item.Reminder);
                var result = await EmailDeliveryService.SendAsync(draft, settings);
                if (result.Success)
                {
                    item.Reminder.Status = "Sent";
                    item.Reminder.SentUtc = DateTime.UtcNow;
                    sentCount++;
                }
                else
                {
                    failures.Add($"• {item.Reminder.ClientName} ({item.Client!.Email.Trim()}): {result.ErrorMessage}");
                }
                await Task.Delay(200);
            }
        }
        finally
        {
            Cursor = previousCursor;
        }

        if (sentCount > 0)
            PersistAndRefresh("reminders", "♢", "Due reminder emails sent", $"{sentCount} reminder{(sentCount == 1 ? "" : "s")} delivered via Gmail");

        var summary = $"Delivered {sentCount} of {candidates.Length} due email reminder{(candidates.Length == 1 ? "" : "s")}.";
        if (failures.Count > 0)
            summary += $"{Environment.NewLine}{Environment.NewLine}Failed ({failures.Count}):{Environment.NewLine}{string.Join(Environment.NewLine, failures.Take(8))}";
        ShowWorkflowNotice(failures.Count == 0 ? "Due reminders sent" : "Due reminders partially sent", summary);
    }

    private void ArchiveReminder(ReminderRecord record)
    {
        if (!RequireSubscribed("reminders")) return;
        if (MessageBox.Show(this, $"Archive reminder \"{record.Type}\" for {record.ClientName}? You can restore it anytime from Archived reminders.",
            "Archive reminder", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        Data.Reminders.Remove(record);
        _selectedReminderId = null;
        PersistAndRefresh("reminders", "records", "Reminder archived", $"{record.Type} · {record.ClientName}");
    }

    private void OpenArchivedReminders()
    {
        if (!RequireSubscribed("reminders")) return;
        var archived = _store.GetArchivedReminders();
        if (archived.Count == 0)
        {
            ShowWorkflowNotice("No archived reminders", "Archived reminders appear here and can be restored to your follow-up queue.");
            return;
        }

        var labels = archived.ToDictionary(
            x => $"{x.DueDisplay} · {x.ClientName} ({x.PetName}) · {x.Type} · {x.Status} · {x.Id}",
            x => x,
            StringComparer.Ordinal);
        var dialog = new RecordDialog(this, "Archived reminders",
            "Choose an archived reminder to restore to your active Reminders & follow-ups workspace.",
            [
                new("reminder", "Archived reminder", FieldKind.Choice, labels.Keys.First(), labels.Keys.ToArray(),
                    Help: $"{archived.Count} archived {(archived.Count == 1 ? "reminder" : "reminders")} available.", SpanColumns: true),
                new("result", "Restore behavior", FieldKind.ReadOnly,
                    "Returns the reminder to the active queue with its original message and schedule.", SpanColumns: true)
            ], "Restore reminder");
        if (dialog.ShowModal() != true) return;

        var record = labels[dialog.Text("reminder")];
        Data.Reminders.Insert(0, record);
        _selectedReminderId = record.Id;
        PersistAndRefresh("reminders", "reminder", "Reminder restored", $"{record.ClientName} · {record.Type}");
    }
}
