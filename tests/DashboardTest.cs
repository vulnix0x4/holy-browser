using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using HolyBrowser;

internal static class DashboardTest
{
    // Run the actual WPF resources without activating the desktop instance or its profiles.
    public static void Run(Library library, string? output)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {

                var app = new App(startDashboard: false) { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.InitializeComponent();
                var folder = Directory.CreateDirectory(Path.Combine(library.Root, "dashboard-update")).FullName;
                var installed = Path.Combine(folder, "Installed.exe");
                File.WriteAllText(installed, "");
                var updater = new Updater(folder, installed, new Version(0, 9, 0),
                    new UpdaterTest.Releases(UpdaterTest.Tag, File.ReadAllBytes(UpdaterTest.App)));
                var dashboard = new MainWindow(library, updater) { ShowInTaskbar = false, ShowActivated = false };
                void Settle() => dashboard.Dispatcher.Invoke(() => {}, DispatcherPriority.ApplicationIdle);
                void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                dashboard.Show();
                Settle();
                var cards = (ItemsControl)dashboard.FindName("Cards");
                if (cards.Items.Count != 3) throw new Exception("Expected three starter profiles.");
                if (!dashboard.Hero.IsVisible) throw new Exception("Missing first-run instructions");
                if (output != null) Render(dashboard, output + ".first.png");
                if (dashboard.GuardStatus.Text != "VPN guard on startup") throw new Exception("Inactive guard status");
                string Order()
                {
                    Settle();
                    return string.Join(" ", Enumerable.Range(0, cards.Items.Count).Select(i =>
                        System.Windows.Automation.AutomationProperties.GetName(
                            Find<Button>(cards.ItemContainerGenerator.ContainerFromIndex(i), "OptionsButton")!).Split(' ')[^1]));
                }
                // Previous profiles share the sort order and use the library passed in here.
                Click(dashboard.Mode);
                if (Order() != "Personal Research Work") throw new Exception("Unopened items should sort by name: " + Order());
                var original = library.Items.ToArray();
                library.Save(original.Single(i => i.Name == "Work") with { LastOpened = DateTime.UtcNow });
                library.Save(original.Single(i => i.Name == "Research") with { LastOpened = DateTime.UtcNow.AddDays(-2) });
                Click(dashboard.All);
                if (Order() != "Work Research Personal") throw new Exception("Recently opened order: " + Order());
                Click(dashboard.SortTime);
                if (Order() != "Personal Research Work") throw new Exception("Least recent order: " + Order());
                library.Save(library.Items.Single(i => i.Name == "Personal") with { LastOpened = DateTime.UtcNow, Pinned = true });
                library.Save(library.Items.Single(i => i.Name == "Work") with { LastOpened = DateTime.UtcNow.AddDays(1) });
                Click(dashboard.SortTime);
                if (Order() != "Personal Work Research") throw new Exception("Pins should stay above recent items: " + Order());
                foreach (var item in original) library.Save(item);
                Click(dashboard.Mode);
                var shared = new Library(library.Root, shared: true);
                var metadata = Path.Combine(Directory.CreateDirectory(shared.Profile(Guid.Empty)).FullName, "extensions.json");
                File.WriteAllText(metadata, """
                    {"addons":[{"id":"vpn@proton.ch","active":true},{"id":"uBlock0@raymondhill.net","active":true}]}
                    """);
                Click(dashboard.All);
                Settle();
                if (dashboard.Hero.IsVisible || !dashboard.PrivacyButton.IsVisible) throw new Exception("Post-setup layout");
                if (output != null) Render(dashboard, output);
                var current = new Updater(folder, installed, handler: new UpdaterTest.Releases("v0.1.0", []));
                current.Check().Wait();
                var privacy = new Dialog(dashboard, "Privacy",
                    "Containers separate site data. Websites may still link you through a shared IP address, device details or account.", "Done");
                privacy.ContentRendered += (_, _) =>
                {
                    if (output != null) Render(privacy, output + ".privacy.png");
                    if (!privacy.UpdateSettings.IsVisible || privacy.AutoUpdate.IsChecked != true) throw new Exception("Update settings");
                    privacy.Resist.IsChecked = false;
                    privacy.AutoUpdate.IsChecked = false;
                    Click(privacy.Confirm);
                };
                privacy.ShowPrivacy(shared.Browser, dashboard.GuardStatus.Text, shared.HasUBlock(Guid.Empty), current);
                if (current.Automatic) throw new Exception("Automatic updates toggle");
                current.Automatic = true;
                if (shared.Browser.ResistFingerprinting || library.Browser.ResistFingerprinting ||
                    privacy.BlockerStatus.Text != "Enabled")
                    throw new Exception("Privacy toggle or extension status");
                library.Browser.ResistFingerprinting = true;
                if (!shared.Browser.ResistFingerprinting) throw new Exception("Global preference failed to update");
                Click(dashboard.OpenNow);
                if (cards.Items.Count != 0 || !dashboard.EmptyPanel.IsVisible) throw new Exception("Open filter");
                Click(dashboard.Temps);
                if (cards.Items.Count != 0) throw new Exception("Temporary filter");
                Click(dashboard.All);
                Click(dashboard.SortName);
                if (Order() != "Personal Research Work") throw new Exception("Name sort");
                Click(dashboard.SortName);
                Settle();
                Button OptionsForFirst() => Find<Button>(cards.ItemContainerGenerator.ContainerFromIndex(0), "OptionsButton")!;
                var options = OptionsForFirst();
                if (!System.Windows.Automation.AutomationProperties.GetName(options).EndsWith("Work")) throw new Exception("Reverse sort");
                Click(options);
                Settle();
                var menu = options.ContextMenu!;
                var pin = (MenuItem)menu.Items[1];
                menu.IsOpen = false;
                pin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Click(dashboard.SortName);
                Click(dashboard.Pinned);
                Settle();
                if (cards.Items.Count != 1 || !new Library(library.Root, shared: true).Items.Single(i => i.Name == "Work").Pinned)
                    throw new Exception("Pin persistence or filter");
                Click(dashboard.Mode);
                if (cards.Items.Count != 3 || dashboard.Heading.Text != "All profiles") throw new Exception("Profile mode");
                Click(dashboard.Mode);
                Settle();
                if (!System.Windows.Automation.AutomationProperties.GetName(OptionsForFirst()).EndsWith("Work")) throw new Exception("Pinned ordering");
                if (output != null) Render(dashboard, output + ".pinned.png");
                var setup = new Dialog(dashboard, "Proton VPN setup", "One sign-in and one VPN location cover all shared containers, including temporary ones.", "Open Firefox");
                setup.ContentRendered += (_, _) =>
                {
                    if (output != null) Render(setup, output + ".setup.png");
                    setup.Close();
                };
                setup.ShowSetup();
                var draft = Container.Create("Shopping", 2, 3);
                var editor = new Dialog(dashboard, "New container", "This container keeps site logins separate and shares your Proton VPN connection.", "Create container");
                Container? edited = null;
                editor.ContentRendered += (_, _) =>
                {
                    if (output != null) Render(editor, output + ".editor.png");
                    Click((Button)editor.ColorsRow.Children[1]);
                    Click((Button)editor.IconsRow.Children[4]);
                    editor.NameField.Text = "Edited";
                    ((Button)editor.FindName("Confirm")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
                editor.Edit(draft, item => { edited = item; return true; });
                if (edited is not { Name: "Edited", Color: 1, Symbol: 4 }) throw new Exception("Editor failed");
                var search = (TextBox)dashboard.FindName("Search");
                search.Text = "research";
                if (cards.Items.Count != 1) throw new Exception("Search did not filter.");
                search.Clear();
                dashboard.Width = 760;
                dashboard.Height = 510;
                Settle();
                if (dashboard.SortTime.Visibility != Visibility.Collapsed) throw new Exception("Narrow layout");
                if (dashboard.UpdateButton.IsVisible) throw new Exception("Update offered before a check");
                updater.Check().Wait();
                Click(dashboard.All);
                Settle();
                if (!dashboard.UpdateButton.IsVisible) throw new Exception("Update button");
                if (dashboard.Temps.TranslatePoint(new Point(0, dashboard.Temps.ActualHeight), dashboard).Y >
                    dashboard.UpdateButton.TranslatePoint(new Point(), dashboard).Y)
                    throw new Exception("Update button covers the views in a short window");
                if (output != null) Render(dashboard, output + ".small.png");
                if (dashboard.Hero.IsVisible) throw new Exception("Setup banner returned on resize");
                File.Delete(metadata);
                Click(dashboard.All);
                Settle();
                if (!dashboard.Hero.IsVisible || dashboard.Scope.ActualHeight < 25) throw new Exception("Narrow header failed to wrap");
                dashboard.Width = 990;
                dashboard.Height = 680;
                Settle();
                if (dashboard.SortTime.Visibility != Visibility.Visible || !dashboard.Brand.IsVisible) throw new Exception("Expanded layout");
                if (output != null) Render(dashboard, output + ".medium.png");
                Click(dashboard.UpdateButton);
                if (dashboard.IsVisible || !updater.Relaunch) throw new Exception("Restart to update");
                app.Shutdown();
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw failure;
        Console.WriteLine("PASS  Dashboard filters, sorting, pin persistence, profile switching, search, editor and responsive layout");
    }

    private static T? Find<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        if (root is T element && element.Name == name) return element;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find<T>(VisualTreeHelper.GetChild(root, i), name) is { } match) return match;
        return null;
    }

    private static void Render(Window window, string file)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96,96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }
}
