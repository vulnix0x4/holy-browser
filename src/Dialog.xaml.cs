using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HolyBrowser;

public partial class Dialog : Window
{
    private Func<Container, bool>? save;
    private Container? draft;
    private Firefox? browser;
    private Updater? updater;
    internal bool RequestSetup { get; private set; }

    public Dialog(Window owner, string title, string body, string action)
    {
        InitializeComponent();
        Owner = owner;
        Heading.Text = Title = title;
        Body.Text = body;
        Confirm.Content = action;
        if (body.Length == 0) Body.Visibility = Visibility.Collapsed;
        if (owner is MainWindow window)
        {
            Loaded += (_, _) => window.Shade.Visibility = Visibility.Visible;
            Closed += (_, _) => window.Shade.Visibility = Visibility.Collapsed;
        }
        if (action == "Got it") CancelButton.Visibility = Visibility.Collapsed;
        if (action == "Delete")
        {
            Confirm.Background = Artwork.Brush("#B5384F");
            Confirm.BorderBrush = Artwork.Brush("#E65F61");
            Confirm.IsDefault = false;
        }
    }

    private void CloseDialog(object sender, RoutedEventArgs args) => DialogResult = false;

    internal void ShowPrivacy(Firefox firefox, string guard, bool? ublock, Updater? updates = null)
    {
        browser = firefox;
        GuardInfo.Text = guard;
        BlockerStatus.Text = ublock switch { true => "Enabled", false => "Not detected", null => "Per profile" };
        if (ublock == true) BlockerStatus.Foreground = Artwork.Brush("#73DCB4");
        Resist.IsChecked = firefox.ResistFingerprinting;
        PrivacySettings.Visibility = Visibility.Visible;
        if (updates != null)
        {
            updater = updates;
            AutoUpdate.IsChecked = updates.Automatic;
            UpdateInfo.Text = $"Version {updates.Current}. " + (updates.Automatic ? updates.Status + " " : "") +
                "Checks and downloads use GitHub outside the Proton extension, so GitHub can see this PC’s IP address.";
            UpdateSettings.Visibility = Visibility.Visible;
        }
        ShowDialog();
    }

    private void SetupFromPrivacy(object sender, RoutedEventArgs args)
    {
        Accept(sender, args);
        RequestSetup = DialogResult == true;
    }

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
        {
            e.Handled = true;
            DialogResult = false;
            return;
        }
        base.OnKeyDown(e);
    }

    internal void ShowShortcuts()
    {
        (string name, string keys)[] shortcuts = [
            ("Search the library", "Ctrl + K  /  Ctrl + F"),
            ("Open the first search result", "Enter"),
            ("Clear search or close a dialog", "Esc"),
            ("Create a saved session", "Ctrl + N"),
            ("Open a temporary session", "Ctrl + T"),
            ("Open by position in the list", "Ctrl + 1–9"),
            ("Show shortcuts", "F1")
        ];
        foreach (var (name, keys) in shortcuts)
        {
            var row = new DockPanel { Margin = new Thickness(0,6,0,6) };
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Right, Background = Artwork.Brush("#2A2B39"),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(9,4,9,4),
                Child = new TextBlock { Text = keys, FontSize = 13, Foreground = (Brush)FindResource("Violet") } });
            Details.Children.Add(row);
        }
        ShowDialog();
    }

    internal bool? ShowSetup()
    {
        (string title, string text)[] steps = [
            ("Sign in to the extension", "Open Proton VPN from the Firefox Extensions menu and select Keep me signed in."),
            ("Connect once", "Choose a server and wait for Connected in Proton. Auto connect is enabled for future launches."),
            ("Check the connection if a page is blocked", "The guard blocks direct browsing and searches. Retry after Proton connects. Sign-in, encrypted DNS and browser maintenance have limited exceptions.")
        ];
        int number = 0;
        foreach (var (title, text) in steps)
        {
            var row = new DockPanel { Margin = new Thickness(0,18,0,0) };
            row.Children.Add(new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14),
                Background = Artwork.Brush("#352957"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0,0,12,0),
                Child = new TextBlock { Text = (++number).ToString(), FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("Violet") } });
            var copy = new StackPanel();
            copy.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap });
            copy.Children.Add(new TextBlock { Text = text, LineHeight = 21, Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(0,4,0,0), TextWrapping = TextWrapping.Wrap });
            row.Children.Add(copy);
            Details.Children.Add(row);
        }
        return ShowDialog();
    }

    private void UpdateTile()
    {
        var color = Container.Colors[draft!.Color];
        Tile.Background = Artwork.Brush("#25" + color[1..]);
        Symbol.Text = Artwork.Symbols[draft.Symbol];
        Symbol.Foreground = Artwork.Brush(color);
    }

    public bool Edit(Container item, Func<Container, bool> onSave)
    {
        save = onSave;
        draft = item;
        UpdateTile();
        Editor.Visibility = Visibility.Visible;
        NameField.Text = item.Name;
        Loaded += (_, _) => { NameField.Focus(); NameField.SelectAll(); };
        Choices(ColorsRow, ["Violet","Blue","Mint","Coral","Rose","Gold"], item.Color, i =>
            new Ellipse { Width = 23, Height = 23, Fill = Artwork.Brush(Container.Colors[i]) },
            i => draft = draft with { Color = i });
        Choices(IconsRow, Container.Symbols, item.Symbol, i => new TextBlock {
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 18, Text = Artwork.Symbols[i]
        }, i => draft = draft with { Symbol = i });
        return ShowDialog() == true;
    }

    private void Choices(StackPanel row, string[] names, int selected, Func<int, UIElement> make, Action<int> select)
    {
        void Highlight(int index)
        {
            foreach (Button b in row.Children)
                b.BorderBrush = (int)b.Tag == index ? Artwork.Brush("#C4AEFF") : Brushes.Transparent;
        }
        for (int i = 0; i < names.Length; i++)
        {
            var button = new Button { Content = make(i), ToolTip = names[i], Tag = i, Width = 44, Height = 44,
                Margin = new Thickness(0,0,8,0), Padding = new Thickness(2), BorderThickness = new Thickness(2) };
            System.Windows.Automation.AutomationProperties.SetName(button, names[i]);
            button.Click += (_, _) => { Highlight((int)button.Tag); select((int)button.Tag); UpdateTile(); };
            row.Children.Add(button);
        }
        Highlight(selected);
    }

    private void Accept(object sender, RoutedEventArgs args)
    {
        try
        {

            if (browser != null && browser.ResistFingerprinting != (Resist.IsChecked == true))
                browser.ResistFingerprinting = Resist.IsChecked == true;
            if (updater != null && updater.Automatic != (AutoUpdate.IsChecked == true))
            {
                updater.Automatic = AutoUpdate.IsChecked == true;
                if (updater.Automatic) _ = Task.Run(updater.Check);
            }
            if (draft != null && save != null && !save(draft with { Name = NameField.Text.Trim() })) return;
            DialogResult = true;
        }
        catch (Exception e)
        {
            Error.Text = e.Message;
            Error.Visibility = Visibility.Visible;
        }
    }
}
