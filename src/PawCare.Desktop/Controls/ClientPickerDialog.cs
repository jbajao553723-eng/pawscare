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

public sealed class ClientPickerDialog : Window
{
    private sealed record ClientRow(
        ClientRecord Client,
        string ClientName,
        string Patient,
        string Phone,
        string Email,
        string Consent,
        bool HasValidEmail,
        bool HasValidPhone);

    private readonly IReadOnlyList<ClientRow> _allRows;
    private readonly TextBox _searchBox;
    private readonly ComboBox _filterBox;
    private readonly DataGrid _grid;
    private readonly TextBlock _summaryText;
    private readonly TextBlock _selectedText;
    private readonly TextBlock _errorText;

    public ClientRecord? SelectedClient { get; private set; }

    public ClientPickerDialog(Window owner, IEnumerable<ClientRecord> clients, string title = "Select a client", string subtitle = "Search by client name, patient name, phone, email, or client ID.")
    {
        Owner = owner;
        Title = title;
        Width = 900;
        Height = 620;
        MinWidth = 760;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        Background = Brushes.Transparent;

        _allRows = clients
            .Select(x => new ClientRow(
                x,
                x.ClientName,
                string.IsNullOrWhiteSpace(x.Species) ? x.PetName : $"{x.PetName} · {x.Species}",
                string.IsNullOrWhiteSpace(x.Phone) ? "—" : x.Phone.Trim(),
                string.IsNullOrWhiteSpace(x.Email) ? "—" : x.Email.Trim(),
                x.ConsentLabel,
                ClientEmailService.IsValidAddress(x.Email),
                PromotionWorkflowService.HasValidPhone(x.Phone)))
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
                        Text = title,
                        FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
                        FontSize = 21,
                        FontWeight = FontWeights.Bold,
                        Foreground = ResourceBrush("ForestDarkBrush")
                    },
                    new TextBlock
                    {
                        Text = subtitle,
                        FontSize = 11,
                        Foreground = ResourceBrush("MutedBrush"),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 5, 0, 0)
                    }
                }
            }
        };
        root.Children.Add(header);

        // Search & Filter Bar with Search button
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
            ToolTip = "Search by client name, pet name, phone, email, breed, or client ID"
        };
        var searchHint = new TextBlock
        {
            Text = "Search client name, pet, phone, email, or ID…",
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

        _filterBox = new ComboBox
        {
            Style = (Style)Application.Current.FindResource("FieldComboBox"),
            Height = 38,
            Width = 175,
            Margin = new Thickness(10, 0, 0, 0),
            ItemsSource = new[]
            {
                "All clients",
                "Has valid email",
                "Has phone number",
                "Opted in (consent)"
            },
            SelectedIndex = 0
        };
        _filterBox.SelectionChanged += (_, _) => ApplyFilter();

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

        _summaryText = new TextBlock
        {
            FontSize = 10,
            Foreground = ResourceBrush("MutedBrush"),
            Margin = new Thickness(24, 0, 24, 8)
        };
        Grid.SetRow(_summaryText, 2);
        root.Children.Add(_summaryText);

        _grid = new DataGrid
        {
            Margin = new Thickness(24, 0, 24, 12),
            AutoGenerateColumns = false,
            IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow
        };
        _grid.Columns.Add(new DataGridTextColumn { Header = "CLIENT", Binding = new Binding(nameof(ClientRow.ClientName)), Width = 170 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "PATIENT", Binding = new Binding(nameof(ClientRow.Patient)), Width = 140 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "PHONE", Binding = new Binding(nameof(ClientRow.Phone)), Width = 135 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "EMAIL", Binding = new Binding(nameof(ClientRow.Email)), Width = 225 });
        _grid.Columns.Add(new DataGridTextColumn { Header = "CONSENT", Binding = new Binding(nameof(ClientRow.Consent)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _grid.SelectionChanged += (_, _) => UpdateSelectionBanner();
        _grid.MouseDoubleClick += (_, _) => ConfirmSelection();
        Grid.SetRow(_grid, 3);
        root.Children.Add(_grid);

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
            Content = "Use selected client",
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
                1 => row.HasValidEmail,
                2 => row.HasValidPhone,
                3 => row.Client.MarketingConsent,
                _ => true
            };
            if (!matchesMode) return false;
            if (string.IsNullOrEmpty(term)) return true;
            return Contains(row.Client.ClientName, term) ||
                   Contains(row.Client.PetName, term) ||
                   Contains(row.Client.Phone, term) ||
                   Contains(row.Client.Email, term) ||
                   Contains(row.Client.Breed, term) ||
                   Contains(row.Client.Id, term);
        }).ToArray();

        _grid.ItemsSource = filtered;
        if (filtered.Length > 0)
            _grid.SelectedIndex = 0;

        _summaryText.Text = _allRows.Count == 0
            ? "No registered clients found. Add a client profile first."
            : $"Showing {filtered.Length} of {_allRows.Count} registered client{(_allRows.Count == 1 ? "" : "s")}";
        _errorText.Text = string.Empty;
        UpdateSelectionBanner();
    }

    private void UpdateSelectionBanner()
    {
        if (_grid.SelectedItem is ClientRow row)
        {
            _selectedText.Text = $"Selected: {row.ClientName} ({row.Patient}) · Phone: {row.Phone} · Email: {row.Email}";
        }
        else
        {
            _selectedText.Text = "Select a client from the list above (or double-click a row).";
        }
    }

    private void ConfirmSelection()
    {
        if (_grid.SelectedItem is not ClientRow row)
        {
            _errorText.Text = "Select a client before continuing.";
            return;
        }
        SelectedClient = row.Client;
        DialogResult = true;
    }

    private static bool Contains(string? source, string term) =>
        source?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private static Brush ResourceBrush(string key) => (Brush)Application.Current.FindResource(key);
}
