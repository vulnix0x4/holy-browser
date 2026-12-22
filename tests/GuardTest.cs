using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace HolyBrowser;

internal static class GuardTest
{
    // Observe only the disposable test window. A configured container should
    // open without an extra setup tab, even in compatibility mode.
    public static async Task ConfiguredLaunch(Library shared, SharedTabs tabs, Container item)
    {
        shared.Browser.ResistFingerprinting = false;
        shared.Browser.EnsureRuntime();
        var info = shared.Browser.Command(shared.PrepareShared(), skipSetup: true);
        var config = Path.Combine(Path.GetDirectoryName(info.FileName)!, "holy.cfg");
        File.AppendAllText(config, """

            Services.obs.addObserver(function ready(win) {
              Services.obs.removeObserver(ready, "browser-delayed-startup-finished");
              const path = win.PathUtils.join(Services.dirsvc.get("ProfD", Ci.nsIFile).path, "launch-test.json");
              // Dismiss the disposable profile's welcome overlay without accepting any terms.
              win.setTimeout(() => {
                if (win.document.getElementById("window-modal-dialog")?.classList.contains("spotlight"))
                  win.gDialogBox.dialog?.close();
              }, 1800);
              win.setTimeout(() => win.IOUtils.writeJSON(path, {
                tabs: win.gBrowser.tabs.length,
                container: !!Number(win.gBrowser.selectedTab.getAttribute("usercontextid")),
                resist: Services.prefs.getBoolPref("privacy.resistFingerprinting"),
                base: Services.prefs.getBoolPref("privacy.fingerprintingProtection")
              }), 3200);
            }, "browser-delayed-startup-finished");
            """);
        File.Delete(Path.Combine(shared.Profile(Guid.Empty), "holy-status.json"));
        using var process = Process.Start(info)!;
        for (int i = 0; i < 40 && (!tabs.Running || tabs.NeedsRestart); i++) await Task.Delay(100);
        await tabs.Send(item);
        var marker = Path.Combine(shared.Profile(Guid.Empty), "launch-test.json");
        for (int i = 0; i < 60 && !File.Exists(marker); i++) await Task.Delay(150);
        using var report = System.Text.Json.JsonDocument.Parse(File.ReadAllText(marker));
        var result = report.RootElement;
        if (result.GetProperty("tabs").GetInt32() != 1 || !result.GetProperty("container").GetBoolean() ||
            result.GetProperty("resist").GetBoolean() || !result.GetProperty("base").GetBoolean())
            throw new Exception("Unexpected configured session: " + result);
        Console.WriteLine("PASS  Single container tab and standard fingerprint protection after opting out");
        shared.Browser.ResistFingerprinting = true;
    }

    // A real WebExtension uses Firefox's async proxy.onRequest path. No account or external proxy.
    // WebSockets take a different path: Firefox hands the guard a copy of the route without the add-on ID.
    public static async Task ExtensionRoute(Library shared, bool socket = false)
    {
        using var proxy = new TcpListener(IPAddress.Loopback, 0);
        proxy.Start();
        using var target = new TcpListener(IPAddress.Loopback, 0);
        target.Start();
        var url = $"{(socket ? "wss" : "https")}://fixture.invalid:{((IPEndPoint)target.LocalEndpoint).Port}/search?q=fixture";
        // Keep reconnecting like a chat app, so attempts continue after the proxy stops.
        var open = socket ? $"win.setInterval(() => new win.WebSocket(\"{url}\"), 400);" : $$"""
            const tab = win.gBrowser.addTrustedTab("{{url}}", {userContextId: 1});
                win.gBrowser.selectedTab = tab;
            """;
        var start = shared.PrepareShared();
        var profile = Path.GetDirectoryName(start)!;
        var info = shared.Browser.Command(start);
        var runtime = Path.GetDirectoryName(info.FileName)!;
        var config = Path.Combine(runtime, "holy.cfg");
        var script = File.ReadAllText(config).Replace("const proton = \"vpn@proton.ch\"", "const proton = \"route@test.invalid\"");
        var extension = Directory.CreateDirectory(Path.Combine(profile, "fixture"));
        File.WriteAllText(Path.Combine(extension.FullName, "manifest.json"), """
            {"manifest_version":2,"name":"Local route fixture","version":"1.0",
             "browser_specific_settings":{"gecko":{"id":"route@test.invalid"}},
             "permissions":["proxy","<all_urls>"],"background":{"scripts":["route.js"]}}
            """);
        File.WriteAllText(Path.Combine(extension.FullName, "route.js"), $$$"""
            browser.proxy.onRequest.addListener(async () => {
              return [{type: "https", host: "127.0.0.1", port: {{{((IPEndPoint)proxy.LocalEndpoint).Port}}}},
                      {type:"direct"}];
            }, {urls: ["*://fixture.invalid/*"]});
            """);
        File.WriteAllText(config, script + $$$"""

            lockPref("network.dns.localDomains", "fixture.invalid");
            Services.obs.addObserver(async function ready(win) {
              Services.obs.removeObserver(ready, "browser-delayed-startup-finished");
              const folder = Services.dirsvc.get("ProfD", Ci.nsIFile);
              const {AddonManager} = ChromeUtils.importESModule("resource://gre/modules/AddonManager.sys.mjs");
              folder.append("fixture");
              await AddonManager.installTemporaryAddon(folder);
              win.setTimeout(() => {
                {{{open}}}
              }, 1100);
            }, "browser-delayed-startup-finished");
            """);
        using var process = Process.Start(info)!;
        for (int i = 0; i < 50 && !proxy.Pending() && !target.Pending(); i++) await Task.Delay(200);
        if (!proxy.Pending() || target.Pending())
            throw new Exception($"Expected {(socket ? "a WebSocket" : "HTTPS in a container")} via the extension");
        using var connection = await proxy.AcceptTcpClientAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var bytes = new byte[1];
        if (await connection.GetStream().ReadAsync(bytes, timeout.Token) != 1 || bytes[0] != 22)
            throw new Exception("Expected TLS on the extension route");
        connection.Close();
        proxy.Stop();
        await Task.Delay(1500);
        if (target.Pending()) throw new Exception("Firefox retried the extension request directly");
        Console.WriteLine($"PASS  Firefox accepted the extension route{(socket ? " for WebSockets" : "")} and blocked its direct fallback");
    }

    // Exercise a real top-level navigation without sending any test request to the internet.
    public static async Task Run(Library shared)
    {
        using var target = new TcpListener(IPAddress.Loopback, 0);
        target.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)target.LocalEndpoint).Port}/search?q=fixture";
        var start = shared.PrepareShared();
        var info = shared.Browser.Command(start);
        info.ArgumentList[^1] = url;
        var marker = Path.Combine(Path.GetDirectoryName(start)!, "guard-test.json");
        var config = Path.Combine(Path.GetDirectoryName(info.FileName)!, "holy.cfg");
        // Observe the cancellation in the disposable test installation only.
        File.AppendAllText(config, $$$"""

            Services.obs.addObserver(subject => {
              const ch = subject.QueryInterface(Ci.nsIHttpChannel);
              if (ch.URI.spec !== "{{{url}}}") return;
              const win = Services.wm.getMostRecentWindow("navigator:browser");
              const path = win.PathUtils.join(Services.dirsvc.get("ProfD", Ci.nsIFile).path, "guard-test.json");
              const managed = Services.policies.getExtensionPolicy("vpn@proton.ch");
              const browser = ch.loadInfo.browsingContext?.top?.embedderElement;
              const prefs = Services.prefs;
              const expected = {
                "browser.startup.windowsLaunchOnLogin.defaultEnabled":false,
                "privacy.resistFingerprinting":true, "privacy.fingerprintingProtection":true,
                "privacy.trackingprotection.enabled":true, "privacy.trackingprotection.fingerprinting.enabled":true,
                "privacy.globalprivacycontrol.enabled":true, "privacy.query_stripping.enabled":true,
                "browser.formfill.enable":false, "browser.urlbar.suggest.history":false,
                "browser.urlbar.suggest.openpage":false, "browser.urlbar.suggest.topsites":false,
                "browser.urlbar.autoFill":false, "signon.autofillForms":false
              };
              const report = {
                mismatches: Object.keys(expected).filter(k => !prefs.prefIsLocked(k) || prefs.getBoolPref(k) !== expected[k]),
                cancelled: !Components.isSuccessCode(ch.status),
                auto: managed?.["bex-config"]?.["auto-connect"]?.config?.value === true
              };
              win.setTimeout(() => {
                report.page = browser?.documentURI?.spec?.split("&")[0];
                try {
                  report.warning = !!win.gBrowser.getNotificationBox(browser).getNotificationWithValue("holy-vpn");
                } catch (e) { report.error = String(e); }
                win.IOUtils.writeJSON(path, report);
              }, 2000);
            }, "http-on-stop-request");
            """);
        using var process = Process.Start(info)!;
        for (int i = 0; i < 80 && !File.Exists(marker) && !target.Pending(); i++) await Task.Delay(200);
        await Task.Delay(300);
        if (target.Pending()) throw new Exception("Direct navigation reached the HTTP listener");
        if (!File.Exists(marker) || !File.ReadAllText(marker).Contains("\"cancelled\":true"))
            throw new Exception("No confirmation of browser request cancellation");
        Console.WriteLine("PASS  Firefox cancelled a direct search and made zero connections to the destination");
        if (!File.ReadAllText(marker).Contains("\"auto\":true"))
            throw new Exception("Firefox did not load the managed Auto connect setting");
        Console.WriteLine("PASS  Firefox applied the Proton Auto connect policy");
        if (!File.ReadAllText(marker).Contains("\"mismatches\":[]"))
            throw new Exception("Firefox privacy preferences did not apply: " + File.ReadAllText(marker));
        Console.WriteLine("PASS  Firefox applied fingerprinting, tracking, GPC and autofill protections");
        if (!File.ReadAllText(marker).Contains("\"warning\":true"))
            throw new Exception("Missing VPN explanation: " + File.ReadAllText(marker));
        Console.WriteLine("PASS  Firefox displays the VPN warning on a blocked document");
    }

    public static async Task ProxyFixture(Library shared)
    {
        // Test only the route decision. The local proxy accepts a TLS handshake and
        // closes it without forwarding anything or using the real VPN account.
        using var proxy = new TcpListener(IPAddress.Loopback, 0);
        proxy.Start();
        using var target = new TcpListener(IPAddress.Loopback, 0);
        target.Start();
        var url = $"http://fixture.invalid:{((IPEndPoint)target.LocalEndpoint).Port}/search?q=fixture";
        var info = shared.Browser.Command(shared.PrepareShared());
        info.ArgumentList[^1] = url;
        var config = Path.Combine(Path.GetDirectoryName(info.FileName)!, "holy.cfg");
        var script = File.ReadAllText(config).Replace("const proton = \"vpn@proton.ch\"", "const proton = \"fixture@test.invalid\"");
        File.WriteAllText(config, script + $$$"""

            lockPref("network.dns.localDomains", "fixture.invalid");
            (() => {
              const service = Cc["@mozilla.org/network/protocol-proxy-service;1"].getService(Ci.nsIProtocolProxyService);
              service.registerChannelFilter({
                applyFilter(ch, current, result) {
                  if (ch.URI.spec === "{{{url}}}") {
                    current = service.newProxyInfo("https", "127.0.0.1", {{{((IPEndPoint)proxy.LocalEndpoint).Port}}}, "", "", 0, 1, null);
                    current.sourceId = "fixture@test.invalid";
                  }
                  result.onProxyFilterResult(current);
                }
              }, 1000);
            })();
            """);
        using var process = Process.Start(info)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using (var connection = await proxy.AcceptTcpClientAsync(timeout.Token))
        {
            var data = new byte[1];
            if (await connection.GetStream().ReadAsync(data, timeout.Token) != 1 || data[0] != 22)
                throw new Exception("Expected TLS to the proxy");
        }
        await Task.Delay(1300);
        if (target.Pending()) throw new Exception("Direct fallback after proxy failure");
        Console.WriteLine("PASS  HTTPS proxy route selected and direct fallback blocked after proxy failure");
    }
}
