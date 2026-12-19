using System.Diagnostics;
using System.Text.Json;

namespace HolyBrowser;

internal sealed class SharedTabs(Library store)
{
    private readonly string profile = store.Profile(Guid.Empty);
    private record Status(string last, string error, string[] open, bool guarded = false);
    private Status? ReadStatus()
    {
        try
        {
            using var file = File.Open(Path.Combine(profile, "holy-status.json"), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<Status>(file);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public HashSet<Guid> Open { get; } = [];
    public Guid? Pending { get; private set; }
    public bool Installed => store.HasProton(Guid.Empty);
    public bool Running => store.InUse(Guid.Empty);
    public bool NeedsRestart => Running && ReadStatus()?.guarded != true;

    public void Poll()
    {
        if (Pending != null) return;
        var running = Running;
        var status = running ? ReadStatus() : null;
        if (running && (status?.open == null || !string.IsNullOrEmpty(status.error))) return;
        Open.Clear();
        foreach (var item in store.Items.ToArray())
        {
            if (status?.open.Contains(item.Id.ToString("N")) == true) Open.Add(item.Id);
            else if (item.Temporary && item.LastOpened != null) store.Delete(item.Id);
        }
    }

    public Task Setup() => Request(null, false);
    public Task Send(Container item, bool remove = false) => Request(item, remove);

    private async Task Request(Container? item, bool remove)
    {
        if (Pending != null || (item != null && !store.Items.Contains(item)))
            throw new InvalidOperationException("Wait for the current operation to finish.");
        Pending = item?.Id ?? Guid.Empty;
        var request = Path.Combine(profile, "holy-request.json");
        try
        {
            string? start = null;
            if (!Running)
            {
                await Task.Run(store.Browser.EnsureRuntime);
                start = store.PrepareShared();
                File.Delete(Path.Combine(profile, "holy-status.json"));
            }
            else if (NeedsRestart)
                throw new IOException("Close all shared Firefox windows, then reopen from Holy Browser to load the VPN guard.");
            var token = Guid.NewGuid().ToString("N");
            File.WriteAllText(request + ".tmp", JsonSerializer.Serialize(new {
                token, op = item == null ? "setup" : remove ? "remove" : "open", key = item?.Id.ToString("N"), name = item?.Name,
                color = item?.Color, symbol = item?.Symbol, temporary = item?.Temporary,
                expires = DateTimeOffset.UtcNow.AddSeconds(30).ToUnixTimeMilliseconds()
            }));
            File.Move(request + ".tmp", request, true);
            using var process = start == null ? null :
                Process.Start(store.Browser.Command(start, skipSetup: item != null && !remove && Installed));
            for (int i = 0; i < 150; ++i)
            {
                await Task.Delay(180);
                var status = ReadStatus();
                if (status?.last != token) continue;
                if (!status.guarded) throw new IOException("VPN guard unavailable. Close Firefox before browsing.");
                if (status.error != "") throw new IOException("Firefox: " + status.error);
                if (remove && item != null)
                {
                    store.Delete(item.Id);
                    Open.Remove(item.Id);
                    return;
                }
                if (item != null)
                {
                    if (status.open?.Contains(item.Id.ToString("N")) != true) throw new IOException("Firefox did not open the requested container.");
                    Open.Add(item.Id);
                    store.Save(item with { LastOpened = DateTime.UtcNow });
                }
                var handle = await Task.Run(() => BrowserWindow.Find(profile, store.Browser.Executable));
                BrowserWindow.Focus(handle);
                return;
            }
            throw new IOException("Firefox did not confirm the container. Close the shared browser and reopen it before browsing.");
        }
        finally
        {
            Pending = null;
            File.Delete(request);
        }
    }
}
