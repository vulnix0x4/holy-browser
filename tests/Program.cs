global using System.IO;
using HolyBrowser;
using System.Diagnostics;

var root = Path.Combine(Path.GetTempPath(), "Holy Browser Test " + Guid.NewGuid().ToString("N"));
try
{
    var store = new Library(root);
    var policyFolder = Path.Combine(root, "policy");
    Firefox.WritePolicy(policyFolder);
    using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(policyFolder, "distribution", "policies.json"))))
    {
        var config = doc.RootElement.GetProperty("policies").GetProperty("3rdparty").GetProperty("Extensions")
            .GetProperty(Firefox.ProtonId).GetProperty("bex-config");
        var auto = config.GetProperty("auto-connect");
        Assert(!auto.GetProperty("controllable").GetBoolean() && auto.GetProperty("config").GetProperty("value").GetBoolean(),
            "Proton managed Auto connect requested");
        Assert(!config.GetProperty("split-tunneling").GetProperty("config").GetProperty("enabled").GetBoolean(),
            "Split tunneling disabled");
        var ublock = doc.RootElement.GetProperty("policies").GetProperty("ExtensionSettings").GetProperty(Firefox.UBlockId);
        Assert(ublock.GetProperty("installation_mode").GetString() == "normal_installed" &&
            ublock.GetProperty("install_url").GetString() == "https://addons.mozilla.org/firefox/downloads/latest/ublock-origin/latest.xpi",
            "uBlock Origin comes from Mozilla and can be disabled");
    }
    await UpdaterTest.Run(root);
    DashboardTest.Run(store, args.FirstOrDefault(x => x.EndsWith(".png")));
    var a = store.Items[0];
    var b = store.Items[1];
    var start = store.Prepare(a);
    var p = store.Profile(a.Id);
    Assert(File.Exists(Path.Combine(p, "orbit.png")) && File.ReadAllText(start).Contains("Browse in this profile"),
        "Local start page includes artwork and profile-specific guidance");
    Assert(p != store.Profile(b.Id) && File.Exists(start), "Isolated folders");
    Assert(File.ReadAllLines(Path.Combine(p, "user.js")).Contains(
        """user_pref("browser.startup.windowsLaunchOnLogin.defaultEnabled", false);"""),
        "New profiles opt out of automatic launch at Windows sign-in");
    var updated = a with { Name = "My <test> / ../" };
    store.Save(updated);
    Assert(store.Prepare(updated) == start && File.ReadAllText(start).Contains("&lt;test&gt;"), "Rename preserves profile and escapes HTML");
    Assert(new Library(root).Items.Contains(updated), "Persistence");
    var dup = b with { Name = updated.Name };
    Reject<ArgumentException>(() => store.Save(dup), "Duplicate name");
    Reject<ArgumentException>(() => store.Save(updated with { Temporary = true }), "Changing lifetime");
    var cmd = store.Browser.Command(start);
    Assert(store.Browser.Command(start, skipSetup: true).ArgumentList.Last() == "about:blank#holy-container-start",
        "Configured containers skip the setup page");
    Assert(cmd.ArgumentList.Contains(p) && cmd.ArgumentList.Contains("-no-remote") && cmd.ArgumentList.Last().StartsWith("file:"), "Firefox arguments");
    using (File.Open(Path.Combine(p, "parent.lock"), FileMode.Create, FileAccess.Write, FileShare.None))
    {
        Assert(store.InUse(a.Id), "Locked profile");
        Reject<IOException>(() => store.Delete(a.Id), "Active deletion");
    }
    Assert(!store.InUse(a.Id), "Closed profile");
    var ext = Path.Combine(p, "extensions.json");
    File.WriteAllText(ext, """{"addons":[{"id":"vpn@proton.ch","active":false}]}""");
    Assert(!store.HasProton(a.Id), "Disabled add-on");
    File.WriteAllText(ext, """{"addons":[{"id":"vpn@proton.ch","active":true}]}""");
    Assert(store.HasProton(a.Id), "Enabled add-on");
    File.WriteAllText(ext, "{");
    Assert(!store.HasProton(a.Id), "Unreadable add-on state is never reported as enabled");
    File.Delete(ext);
    var orphan = Container.Create("Interrupted session", 1, 0, true) with { LastOpened = DateTime.UtcNow };
    store.Save(orphan);
    store.Prepare(orphan);
    store = new Library(root);
    var resumed = new Sessions(store);
    var now = DateTime.UtcNow;
    resumed.Poll(now);
    using (File.Open(Path.Combine(store.Profile(orphan.Id), "parent.lock"), FileMode.Create, FileAccess.Write, FileShare.None))
        resumed.Poll(now.AddSeconds(8));
    resumed.Poll(now.AddSeconds(9));
    Assert(Directory.Exists(store.Profile(orphan.Id)), "Restarting Firefox resets the cleanup grace period");
    resumed.Poll(now.AddSeconds(16));
    Assert(!resumed.NeedsCleanup && !Directory.Exists(store.Profile(orphan.Id)) && Directory.Exists(p), "Cleanup recovery after dashboard restart");
    if (args.Contains("--firefox"))
    {
        var shared = new Library(root, shared: true);
        var tabs = new SharedTabs(shared);
        var profile = shared.Profile(Guid.Empty);
        var one = shared.Items[0];
        var two = shared.Items[1];
        var temp = Container.Create("Temporary", 4, 3, true);
        shared.Save(temp);
        shared.PrepareShared();
        File.AppendAllText(Path.Combine(profile, "user.js"), "\nuser_pref(\"browser.tabs.warnOnClose\", false);\n");
        void CloseTest()
        {
            foreach (var window in Process.GetProcessesByName("firefox"))
            {
                using (window)
                {
                    if (window.MainWindowHandle != 0 && window.MainModule?.FileName == shared.Browser.Executable)
                    {
                        window.CloseMainWindow();
                        window.WaitForExit(6000);
                    }
                }
            }
            Thread.Sleep(800);
        }
        try
        {
            await tabs.Setup();
            Assert(tabs.Running && !tabs.NeedsRestart && tabs.Open.Count == 0, "Shared browser loads VPN guard at startup");
            await tabs.Send(one);
            Assert(tabs.Open.Contains(one.Id), "First named container tab opened");
            await tabs.Send(two);
            await tabs.Send(temp);
            tabs.Poll();
            Assert(tabs.Open.Count == 3, "Three containers in one Firefox profile");
            for (var n = 0; n < 80 && (!tabs.Installed || !shared.HasUBlock(Guid.Empty)); n++) await Task.Delay(300);
            Assert(tabs.Installed, "Shared Proton extension enabled");
            Assert(shared.HasUBlock(Guid.Empty), "Shared uBlock Origin extension enabled");
            var saved = shared.Items.Single(x => x.Id == one.Id);
            var links = Path.Combine(profile, "holy-links.json");
            int Identity() => System.Text.Json.JsonDocument.Parse(File.ReadAllText(links)).RootElement.GetProperty(one.Id.ToString("N")).GetProperty("id").GetInt32();
            var id = Identity();
            using (var map = System.Text.Json.JsonDocument.Parse(File.ReadAllText(links)))
            {
                var bindings = map.RootElement.EnumerateObject().ToArray();
                Assert(bindings.Select(x => x.Value.GetProperty("id").GetInt32()).Distinct().Count() == 3,
                    "Distinct native Firefox container identities");
            }
            try { await tabs.Send(saved, true); throw new Exception("Removed an open tab"); }
            catch (IOException e) when (e.Message.Contains("Close the container")) { Assert(true, "Refused deletion of an active tab"); }
            await tabs.Send(saved);
            Assert(Identity() == id, "Switch retains the container");
            CloseTest();
            tabs.Poll();
            Assert(!tabs.Running && shared.Items.All(x => !x.Temporary), "Temporary card cleanup");
            await GuardTest.ConfiguredLaunch(shared, tabs, shared.Items.Single(x => x.Id == one.Id));
            CloseTest();
            var renamed = shared.Items.Single(x => x.Id == one.Id) with { Name = "Renamed" };
            shared.Save(renamed);
            await tabs.Send(renamed);
            Assert(tabs.Installed && Identity() == id, "Persistent extension and container after restart and rename");
            await tabs.Send(shared.Items.Single(x => x.Id == two.Id), true);
            Assert(!File.ReadAllText(links).Contains(two.Id.ToString("N")) && !File.ReadAllText(links).Contains(temp.Id.ToString("N")), "Remove and temporary cleanup");
            CloseTest();
            await GuardTest.Run(shared);
            CloseTest();
            await GuardTest.ProxyFixture(shared);
            CloseTest();
            shared.Browser.EnsureRuntime();
            await GuardTest.ExtensionRoute(shared);
            CloseTest();
            shared.Browser.EnsureRuntime();
            await GuardTest.ExtensionRoute(shared, socket: true);
        }
        finally { CloseTest(); }
    }
    foreach (var item in store.Items.ToArray()) store.Delete(item.Id);
    Assert(new Library(root).Items.Count == 0, "Deleting all containers is permanent");
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
}

static void Assert(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS  {name}");
}

static void Reject<T>(Action action, string name) where T : Exception
{
    try { action(); } catch (T) { Assert(true, name); return; }
    throw new Exception("Expected rejection for " + name);
}
