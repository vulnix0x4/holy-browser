using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace HolyBrowser;

public partial class MainWindow : Window
{
    private readonly Library previousProfiles;
    private readonly Library shared;
    private readonly SharedTabs tabs;
    private readonly Updater? updater;
    private bool legacy;
    private Library store => legacy ? previousProfiles : shared;
    private Guid? Pending => tabs.Pending ?? sessions.Preparing;
    private bool Busy(Guid id) => legacy ? sessions.Busy(id) : tabs.Open.Contains(id) || tabs.Pending == id;
    private readonly Sessions sessions;
    private int filter;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private List<Card> previous = [];
    private bool closing;
    private bool byTime = true, descending = true;
    private readonly Button[] views;
    public static readonly DependencyProperty RowHeightProperty =
        DependencyProperty.Register(nameof(RowHeight), typeof(double), typeof(MainWindow), new PropertyMetadata(76d));
    public double RowHeight { get => (double)GetValue(RowHeightProperty); set => SetValue(RowHeightProperty, value); }

    private record Card(Container Item, bool Open, bool Starting, string When, bool Available)
    {
        public string Symbol => Artwork.Symbols[Item.Symbol];
        public string Accent => Container.Colors[Item.Color];
        public string Tint => "#25" + Accent[1..];
        public string Status => Starting ? "Starting" : Open ? "Open" : Item.Temporary && Item.LastOpened != null ? "Cleaning up" : "Closed";
        public string Indicator => Starting ? "#F3C784" : Open ? "#5ED9A6" : "#82859A";
        public string Ink => Open && !Starting ? "#73DCB4" : "#B5B7CB";
        public string Action => Starting ? "Starting" : Open ? "Switch" : "Open";
        public string Tip => $"{Action} {Item.Name} in Firefox";
        public string MenuLabel => $"Options for {Item.Name}";
    }

    internal MainWindow(Library library, Updater? updater = null)
    {
        this.updater = updater;
        previousProfiles = library;
        shared = new Library(library.Root, shared: true);
        tabs = new SharedTabs(shared);
        sessions = new(previousProfiles);
        InitializeComponent();
        views = [All, OpenNow, Pinned, Temps];
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        StateChanged += (_, _) =>
        {
            Frame.Margin = new Thickness(WindowState == WindowState.Maximized ? 8 : 0);
            MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        };
        SizeChanged += (_, _) => Layout();
        Layout();
        Closing += (_, args) =>
        {
            if (Pending != null || sessions.NeedsCleanup)
            {
                args.Cancel = true;
                closing = true;
                Hide();
            }
        };
        IsVisibleChanged += (_, _) => { if (IsVisible) closing = false; };
        Closed += (_, _) => timer.Stop();
        timer.Tick += (_, _) =>
        {
            if (!IsEnabled) return;
            PollTabs();
            var warning = sessions.Poll(DateTime.UtcNow);
            if (warning != null) Message(warning);
            if (closing && !sessions.NeedsCleanup && Pending == null) { Close(); return; }
            Refresh();
        };
        timer.Start();
        PollTabs();
        UpdateLibraryInfo();
        Refresh();
    }

    private void Layout()
    {
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var compact = width < 980;
        Rail.Width = new GridLength(compact ? 74 : 218);
        foreach (var label in new[] { Brand, NavTitle, AllLabel, OpenNowLabel, PinnedLabel, TempsLabel,
                                      AllCount, OpenNowCount, PinnedCount, TempsCount, UpdateLabel, ModeLabel, KeysLabel, Runtime })
            label.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        SortTime.Visibility = width < 880 ? Visibility.Collapsed : Visibility.Visible;
        var shortWindow = ActualHeight is > 0 and < 610;
        RowHeight = shortWindow ? 56 : 76;
        Logo.Margin = new Thickness(9, 22, 0, shortWindow ? 20 : 38);
        Page.Margin = new Thickness(30, 2, 30, shortWindow ? 5 : 30);
        VpnTitle.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        VpnSetup.Margin = new Thickness(0, shortWindow ? 7 : 17, 0, 0);
        Scope.Margin = new Thickness(0, shortWindow ? 4 : 0, 0, 0);
        UpdateToolbar();
        var bodyWidth = width - Rail.Width.Value - 60;
        Hero.Height = shortWindow ? 124 : ActualHeight < 760 ? 186 : Math.Clamp(bodyWidth * 0.216, 186, 258);
        SearchBox.Margin = new Thickness(30 + Math.Max(0, (bodyWidth - Page.MaxWidth) / 2), 0, 0, 0);
        Heading.FontSize = width < 880 ? 21 : 24;
        Scope.MaxWidth = width - Rail.Width.Value < 810 ? 285 : 430;
    }

    private void UpdateToolbar()
    {
        bool small = ActualHeight is > 0 and < 610;
        Toolbar.Margin = new Thickness(0, Hero.Visibility == Visibility.Visible ? (small ? 16 : 28) : 8, 0, small ? 10 : 17);
    }

    private void PollTabs()
    {
        try { tabs.Poll(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Message(e.Message); }
    }

    private void UpdateLibraryInfo()
    {
        Runtime.Text = store.Browser.Version is string version ? $"Firefox {version}" : "Firefox required";
        Message(string.Join("\n", store.Warnings));
    }

    private void Dismiss(object sender, RoutedEventArgs args) => Message("");
    private void Message(string text)
    {
        if (text.Length > 0 && text != Notice.Text) Scroller.ScrollToHome();
        Notice.Text = text;
        Alert.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Refresh()
    {
        if (!IsInitialized) return;
        var ordered = store.Items.OrderByDescending(x => x.Pinned);
        var names = StringComparer.CurrentCultureIgnoreCase;
        if (byTime)
            ordered = (descending ? ordered.ThenByDescending(x => x.LastOpened) : ordered.ThenBy(x => x.LastOpened))
                .ThenBy(x => x.Name, names);
        else
            ordered = descending ? ordered.ThenByDescending(x => x.Name, names) : ordered.ThenBy(x => x.Name, names);
        var cards = ordered.Select(x =>
        {
            var busy = Busy(x.Id);
            var starting = legacy ? sessions.Starting(x.Id) : tabs.Pending == x.Id;
            var cleanup = x.Temporary && x.LastOpened != null && !busy;
            return new Card(x, busy, starting, LastUsed(x), Pending == null && !starting && !cleanup);
        }).ToList();
        UpdateButton.Visibility = updater?.Ready != null ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.ToolTip = $"Restart to update to version {updater?.Ready}";
        PrivacyButton.IsEnabled = UpdateButton.IsEnabled = Mode.IsEnabled = VpnSetup.IsEnabled = TempButton.IsEnabled = CreateButton.IsEnabled = Pending == null;
        var installed = tabs.Installed;
        var restart = !legacy && tabs.NeedsRestart;
        Hero.Visibility = !legacy && (!installed || restart) ? Visibility.Visible : Visibility.Collapsed;
        UpdateToolbar();
        GuardStatus.Text = Pending != null && !store.Browser.Ready ? "Preparing Firefox…" :
            legacy ? "Guard loads with each profile" :
            tabs.Pending != null ? "Checking VPN guard…" :
            restart ? "Restart Firefox to load the guard" :
            tabs.Running ? "VPN guard active" : "VPN guard on startup";
        PrivacyButton.ToolTip = GuardStatus.Text + " · Privacy settings and VPN setup";
        Scope.Text = tabs.Running && !installed ? "Waiting for the Proton VPN extension. Check Firefox for details." :
            "One sign-in for all containers. Check your connection in Proton.";
        AllCount.Text = cards.Count.ToString();
        OpenNowCount.Text = cards.Count(x => x.Open).ToString();
        PinnedCount.Text = cards.Count(x => x.Item.Pinned).ToString();
        TempsCount.Text = cards.Count(x => x.Item.Temporary).ToString();
        AllLabel.Text = legacy ? "All profiles" : "All containers";
        All.ToolTip = AllLabel.Text;
        Mode.ToolTip = ModeLabel.Text = legacy ? "Shared containers" : "Previous profiles";
        CreateLabel.Text = legacy ? "New profile" : "New container";
        Placeholder.Text = legacy ? "Search profiles" : "Search containers";
        foreach (var view in views) view.Tag = view == views[filter] ? "selected" : null;
        var arrow = descending ? "\uE74B" : "\uE74A";
        NameSort.Text = byTime ? "" : arrow;
        TimeSort.Text = byTime ? arrow : "";
        var term = Search.Text.Trim();
        Heading.Text = filter switch { 1 => "Open now", 2 => "Pinned", 3 => "Temporary", _ => AllLabel.Text };
        var matching = cards.Where(x => (filter switch { 1 => x.Open, 2 => x.Item.Pinned, 3 => x.Item.Temporary, _ => true }) &&
            x.Item.Name.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!matching.SequenceEqual(previous))
        {
            Cards.ItemsSource = matching;
            previous = matching;
        }
        EmptyPanel.Visibility = matching.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Headers.Visibility = matching.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (matching.Count != 0) return;
        (EmptyIcon.Text, Empty.Text, EmptyTip.Text) = term.Length > 0 ?
            ("\uE721", "No matches", "Try a different name or clear your search.") : filter switch
            {
                1 => ("\uE8A7", "Nothing open", "Open an item from your library to see it here."),
                2 => ("\uE718", "No pins yet", "Choose Pin to top in the ••• menu to keep a favorite here."),
                3 => ("\uE916", "No temporary sessions", "Choose Temporary to start a session that clears site data on close."),
                _ => ("\uE710", "Your library is empty", $"Choose {CreateLabel.Text} to get started.")
            };
    }

    private void SelectView(object sender, RoutedEventArgs args)
    {
        filter = Array.IndexOf(views, sender);
        Search.Clear();
        Scroller.ScrollToHome();
        Refresh();
    }

    private void Sort(object sender, RoutedEventArgs args)
    {
        var time = sender == SortTime;
        descending = byTime == time ? !descending : time;
        byTime = time;
        Refresh();
    }

    private static string LastUsed(Container item)
    {
        if (item.Temporary) return "Deletes on exit";
        if (item.LastOpened is not DateTime last) return "Never opened";
        var age = DateTime.UtcNow - last;
        return age.TotalMinutes < 1 ? "Just now" : age.TotalHours < 1 ? $"{(int)age.TotalMinutes} min ago" :
            age.TotalDays < 1 ? $"{(int)age.TotalHours} hr ago" : last.ToLocalTime().ToString("MMM d, yyyy");
    }

    private void SearchChanged(object sender, TextChangedEventArgs args)
    {
        if (!IsInitialized) return;
        Placeholder.Visibility = Search.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        Clear.Visibility = Search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Hint.Visibility = Placeholder.Visibility;
        Scroller.ScrollToHome();
        Refresh();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.K or Key.F: Search.Focus(); Search.SelectAll(); break;
                case Key.N when Pending == null: Create(this, e); break;
                case Key.T when Pending == null: Temporary(this, e); break;
                case >= Key.D1 and <= Key.D9: OpenResult(e.Key - Key.D1); break;
                default: return;
            }
        }
        else if (e.Key == Key.Escape) Search.Clear();
        else if (e.Key == Key.Enter && Search.IsKeyboardFocused) OpenResult(0);
        else if (e.Key == Key.F1) Shortcuts(this, e);
        else return;
        e.Handled = true;
    }

    private async void OpenResult(int index)
    {
        if (index < previous.Count && previous[index].Available) await Open(previous[index].Item);
    }

    private void ClearSearch(object sender, RoutedEventArgs args) => Search.Clear();
    private void Minimize(object sender, RoutedEventArgs args) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs args) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Exit(object sender, RoutedEventArgs args) => Close();

    private void Update(object sender, RoutedEventArgs args)
    {
        if (sessions.NeedsCleanup)
        {
            Message("Close your temporary profile windows before restarting to update.");
            return;
        }
        updater!.Relaunch = true;
        Close();
    }

    private void Toggle(object sender, RoutedEventArgs args)
    {
        legacy = !legacy;
        UpdateLibraryInfo();
        SelectView(All, args);
    }

    private void Shortcuts(object sender, RoutedEventArgs args) =>
        new Dialog(this, "Keyboard shortcuts", "", "Got it").ShowShortcuts();

    private void Privacy(object sender, RoutedEventArgs args)
    {
        var dialog = new Dialog(this, "Privacy", legacy ?
            "Previous profiles have separate Proton sign-ins. The fingerprinting switch applies across Holy Browser." :
            "Containers separate site data. Websites may still link you through a shared IP address, device details or account.",
            "Done");
        dialog.ShowPrivacy(store.Browser, GuardStatus.Text, legacy ? null : shared.HasUBlock(Guid.Empty), updater);
        Refresh();
        if (dialog.RequestSetup) Help(sender, args);
    }

    private async void Help(object sender, RoutedEventArgs args)
    {
        var dialog = new Dialog(this, "Proton VPN setup",
            legacy ? "Each previous profile needs its own sign-in. Open a profile from the library and follow these steps." :
            "One sign-in and one VPN location cover all shared containers, including temporary ones.",
            legacy ? "Got it" : "Open Firefox");
        if (dialog.ShowSetup() == true && !legacy) await OpenShared();
    }

    internal async Task OpenShared()
    {
        try
        {
            var setup = tabs.Setup();
            Refresh();
            await setup;
            Message("");
        }
        catch (Exception e) { Message(e.Message); }
        finally { Refresh(); }
    }

    private void Create(object sender, RoutedEventArgs args) =>
        Edit(Container.Create("", store.Items.Count % Container.Colors.Length, store.Items.Count % Container.Symbols.Length), true);

    private void Edit(Container item, bool create)
    {
        var noun = legacy ? "profile" : "container";
        var dialog = new Dialog(this, (create ? "New " : "Edit ") + noun,
            item.Temporary ? "Site data is cleared when this temporary session ends." :
            legacy ? "This profile has separate history, cookies and a separate Proton sign-in." :
            create ? "This container keeps site logins separate and shares your Proton VPN connection." :
                     "Changes appear in Firefox the next time you open or switch to this container.",
            create ? "Create " + noun : "Save changes");
        if (dialog.Edit(item, x => { store.Save(x); return true; }))
        {
            Message("");
            if (create) SelectView(All, new RoutedEventArgs());
            else Refresh();
            var row = previous.FindIndex(x => x.Item.Id == item.Id);
            if (row >= 0)
            {
                Cards.UpdateLayout();
                (Cards.ItemContainerGenerator.ContainerFromIndex(row) as FrameworkElement)?.BringIntoView();
            }
        }
    }

    private async void Temporary(object sender, RoutedEventArgs args)
    {
        if (Pending != null) { Message("Please wait for Firefox to finish starting."); return; }
        var index = 1;
        while (store.Items.Any(x => x.Name.Equals($"Temporary {index}", StringComparison.OrdinalIgnoreCase))) index++;
        var item = Container.Create($"Temporary {index}", 4, 5, true);
        try
        {
            store.Save(item);
            SelectView(All, args);
            await Open(item);
        }
        catch (Exception e) { Message(e.Message); }
    }

    private async void Launch(object sender, RoutedEventArgs args)
    {
        var card = (Card)((Button)sender).DataContext;
        await Open(card.Item);
    }

    private async Task Open(Container item)
    {
        Message("");
        try
        {
            if (!legacy)
            {
                var send = tabs.Send(item);
                Refresh();
                await send;
                return;
            }
            if (Busy(item.Id))
            {
                var handle = await Task.Run(() => BrowserWindow.Find(store.Profile(item.Id), store.Browser.Executable));
                if (!BrowserWindow.Focus(handle)) Message("Firefox is open. Select the window from the Windows taskbar.");
                return;
            }
            var task = sessions.Launch(item);
            Refresh();
            await task;
        }
        catch (Exception e) { Message(e.Message); }
        finally { Refresh(); }
    }

    private void Options(object sender, RoutedEventArgs args)
    {
        var anchor = (Button)sender;
        var item = ((Card)anchor.DataContext).Item;
        if (Pending != null) return;
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var noun = legacy ? "profile" : "container";
        var edit = new MenuItem { Header = "Edit " + noun, Tag = "\uE70F" };
        edit.Click += (_, _) => Edit(item, false);
        menu.Items.Add(edit);
        if (!item.Temporary)
        {
            var pin = new MenuItem { Header = item.Pinned ? "Unpin" : "Pin to top", Tag = item.Pinned ? "\uE77A" : "\uE718" };
            pin.Click += (_, _) =>
            {
                try
                {
                    store.Save(item with { Pinned = !item.Pinned });
                    Refresh();
                    if (!item.Pinned) Scroller.ScrollToHome();
                }
                catch (Exception e) { Message(e.Message); }
            };
            menu.Items.Add(pin);
        }
        var delete = new MenuItem { Header = "Delete " + noun, Tag = "\uE74D", Foreground = Artwork.Brush("#FF8994") };
        delete.Click += async (_, _) =>
        {
            if (Busy(item.Id)) { Message("Close all tabs or windows in this container before deleting it."); return; }
            var dialog = new Dialog(this, $"Delete {item.Name}?",
                !legacy ? "Firefox will remove this container and its site data. The shared browser may open to finish removal." : "This permanently deletes this container’s history, cookies, bookmarks, passwords and extension data.", "Delete");
            if (dialog.ShowDialog() != true) return;
            try
            {
                if (legacy || item.LastOpened == null) store.Delete(item.Id);
                else await tabs.Send(item, true);
                Message("");
                Refresh();
            }
            catch (Exception e) { Message(e.Message); }
        };
        anchor.ContextMenu = menu;
        menu.Closed += (_, _) => anchor.ContextMenu = null;
        menu.Items.Add(delete);
        menu.IsOpen = true;
    }
}
