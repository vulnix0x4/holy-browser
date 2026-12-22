global using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace HolyBrowser;

public partial class App : Application
{
    private Mutex? singleInstance;
    private EventWaitHandle? activate;
    private Mutex? running;

    public App() : this(true) { }

    internal App(bool startDashboard)
    {
        if (startDashboard) Startup += StartDashboard;
    }

    private void StartDashboard(object sender, StartupEventArgs e)
    {
        if (e.Args is ["--apply-update", var installed, ..])
        {
            ApplyUpdate(installed, e.Args.Contains("--relaunch"));
            return;
        }
        var key = @"Local\HolyBrowser-" + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        activate = new(false, EventResetMode.AutoReset, key + "-show");
        singleInstance = new(true, key, out var first);
        if (!first)
        {
            activate.Set();
            Shutdown();
            return;
        }

        // The installer and uninstaller look for this name.
        running = new(false, "HolyBrowserRunning");
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Holy Browser");
            var library = new Library(folder);
            // Source builds run from a loose DLL and update through Git.
            var updater = File.Exists(Path.Combine(AppContext.BaseDirectory, "HolyBrowser.dll")) ? null :
                new Updater(folder, Environment.ProcessPath!);
            var window = new MainWindow(library, updater);
            MainWindow = window;
            if (e.Args.Contains("--open-shared"))
                window.Loaded += async (_, _) => await window.OpenShared();
            window.Show();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (_, _) =>
            {
                if (!activate.WaitOne(0)) return;
                window.Show();
                if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                window.Activate();
            };
            timer.Start();
            if (updater == null) return;
            _ = Task.Run(updater.Run);
            Exit += (_, _) =>
            {
                try { updater.Install(); }
                catch (Exception error)
                {
                    if (updater.Relaunch) ShowError("The update could not start. " + error.Message);
                }
            };
        }
        catch (Exception error)
        {
            ShowError(error.Message);
            Shutdown(1);
        }
    }

    // Runs from the downloaded copy after the dashboard closes.
    private void ApplyUpdate(string installed, bool relaunch)
    {
        try
        {
            var replaced = Updater.Replace(Environment.ProcessPath!, installed, TimeSpan.FromSeconds(30));
            if (relaunch) System.Diagnostics.Process.Start(installed).Dispose();
            Shutdown(replaced ? 0 : 1);
        }
        catch (Exception error)
        {
            ShowError(error.Message);
            Shutdown(1);
        }
    }

    private static void ShowError(string message) =>
        MessageBox.Show(message, "Holy Browser", MessageBoxButton.OK, MessageBoxImage.Error);
}
