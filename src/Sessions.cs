using System.Diagnostics;

namespace HolyBrowser;

public class Sessions(Library store)
{
    private readonly Dictionary<Guid, Process> launches = [];
    private readonly Dictionary<Guid, DateTime> unlocked = [];
    private readonly HashSet<Guid> seen = [];
    public Guid? Preparing { get; private set; }
    public bool Busy(Guid id) => Preparing == id || launches.ContainsKey(id) || store.InUse(id);
    public bool NeedsCleanup => store.Items.Any(x => x.Temporary && x.LastOpened != null);
    public bool Starting(Guid id) => Preparing == id || (launches.ContainsKey(id) && !seen.Contains(id));

    public async Task Launch(Container item)
    {
        if (Preparing != null || Busy(item.Id)) throw new InvalidOperationException("A browser is already starting or open.");
        Preparing = item.Id;
        try
        {
            await Task.Run(store.Browser.EnsureRuntime);
            var start = store.Prepare(item);
            store.Save(item with { LastOpened = DateTime.UtcNow });
            launches[item.Id] = Process.Start(store.Browser.Command(start)) ??
                throw new IOException("Firefox could not start.");
            unlocked.Remove(item.Id);
        }
        finally { Preparing = null; }
    }

    public string? Poll(DateTime now)
    {
        string? warning = null;
        foreach (var item in store.Items.ToArray())
        {
            var id = item.Id;
            if (Preparing == id) continue;
            var locked = store.InUse(id);
            if (locked)
            {
                unlocked.Remove(id);
                seen.Add(id);
                continue;
            }
            if (launches.TryGetValue(id, out var process))
            {
                if (!process.HasExited) continue;
                launches.Remove(id);
                process.Dispose();
                if (!seen.Remove(id)) warning = $"Firefox exited before opening {item.Name}.";
            }
            if (!item.Temporary || item.LastOpened == null) continue;
            // Allow a Firefox restart or update to reacquire the lock before removing files.
            if (unlocked.TryAdd(id, now) || now - unlocked[id] < TimeSpan.FromSeconds(6)) continue;
            try
            {
                store.Delete(id);
                unlocked.Remove(id);
                seen.Remove(id);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warning = $"Cleanup pending for {item.Name}. Will retry after files are released.";
                unlocked[id] = now;
            }
        }
        return warning;
    }
}
