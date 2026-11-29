using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using PawCare.Desktop.Models;
using PawCare.Desktop.Services;
using PawCare.Desktop.Views;

namespace PawCare.Desktop.Controls;

public sealed class PromotionRecipientPickerDialog : Window
{
    private sealed record RecipientRow(
        ClientRecord Client,
        string ClientName,
        string Patient,
        string Email,
        string SegmentStatus,
        string DeliveryStatus,
        bool MatchesSegment,
        bool AlreadyContacted);

    private readonly IReadOnlyList<RecipientRow> _allRows;
    private readonly TextBox _searchBox;
    private readonly ComboBox _filterBox;
    private readonly DataGrid _grid;
    private readonly TextBlock _summaryText;
    private readonly TextBlock _selectedText;
    private readonly TextBlock _errorText;

    public ClientRecord? SelectedClient { get; private set; }

    public PromotionRecipientPickerDialog(
        Window owner,
        PromotionRecord promotion,
        ClinicData data,
        bool smtpEnabled)
    {
        Owner = owner;
        Title = "Email one client";
        Width = 900;
        Height = 650;
        MinWidth = 760;
        MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;

        var today = DateTime.Today;
        var contacted = new HashSet<string>(promotion.ContactedClientIds ?? [], StringComparer.Ordinal);
        var segmentIds = PromotionWorkflowService.MatchingAudience(data, promotion, today)
            .Select(x => x.Id)
            .ToHashSet(StringComparer.Ordinal);

        _allRows = data.Clients
            .Where(x => x.MarketingConsent && ClientEmailService.IsValidAddress(x.Email))
            .Select(x =>
            {
                var inSegment = segmentIds.Contains(x.Id);
                var isContacted = contacted.Contains(x.Id);
                return new RecipientRow(
                    x,
                    x.ClientName,
                    string.IsNullOrWhiteSpace(x.Species) ? x.PetName : $"{x.PetName} · {x.Species}",
                    x.Email.Trim(),
                    inSegment ? "Segment match" : "Consented client",
                    isContacted ? "Already contacted" : "Not contacted",
                    inSegment,
                    isContacted);
            })
            .OrderByDescending(x => x.MatchesSegment)
            .ThenBy(x => x.AlreadyContacted ? 1 : 0)
            .ThenBy(x => x.ClientName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Patient, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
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
                        Text = "Email one client",
                        FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
                        FontSize = 21,
                        FontWeight = FontWeights.Bold,
                        Foreground = ResourceBrush("ForestDarkBrush")
                    },
                    new TextBlock
                    {
                        Text = $"{promotion.Name} ({promotion.Code}) · {promotion.OfferValue} · Segment: {promotion.Audience} · {(smtpEnabled ? "Automated Gmail SMTP ready" : "Email draft mode")}",
                        FontSize = 11,
                        Foreground = ResourceBrush("MutedBrush"),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 5, 0, 0)
                    }
                }
            }
        };
        root.Children.Add(header);

        // Search & Filter Bar with explicit Search button
        var searchBar = new Grid { Margin = new Thickness(24, 16, 24, 8) };
        searchBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _searchBox = new TextBox
        {
            Style = (Style)Application.Current.FindResource("FieldTextBox"),
            Height = 38,
            Padding = new Thickness(12, 8, 12, 8),
            ToolTip = "Search by client name, pet name, email, phone, or ID"
        };
        var searchHint = new TextBlock
        {
            Text = "Search client name, pet, email, or phone…",
            FontSize = 11,
            Foreground = ResourceBrush("MutedBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(13, 0, 10, 0),
            IsHitTestVisible = false
        };
        var searchHost = new Grid();
        searchHost.Children.Add(_searchBox);
        searchHost.Children.Add(searchHint);
        _searchBox.TextChanged += (_, _) =>
        {
            searchHint.Visibility = string.IsNullOrWhiteSpace(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            ApplyFilter();
        };
        _searchBox.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                ApplyFilter();
                args.Handled = true;
            }
        };
        searchBar.Children.Add(searchHost);

        var searchButton = new Button
        {
            Content = "Search",
            Style = (Style)Application.Current.FindResource("SecondaryButton"),
            MinHeight = 38,
            MinWidth = 84,
            Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(8, 0, 0, 0)
        };
        searchButton.Click += (_, _) => ApplyFilter();
        Grid.SetColumn(searchButton, 1);
        searchBar.Children.Add(searchButton);

        _filterBox = new ComboBox
        {
            Style = (Style)Application.Current.FindResource("FieldComboBox"),
            Height = 38,
            Width = 220,
            Margin = new Thickness(10, 0, 0, 0),
            ItemsSource = new[]
            {
                "All consented (segment first)",
                "Segment matches only",
                "Not yet contacted",
                "Already contacted"
            },
            SelectedIndex = 0
        };
        _filterBox.SelectionChanged += (_, _) => ApplyFilter();

        var clearButton = new Button
        {
            Content = "Clear",
            Style = (Style)Application.Current.FindResource("OutlineButton"),
            MinHeight = 38,
            MinWidth = 70,
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(8, 0, 0, 0)
        };
        clearButton.Click += (_, _) =>
        {
            _searchBox.Text = string.Empty;
            _filterBox.SelectedIndex = 0;
            ApplyFilter();
            _searchBox.Focus();
        };
        Grid.SetColumn(clearButton, 2);
        searchBar.Children.Add(clearButton);

        Grid.SetColumn(_filterBox, 3);
        searchBar.Children.Add(_filterBox);

        Grid.SetRow(searchBar, 1);
        root.Children.Add(searchBar);

        // Summary strip
        _summaryText = new TextBlock
        {
            FontSize = 10,
            Foreground = ResourceBrush("MutedBrush"),
            Margin = new Thickness(24, 0, 24, 8),
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetRow(_summaryText, 2);
        root.Children.Add(_summaryText);

        // Recipient DataGrid
        _grid = new DataGrid
        {
            Margin = new Thickness(24, 0, 24, 12),
            AutoGenerateColumns = false,
            IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow
        };
        _grid.Columns.Add(new DataGridTextColumn { Header = "CLIENT", Binding = new Binding(nameof(RecipientRow.ClientName)), Width = 175 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "PATIENT", Binding = new Binding(nameof(RecipientRow.Patient)), Width = 145 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "EMAIL", Binding = new Binding(nameof(RecipientRow.Email)), Width = 220 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "SEGMENT", Binding = new Binding(nameof(RecipientRow.SegmentStatus)), Width = 125 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "STATUS", Binding = new Binding(nameof(RecipientRow.DeliveryStatus)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _grid.SelectionChanged += (_, _) => UpdateSelectionBanner();
        _grid.MouseDoubleClick += (_, _) => ConfirmSelection();
        Grid.SetRow(_grid, 3);
        root.Children.Add(_grid);

        // Selected recipient card
        _selectedText = new TextBlock
        {
            FontSize = 11,
            Foreground = ResourceBrush("ForestDarkBrush"),
            TextWrapping = TextWrapping.Wrap
        };
        var selectedBanner = new Border
        {
            Background = ResourceBrush("SagePaleBrush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(24, 0, 24, 10),
            Child = _selectedText
        };
        Grid.SetRow(selectedBanner, 4);
        root.Children.Add(selectedBanner);

        // Footer
        var footer = new Grid { Margin = new Thickness(24, 4, 24, 20) };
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

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var cancel = new Button
        {
            Content = "Cancel",
            Style = (Style)Application.Current.FindResource("OutlineButton"),
            Margin = new Thickness(0, 0, 8, 0),
            MinWidth = 90
        };
        cancel.Click += (_, _) => DialogResult = false;
        var confirm = new Button
        {
            Content = smtpEnabled ? "Review & send email" : "Continue to draft",
            Style = (Style)Application.Current.FindResource("PrimaryButton"),
            MinWidth = 148
        };
        confirm.Click += (_, _) => ConfirmSelection();
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);
        Grid.SetRow(footer, 5);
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

        ApplyFilter();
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

    private void ApplyFilter()
    {
        var term = _searchBox.Text.Trim();
        var mode = _filterBox.SelectedIndex;
        var filtered = _allRows.Where(row =>
        {
            var matchesMode = mode switch
            {
                1 => row.MatchesSegment,
                2 => !row.AlreadyContacted,
                3 => row.AlreadyContacted,
                _ => true
            };
            if (!matchesMode) return false;
            if (string.IsNullOrEmpty(term)) return true;
            return Contains(row.Client.ClientName, term) ||
                   Contains(row.Client.PetName, term) ||
                   Contains(row.Client.Email, term) ||
                   Contains(row.Client.Phone, term) ||
                   Contains(row.Client.Breed, term) ||
                   Contains(row.Client.Id, term);
        }).ToArray();

        _grid.ItemsSource = filtered;
        if (filtered.Length > 0)
            _grid.SelectedIndex = 0;

        var segmentCount = _allRows.Count(x => x.MatchesSegment);
        var uncontactedCount = _allRows.Count(x => !x.AlreadyContacted);
        _summaryText.Text = _allRows.Count == 0
            ? "No consented clients with a valid email address were found. Add or update a client profile with an email and promotional consent first."
            : $"Showing {filtered.Length} of {_allRows.Count} consented client{(_allRows.Count == 1 ? "" : "s")} with valid email · {segmentCount} match segment · {uncontactedCount} not yet contacted";
        _errorText.Text = string.Empty;
        UpdateSelectionBanner();
    }

    private void UpdateSelectionBanner()
    {
        if (_grid.SelectedItem is RecipientRow row)
        {
            _selectedText.Text = $"Selected: {row.ClientName} ({row.Patient}) — {row.Email} · {row.SegmentStatus} · {row.DeliveryStatus}";
        }
        else
        {
            _selectedText.Text = "Select a consented client from the list above (or double-click a row) to preview and send this promotional email.";
        }
    }

    private void ConfirmSelection()
    {
        if (_grid.SelectedItem is not RecipientRow row)
        {
            _errorText.Text = "Select a client from the list before continuing.";
            return;
        }
        SelectedClient = row.Client;
        DialogResult = true;
    }

    private static bool Contains(string? source, string term) =>
        source?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private static Brush ResourceBrush(string key) => (Brush)Application.Current.FindResource(key);
}
