using System.Text.Json;

namespace HolyBrowser;

public sealed record Container(Guid Id, string Name, int Color, int Symbol, bool Temporary, DateTime? LastOpened = null, bool Pinned = false)
{
    public static readonly string[] Colors = ["#AC94FF", "#65B9FF", "#58DABA", "#FEAB78", "#F688B9", "#EACE69"];
    public static readonly string[] Symbols = ["Person", "Work", "Explore", "Shopping", "Code", "Star", "Music", "Home"];

    public static Container Create(string name, int color, int symbol, bool temporary = false) =>
        new(Guid.NewGuid(), name.Trim(), color, symbol, temporary);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => Id != Guid.Empty && !string.IsNullOrWhiteSpace(Name) && Name.Length <= 48 &&
        Color >= 0 && Color < Colors.Length && Symbol >= 0 && Symbol < Symbols.Length;
}

public sealed class Library
{
    private readonly string containers;
    private readonly Dictionary<Guid, (DateTime Changed, long Length, HashSet<string> Active)> extensionCache = [];
    public readonly List<Container> Items = [];
    public readonly List<string> Warnings = [];
    public Firefox Browser { get; }
    public string Root { get; }

    public Library(string folder, bool shared = false)
    {
        var appRoot = Path.GetFullPath(folder);
        var sharedRoot = Path.Combine(appRoot, "Shared");
        var root = shared ? sharedRoot : appRoot;
        Root = root;
        containers = Path.Combine(root, "Containers");
        // Keep the existing shared-container choice as the global preference.
        Browser = new Firefox(Path.Combine(root, "Firefox"), sharedRoot);
        Directory.CreateDirectory(containers);
        CheckDirectory(containers);
        foreach (var directory in Directory.EnumerateDirectories(containers))
        {
            if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out var id)) continue;
            try
            {
                CheckDirectory(directory);
                var item = JsonSerializer.Deserialize<Container>(File.ReadAllText(Metadata(id)));
                if (item is not { Valid: true } || item.Id != id) throw new InvalidDataException("Invalid container metadata.");
                Items.Add(item);
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
            {
                Warnings.Add($"Could not load {id:N}. Its files were left in place.");
            }
        }

        var initialized = Path.Combine(root, "initialized");
        if (!File.Exists(initialized))
        {
            if (Items.Count == 0 && Warnings.Count == 0)
            {
                Save(Container.Create("Personal", 0, 0));
                Save(Container.Create("Work", 1, 1));
                Save(Container.Create("Research", 2, 2));
            }
            File.WriteAllText(initialized, "");
        }
    }

    private string Folder(Guid id) => Path.Combine(containers, id.ToString("N"));
    private string Metadata(Guid id) => Path.Combine(Folder(id), "container.json");
    public string Profile(Guid id) => id == Guid.Empty ? Path.Combine(Root, "SharedProfile") : Path.Combine(Folder(id), "profile");

    private static void CheckDirectory(string directory)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("A container directory is a link. No changes were made.");
    }

    public void Save(Container item)
    {
        if (!item.Valid) throw new ArgumentException("Choose a name of 1 to 48 characters.");
        if (Items.Any(x => x.Id != item.Id && x.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A container already has that name.");
        var index = Items.FindIndex(x => x.Id == item.Id);
        if (index >= 0 && Items[index].Temporary != item.Temporary)
            throw new ArgumentException("A container’s lifetime cannot be changed.");
        Directory.CreateDirectory(Folder(item.Id));
        CheckDirectory(Folder(item.Id));
        var file = Metadata(item.Id);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(item));
        File.Move(file + ".tmp", file, true);
        if (index < 0) Items.Add(item);
        else Items[index] = item;
    }

    public bool InUse(Guid id)
    {
        var file = Path.Combine(Profile(id), "parent.lock");
        try
        {
            if (!File.Exists(file) && !Directory.Exists(Profile(id))) return false;
            using var handle = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    public void Delete(Guid id)
    {
        if (!Items.Any(x => x.Id == id)) throw new InvalidOperationException("Unknown container.");
        CheckDirectory(Folder(id));
        if (InUse(id)) throw new IOException("Close all Firefox windows for this container first.");
        var profile = Profile(id);
        if (Directory.Exists(profile))
        {
            CheckDirectory(profile);
            Directory.Delete(profile, true);
        }
        Directory.Delete(Folder(id), true);
        extensionCache.Remove(id);
        Items.RemoveAll(x => x.Id == id);
    }

    public string Prepare(Container item)
    {
        if (!Items.Contains(item)) throw new InvalidOperationException("This container has changed. Please try again.");
        CheckDirectory(Folder(item.Id));
        return PrepareProfile(item);
    }

    internal string PrepareShared() => PrepareProfile(new(Guid.Empty, "Holy Browser", 0, 0, false));

    private string PrepareProfile(Container item)
    {
        if (InUse(item.Id)) throw new IOException("This profile is already open.");
        var profile = Profile(item.Id);
        Directory.CreateDirectory(profile);
        CheckDirectory(profile);
        var start = Path.Combine(profile, "start.html");
        var background = new FileInfo(Path.Combine(profile, "orbit.png"));
        using (var image = Artwork.OpenOrbit())
        {
            if (!background.Exists || background.Length != image.Length)
            {
                using var file = background.Create();
                image.CopyTo(file);
            }
        }
        using var template = typeof(Library).Assembly.GetManifestResourceStream("HolyBrowser.Start.html")!;
        using var reader = new StreamReader(template);
        var html = reader.ReadToEnd()
            .Replace("{{accent}}", Container.Colors[item.Color])
            .Replace("{{lifetime}}", item.Id == Guid.Empty ? "Shared extension" : item.Temporary ? "Temporary profile" : "Separate profile")
            .Replace("{{scope}}", item.Id == Guid.Empty ? "One Proton sign-in covers all containers. Check the container name in the address bar before signing in to a site." : "This separate profile has its own extension login.")
            .Replace("{{next}}", item.Id == Guid.Empty ? "Open a container from the dashboard" : "Browse in this profile")
            .Replace("{{name}}", System.Net.WebUtility.HtmlEncode(item.Name));
        File.WriteAllText(start, html);
        var preferences = Path.Combine(profile, "user.js");
        if (!File.Exists(preferences))
            File.WriteAllText(preferences, """
                user_pref("browser.shell.checkDefaultBrowser", false);
                user_pref("browser.aboutwelcome.enabled", false);
                user_pref("browser.startup.page", 0);
                user_pref("browser.startup.windowsLaunchOnLogin.defaultEnabled", false);
                user_pref("privacy.userContext.enabled", true);
                user_pref("privacy.userContext.ui.enabled", true);
                user_pref("browser.contentblocking.category", "strict");
                user_pref("privacy.fingerprintingProtection", true);
                user_pref("privacy.trackingprotection.enabled", true);
                user_pref("network.trr.mode", 3);
                """);
        return start;
    }

    public bool HasProton(Guid id) => HasExtension(id, Firefox.ProtonId);
    public bool HasUBlock(Guid id) => HasExtension(id, Firefox.UBlockId);

    private bool HasExtension(Guid id, string addonId)
    {
        var path = Path.Combine(Profile(id), "extensions.json");
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                extensionCache.Remove(id);
                return false;
            }
            if (extensionCache.TryGetValue(id, out var cached) && cached.Changed == file.LastWriteTimeUtc && cached.Length == file.Length)
                return cached.Active.Contains(addonId);
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            var active = new HashSet<string>();
            foreach (var addon in json.RootElement.GetProperty("addons").EnumerateArray())
            {
                if (addon.TryGetProperty("id", out var extension) && extension.GetString() is string name &&
                    addon.TryGetProperty("active", out var enabled) && enabled.ValueKind == JsonValueKind.True)
                    active.Add(name);
            }
            extensionCache[id] = (file.LastWriteTimeUtc, file.Length, active);
            return active.Contains(addonId);
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
