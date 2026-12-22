using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace HolyBrowser;

// Downloads new GitHub releases while the dashboard runs. A single-file app keeps reading its own
// executable, so the downloaded copy replaces the installed one after the dashboard exits.
internal sealed class Updater
{
    public const string Latest = "https://api.github.com/repos/vulnix0x4/holy-browser/releases/latest";
    private const string Asset = "HolyBrowser.exe";
    private readonly string target, staged, manual;
    private readonly HttpClient web;
    private Version? available;
    private int checking;

    public Version Current { get; }
    public string Status { get; private set; } = "Not checked yet.";
    public string? Ready => Automatic ? available?.ToString() : null;
    public bool Relaunch { get; set; }

    public Updater(string folder, string executable, Version? version = null, HttpMessageHandler? handler = null)
    {
        target = executable;
        staged = Path.Combine(folder, "Update", Asset);
        manual = Path.Combine(folder, "manual-updates");
        var current = version ?? typeof(Updater).Assembly.GetName().Version!;
        Current = new(current.Major, current.Minor, current.Build);
        web = new HttpClient(handler ?? new HttpClientHandler());
        web.DefaultRequestHeaders.UserAgent.ParseAdd("HolyBrowser");
    }

    public bool Automatic
    {
        get => !File.Exists(manual);
        set
        {
            if (value) File.Delete(manual);
            else File.WriteAllText(manual, "");
        }
    }

    public async Task Run()
    {
        while (true)
        {
            if (Automatic) await Check();
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    public async Task Check()
    {
        if (Interlocked.Exchange(ref checking, 1) == 1) return;
        try
        {
            Status = "Checking for updates…";
            using var json = JsonDocument.Parse(await web.GetStringAsync(Latest));
            var release = json.RootElement;
            var version = Version.Parse(release.GetProperty("tag_name").GetString()!.TrimStart('v'));
            if (version <= Current)
            {
                available = null;
                Status = "Up to date.";
                RemoveStaged();
                return;
            }
            var asset = release.GetProperty("assets").EnumerateArray().Single(x => x.GetProperty("name").GetString() == Asset);
            var digest = asset.GetProperty("digest").GetString();
            // Fail before downloading if this folder needs administrator access.
            using (new FileStream(target + ".new", FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
            if (!File.Exists(staged) || Digest(staged) != digest)
            {
                Status = $"Downloading version {version}…";
                var part = staged + ".part";
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                using (var download = await web.GetStreamAsync(asset.GetProperty("browser_download_url").GetString(), limit.Token))
                using (var file = File.Create(part))
                    await download.CopyToAsync(file, limit.Token);
                if (Digest(part) != digest)
                {
                    File.Delete(part);
                    throw new InvalidDataException("The download did not match its checksum.");
                }
                // A mislabeled release would otherwise install itself again after every restart.
                var info = FileVersionInfo.GetVersionInfo(part);
                if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != version)
                {
                    File.Delete(part);
                    throw new InvalidDataException("The download did not match its release version.");
                }
                File.Move(part, staged, true);
            }
            available = version;
            Status = $"Version {version} installs when you close the dashboard.";
        }
        catch (UnauthorizedAccessException)
        {
            Status = "Move HolyBrowser.exe to a folder you can edit to receive updates.";
        }
        catch (Exception e) { Status = "Update failed: " + e.Message; }
        finally { checking = 0; }
    }

    private static string Digest(string path)
    {
        using var file = File.OpenRead(path);
        return "sha256:" + Convert.ToHexStringLower(SHA256.HashData(file));
    }

    private void RemoveStaged()
    {
        var folder = Path.GetDirectoryName(staged)!;
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Retried on the next check.
    }

    // The new version performs the swap, so a release that cannot start never replaces a working one.
    public void Install()
    {
        if (Ready == null) return;
        var info = new ProcessStartInfo(staged) { UseShellExecute = false };
        info.ArgumentList.Add("--apply-update");
        info.ArgumentList.Add(target);
        if (Relaunch) info.ArgumentList.Add("--relaunch");
        Process.Start(info)?.Dispose();
    }

    public static bool Replace(string source, string target, TimeSpan patience)
    {
        var next = target + ".new";
        var timer = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                // Windows denies write access until every running copy has exited.
                using (File.Open(target, FileMode.Open, FileAccess.Write, FileShare.None)) { }
                File.Copy(source, next, true);
                File.Move(next, target, true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (timer.Elapsed < patience)
                {
                    Thread.Sleep(200);
                    continue;
                }
                try { File.Delete(next); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                return false;
            }
        }
    }
}
