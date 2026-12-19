global using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace HolyBrowser;

public partial class App : Application
{
    private Mutex? singleInstance;
    private EventWaitHandle? activate;

    public App() : this(true) { }

    internal App(bool startDashboard)
    {
        if (startDashboard) Startup += StartDashboard;
    }

    private void StartDashboard(object sender, StartupEventArgs e)
    {
        var key = @"Local\HolyBrowser-" + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        activate = new(false, EventResetMode.AutoReset, key + "-show");
        singleInstance = new(true, key, out var first);
        if (!first)
        {
            activate.Set();
            Shutdown();
            return;
        }

        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Holy Browser");
            var window = new MainWindow(new Library(folder));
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
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "Holy Browser", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
