using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using HolyBrowser;

internal static class UpdaterTest
{
    // Stands in for GitHub so that no test depends on a published release.
    internal sealed class Releases(string tag, byte[] file, string? digest = null) : HttpMessageHandler
    {
        public int Downloads;
        public bool Offline;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (Offline) throw new HttpRequestException("offline");
            HttpContent content;
            if (request.RequestUri!.AbsoluteUri == Updater.Latest)
                content = new StringContent(JsonSerializer.Serialize(new {
                    tag_name = tag,
                    assets = new[] {
                        new { name = "SHA256SUMS.txt", digest = "sha256:0", browser_download_url = "https://example.invalid/sums" },
                        new { name = "HolyBrowser.exe", digest = digest ?? "sha256:" + Convert.ToHexStringLower(SHA256.HashData(file)),
                            browser_download_url = "https://example.invalid/app" }
                    }
                }));
            else
            {
                Downloads++;
                content = new ByteArrayContent(file);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    // A real Windows executable, because the updater reads its version resource.
    internal static readonly string App = Path.Combine(AppContext.BaseDirectory, "HolyBrowser.exe");
    internal static string Tag => "v" + string.Join('.', FileVersionInfo.GetVersionInfo(App).FileVersion!.Split('.').Take(3));

    public static async Task Run(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "updater")).FullName;
        var target = Path.Combine(folder, "Installed.exe");
        var staged = Path.Combine(folder, "Update", "HolyBrowser.exe");
        File.WriteAllText(target, "previous");
        var old = new Version(0, 9, 0);
        var app = File.ReadAllBytes(App);

        var github = new Releases(Tag, app);
        var updater = new Updater(folder, target, old, github);
        await updater.Check();
        Assert("v" + updater.Ready == Tag && File.ReadAllBytes(staged).SequenceEqual(app), "New release downloaded and verified: " + updater.Status);
        Assert(File.ReadAllText(target) == "previous" && !File.Exists(target + ".new"), "Running version left in place");
        await updater.Check();
        await new Updater(folder, target, old, github).Check();
        Assert(github.Downloads == 1, "Verified download reused");
        github.Offline = true;
        await updater.Check();
        Assert(updater.Ready != null && updater.Status.Contains("offline"), "Failed check keeps a verified download");
        updater.Automatic = false;
        Assert(updater.Ready == null && !new Updater(folder, target, old, github).Automatic, "Turning off updates persists and cancels the install");
        updater.Automatic = true;
        Assert(updater.Ready != null, "Updates turned back on");

        using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert(!Updater.Replace(staged, target, TimeSpan.Zero) && !File.Exists(target + ".new"), "Version in use is not replaced");
        Assert(File.ReadAllText(target) == "previous", "Version in use is intact");
        Assert(Updater.Replace(staged, target, TimeSpan.Zero) && File.ReadAllBytes(target).SequenceEqual(app) &&
            !File.Exists(target + ".new"), "Closed version replaced");

        var latest = new Updater(folder, target, Version.Parse(Tag[1..]), new Releases(Tag, app));
        await latest.Check();
        Assert(latest.Ready == null && !File.Exists(staged), "Current version needs no update and clears the download");

        async Task Refuse(Releases release, string name)
        {
            var check = new Updater(folder, target, old, release);
            await check.Check();
            Assert(check.Ready == null && !File.Exists(staged) && !File.Exists(staged + ".part") &&
                check.Status.StartsWith("Update failed"), name);
        }
        await Refuse(new(Tag, app, "sha256:" + new string('0', 64)), "Checksum mismatch refused");
        await Refuse(new("v99.0.0", app), "Release version mismatch refused");
        await Refuse(new("nightly", app), "Unrecognized release tag refused");
    }

    private static void Assert(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS  {name}");
    }
}
