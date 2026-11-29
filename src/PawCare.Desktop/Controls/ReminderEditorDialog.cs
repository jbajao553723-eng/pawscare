using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;
using PawCare.Desktop.Views;

namespace PawCare.Desktop.Controls;

public sealed class ReminderEditorDialog : Window
{
    public static readonly IReadOnlyList<string> ReminderTypes =
    [
        "Appointment reminder",
        "Post-visit check-in",
        "Vaccination reminder",
        "Medication follow-up",
        "Wellness recall"
    ];

    public static readonly IReadOnlyList<string> ReminderChannels = ["Email", "SMS", "Phone", "Messenger"];
    public static readonly IReadOnlyList<string> ReminderStatuses = ["Pending", "Scheduled", "Sent"];

    private readonly IReadOnlyList<ClientRecord> _clients;
    private readonly TextBox _clientNameBox;
    private readonly TextBox _petNameBox;
    private readonly TextBlock _linkedClientBanner;
    private readonly ComboBox _typeBox;
    private readonly ComboBox _channelBox;
    private readonly DatePicker _duePicker;
    private readonly ComboBox _statusBox;
    private readonly TextBox _messageBox;
    private readonly CheckBox _sendEmailNowBox;
    private readonly TextBlock _errorText;
    private ClientRecord? _linkedClient;

    public string ResultClientId => _linkedClient?.Id ?? string.Empty;
    public string ResultClientName => _clientNameBox.Text.Trim();
    public string ResultPetName => _petNameBox.Text.Trim();
    public string ResultType => _typeBox.SelectedItem?.ToString() ?? ReminderTypes[0];
    public string ResultChannel => _channelBox.SelectedItem?.ToString() ?? "Email";
    public DateTime ResultDueDate => (_duePicker.SelectedDate ?? DateTime.Today.AddDays(1)).Date;
    public string ResultStatus => _statusBox.SelectedItem?.ToString() ?? "Scheduled";
    public string ResultMessage => _messageBox.Text.Trim();
    public bool SendEmailNow => _sendEmailNowBox.IsChecked == true;

    public ReminderEditorDialog(
        Window owner,
        IReadOnlyList<ClientRecord> clients,
        ReminderRecord? existing = null,
        ReminderRecord? duplicateFrom = null,
        bool smtpReady = false)
    {
        Owner = owner;
        _clients = clients;
        var source = existing ?? duplicateFrom;
        Title = existing is null ? (duplicateFrom is null ? "Schedule reminder" : "Schedule follow-up reminder") : "Edit reminder";
        Width = 820;
        MaxHeight = 820;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;

        if (source is not null)
        {
            _linkedClient = clients.FirstOrDefault(x =>
                (!string.IsNullOrWhiteSpace(source.ClientId) && x.Id == source.ClientId) ||
                (string.Equals(x.ClientName?.Trim(), source.ClientName?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                 string.Equals(x.PetName?.Trim(), source.PetName?.Trim(), StringComparison.OrdinalIgnoreCase)));
        }

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Header
        var header = new Border
        {
            Padding = new Thickness(24, 20, 24, 16),
            BorderBrush = ResourceBrush("LineBrush"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = Title,
                        FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
                        FontSize = 21,
                        FontWeight = FontWeights.Bold,
                        Foreground = ResourceBrush("ForestDarkBrush")
                    },
                    new TextBlock
                    {
                        Text = "Search and link a registered client, choose the delivery channel and due date, and craft a clear follow-up message.",
                        FontSize = 11,
                        Foreground = ResourceBrush("MutedBrush"),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 5, 0, 0)
                    }
                }
            }
        };
        root.Children.Add(header);

        var body = new StackPanel { Margin = new Thickness(24, 18, 24, 8) };

        // Client search card
        var clientPickerGrid = new Grid();
        clientPickerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        clientPickerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var clientInfoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        clientInfoStack.Children.Add(new TextBlock
        {
            Text = "CLIENT PROFILE LINK",
            FontSize = 8.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResourceBrush("MutedBrush")
        });
        _linkedClientBanner = new TextBlock
        {
            FontSize = 11,
            Foreground = ResourceBrush("ForestDarkBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 12, 0)
        };
        clientInfoStack.Children.Add(_linkedClientBanner);
        clientPickerGrid.Children.Add(clientInfoStack);

        var clientButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var searchClientBtn = new Button
        {
            Content = "Search client",
            Style = (Style)Application.Current.FindResource("PrimaryButton"),
            MinHeight = 36,
            MinWidth = 120,
            Padding = new Thickness(14, 7, 14, 7)
        };
        searchClientBtn.Click += (_, _) => OpenClientSearch();
        var clearClientBtn = new Button
        {
            Content = "Clear",
            Style = (Style)Application.Current.FindResource("OutlineButton"),
            MinHeight = 36,
            MinWidth = 68,
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(8, 0, 0, 0)
        };
        clientButtons.Children.Add(searchClientBtn);
        clientButtons.Children.Add(clearClientBtn);
        Grid.SetColumn(clientButtons, 1);
        clientPickerGrid.Children.Add(clientButtons);

        body.Children.Add(new Border
        {
            Background = ResourceBrush("SagePaleBrush"),
            BorderBrush = ResourceBrush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 16),
            Child = clientPickerGrid
        });

        // Two-column form fields
        var formGrid = new Grid();
        formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var r = 0; r < 3; r++)
            formGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _clientNameBox = new TextBox { Text = source?.ClientName ?? string.Empty, Style = (Style)Application.Current.FindResource("FieldTextBox") };
        _petNameBox = new TextBox { Text = source?.PetName ?? string.Empty, Style = (Style)Application.Current.FindResource("FieldTextBox") };
        _typeBox = new ComboBox
        {
            ItemsSource = ReminderTypes,
            SelectedItem = source?.Type is { Length: > 0 } t && ReminderTypes.Contains(t) ? t : ReminderTypes[0],
            Style = (Style)Application.Current.FindResource("FieldComboBox")
        };
        _channelBox = new ComboBox
        {
            ItemsSource = ReminderChannels,
            SelectedItem = source?.Channel is { Length: > 0 } ch && ReminderChannels.Contains(ch) ? ch : (smtpReady ? "Email" : "SMS"),
            Style = (Style)Application.Current.FindResource("FieldComboBox")
        };
        var defaultDue = existing?.DueDate ?? DateTime.Today.AddDays(1);
        _duePicker = new DatePicker { SelectedDate = defaultDue, Padding = new Thickness(8, 7, 8, 7), BorderBrush = ResourceBrush("LineBrush") };
        _statusBox = new ComboBox
        {
            ItemsSource = ReminderStatuses,
            SelectedItem = existing?.Status is { Length: > 0 } st && ReminderStatuses.Contains(st) ? st : "Scheduled",
            Style = (Style)Application.Current.FindResource("FieldComboBox")
        };

        AddField(formGrid, 0, 0, "Client name *", _clientNameBox);
        AddField(formGrid, 0, 2, "Patient name *", _petNameBox);
        AddField(formGrid, 1, 0, "Reminder type *", _typeBox);
        AddField(formGrid, 1, 2, "Delivery channel *", _channelBox);
        AddField(formGrid, 2, 0, "Due date *", _duePicker);
        AddField(formGrid, 2, 2, "Status *", _statusBox);
        body.Children.Add(formGrid);

        // Message header + template generator button
        var msgHeader = new Grid { Margin = new Thickness(0, 2, 0, 6) };
        msgHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        msgHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        msgHeader.Children.Add(new TextBlock
        {
            Text = "Message *",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResourceBrush("InkBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        var templateBtn = new Button
        {
            Content = "Fill suggested message",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = ResourceBrush("ForestBrush"),
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand
        };
        Grid.SetColumn(templateBtn, 1);
        msgHeader.Children.Add(templateBtn);
        body.Children.Add(msgHeader);

        _messageBox = new TextBox
        {
            Text = source?.Message ?? string.Empty,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 84,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Style = (Style)Application.Current.FindResource("FieldTextBox"),
            Margin = new Thickness(0, 0, 0, 12)
        };
        body.Children.Add(_messageBox);

        clearClientBtn.Click += (_, _) =>
        {
            _linkedClient = null;
            _clientNameBox.Text = string.Empty;
            _petNameBox.Text = string.Empty;
            UpdateClientBanner();
        };
        templateBtn.Click += (_, _) => _messageBox.Text = BuildSuggestedMessage();

        _sendEmailNowBox = new CheckBox
        {
            Content = smtpReady
                ? "Send this reminder immediately via automated Gmail SMTP upon saving (when Email channel is selected)."
                : "Open email draft upon saving (when Email channel is selected).",
            IsChecked = false,
            Foreground = ResourceBrush("InkBrush"),
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 8)
        };
        body.Children.Add(_sendEmailNowBox);

        _channelBox.SelectionChanged += (_, _) => UpdateSendNowVisibility();
        _statusBox.SelectionChanged += (_, _) => UpdateSendNowVisibility();
        _typeBox.SelectionChanged += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_messageBox.Text))
                _messageBox.Text = BuildSuggestedMessage();
        };

        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 610 };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        // Footer
        var footer = new Grid { Margin = new Thickness(24, 8, 24, 20) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _errorText = new TextBlock
        {
            Foreground = ResourceBrush("DangerBrush"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        footer.Children.Add(_errorText);

        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var cancel = new Button
        {
            Content = "Cancel",
            Style = (Style)Application.Current.FindResource("OutlineButton"),
            Margin = new Thickness(0, 0, 8, 0),
            MinWidth = 90
        };
        cancel.Click += (_, _) => DialogResult = false;
        var save = new Button
        {
            Content = existing is null ? "Schedule reminder" : "Save changes",
            Style = (Style)Application.Current.FindResource("PrimaryButton"),
            MinWidth = 136,
            IsDefault = true
        };
        save.Click += Save_Click;
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        Grid.SetColumn(actions, 1);
        footer.Children.Add(actions);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = new Border
        {
            Margin = new Thickness(16),
            Background = Brushes.White,
            BorderBrush = ResourceBrush("LineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(16, 29, 22),
                BlurRadius = 28,
                ShadowDepth = 8,
                Opacity = 0.24
            },
            Child = root
        };

        KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            DialogResult = false;
            args.Handled = true;
        };

        UpdateClientBanner();
        UpdateSendNowVisibility();
    }

    public bool? ShowModal()
    {
        var mainWindow = Owner as MainWindow;
        mainWindow?.SetModalState(true);
        try
        {
            return ShowDialog();
        }
        finally
        {
            mainWindow?.SetModalState(false);
        }
    }

    private void OpenClientSearch()
    {
        var picker = new ClientPickerDialog(this, _clients, "Search & select client",
            "Find any registered client by name, pet, phone, email, or ID to link this reminder.");
        if (picker.ShowDialog() != true || picker.SelectedClient is not { } selected) return;
        _linkedClient = selected;
        _clientNameBox.Text = selected.ClientName;
        _petNameBox.Text = selected.PetName;
        if (ClientEmailService.IsValidAddress(selected.Email) && !PromotionWorkflowService.HasValidPhone(selected.Phone))
            _channelBox.SelectedItem = "Email";
        else if (!ClientEmailService.IsValidAddress(selected.Email) && PromotionWorkflowService.HasValidPhone(selected.Phone))
            _channelBox.SelectedItem = "SMS";
        if (string.IsNullOrWhiteSpace(_messageBox.Text))
            _messageBox.Text = BuildSuggestedMessage();
        UpdateClientBanner();
        _errorText.Text = string.Empty;
    }

    private void UpdateClientBanner()
    {
        if (_linkedClient is not null)
        {
            var phone = PromotionWorkflowService.HasValidPhone(_linkedClient.Phone) ? _linkedClient.Phone.Trim() : "No phone";
            var email = ClientEmailService.IsValidAddress(_linkedClient.Email) ? _linkedClient.Email.Trim() : "No email";
            _linkedClientBanner.Text = $"{_linkedClient.ClientName} — {_linkedClient.PetName} ({_linkedClient.Id}) · {phone} · {email}";
        }
        else
        {
            _linkedClientBanner.Text = "No client profile linked yet. Click 'Search client' to pick a registered client, or enter details manually below.";
        }
    }

    private void UpdateSendNowVisibility()
    {
        var canSendEmail = ResultChannel == "Email" && ResultStatus != "Sent";
        _sendEmailNowBox.IsEnabled = canSendEmail;
        if (!canSendEmail) _sendEmailNowBox.IsChecked = false;
    }

    private string BuildSuggestedMessage()
    {
        var client = string.IsNullOrWhiteSpace(ResultClientName) ? "there" : ResultClientName.Split(' ')[0];
        var pet = string.IsNullOrWhiteSpace(ResultPetName) ? "your pet" : ResultPetName;
        var due = ResultDueDate.ToString("MMMM d, yyyy");
        return ResultType switch
        {
            "Appointment reminder" => $"Hi {client}, this is a friendly reminder about {pet}'s upcoming visit on {due}. Please reply or call PawCare if you need to reschedule.",
            "Post-visit check-in" => $"Hi {client}, we're checking in to see how {pet} is feeling after the recent clinic visit. Let us know if you have any questions!",
            "Vaccination reminder" => $"Hi {client}, {pet}'s next vaccination is due around {due}. Reply or contact PawCare Clinic to book a convenient appointment.",
            "Medication follow-up" => $"Hi {client}, checking in on {pet}'s medication progress and refill schedule. Contact PawCare Clinic if you notice any side effects or need refills.",
            _ => $"Hi {client}, it's time for {pet}'s preventive wellness checkup. Contact PawCare Clinic to schedule a visit."
        };
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ResultClientName))
        {
            _errorText.Text = "Select a client or enter the client name.";
            return;
        }
        if (string.IsNullOrWhiteSpace(ResultPetName))
        {
            _errorText.Text = "Enter the patient name.";
            return;
        }
        if (_duePicker.SelectedDate is null)
        {
            _errorText.Text = "Choose a due date for this reminder.";
            return;
        }
        if (string.IsNullOrWhiteSpace(ResultMessage))
        {
            _errorText.Text = "Enter a reminder message (or click 'Fill suggested message').";
            return;
        }

        // Resolve linked client if user typed manually
        var resolved = _linkedClient ?? _clients.FirstOrDefault(x =>
            string.Equals(x.ClientName?.Trim(), ResultClientName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.PetName?.Trim(), ResultPetName, StringComparison.OrdinalIgnoreCase));
        if (resolved is not null) _linkedClient = resolved;

        if (ResultChannel == "Email" && (resolved is null || !ClientEmailService.IsValidAddress(resolved.Email)))
        {
            _errorText.Text = "This client has no valid email address on file. Choose SMS/Phone or update their Client profile email first.";
            return;
        }
        if (ResultChannel is "SMS" or "Phone" && resolved is not null && !PromotionWorkflowService.HasValidPhone(resolved.Phone))
        {
            _errorText.Text = $"This client has no valid phone number on file for {ResultChannel}. Choose Email or update their Client profile.";
            return;
        }

        DialogResult = true;
    }

    private static void AddField(Grid grid, int row, int col, string label, Control control)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResourceBrush("InkBrush"),
            Margin = new Thickness(0, 0, 0, 6)
        });
        panel.Children.Add(control);
        Grid.SetRow(panel, row);
        Grid.SetColumn(panel, col);
        grid.Children.Add(panel);
    }

    private static Brush ResourceBrush(string key) => (Brush)Application.Current.FindResource(key);
}
