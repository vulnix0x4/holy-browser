using System.Diagnostics;
using System.Text.Json;

namespace HolyBrowser;

public sealed class Firefox(string runtime, string settingsFolder)
{
    public const string ProtonId = "vpn@proton.ch";
    public const string UBlockId = "uBlock0@raymondhill.net";
    private readonly string standardProtection = Path.Combine(settingsFolder, "standard-fingerprinting");
    public bool ResistFingerprinting
    {
        get => !File.Exists(standardProtection);
        set
        {
            if (value)
            {
                if (File.Exists(standardProtection)) File.Delete(standardProtection);
                return;
            }
            Directory.CreateDirectory(settingsFolder);
            File.WriteAllText(standardProtection, "");
        }
    }
    public string Executable => Path.Combine(runtime, "firefox.exe");
    public bool Ready => File.Exists(Executable);
    public static string? Installed => new[] { Environment.SpecialFolder.ProgramFiles,
        Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData }
        .Select(folder => Path.Combine(Environment.GetFolderPath(folder), "Mozilla Firefox", "firefox.exe"))
        .FirstOrDefault(File.Exists);

    public string? Version => (Ready ? Executable : Installed) is string file
        ? FileVersionInfo.GetVersionInfo(file).ProductVersion : null;

    // The policy applies only to this private installation. The system browser stays untouched.
    public void EnsureRuntime()
    {
        if (!Ready)
        {
            var source = Path.GetDirectoryName(Installed ??
                throw new FileNotFoundException("Install Firefox for Windows from firefox.com, then try opening the container again."))!;
            if (File.Exists(Path.Combine(source, "distribution", "policies.json")))
                throw new IOException("This Firefox installation already has a policy file. Use a standard installation of Firefox.");
            var staging = runtime + ".new-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(staging);
            try
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false,
                    AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (var file in Directory.EnumerateFiles(source, "*", options))
                {
                    var relative = Path.GetRelativePath(source, file);
                    if (relative.StartsWith(@"uninstall\", StringComparison.OrdinalIgnoreCase) ||
                        relative is "install.log" or "installation_telemetry.json" or "update_telemetry.json") continue;
                    var target = Path.Combine(staging, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }
                WritePolicy(staging);
                Directory.Move(staging, runtime);
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }
        else WritePolicy(runtime);
        InstallGuard();
    }

    private void InstallGuard()
    {
        // AutoConfig is local to this dedicated installation. Never change system Firefox.
        var assembly = typeof(Firefox).Assembly;
        string Resource(string file)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream("HolyBrowser." + file)!);
            return reader.ReadToEnd();
        }
        // Firefox's generic Preferences policy excludes some privacy settings.
        // Use the dedicated installation's AutoConfig for those preferences.
        var script = Resource("VpnGuard.cfg") + "\n" + Resource("ContainerTabs.cfg") + "\n" + $$"""
            lockPref("browser.startup.windowsLaunchOnLogin.defaultEnabled", false);
            lockPref("privacy.resistFingerprinting", {{(ResistFingerprinting ? "true" : "false")}});
            lockPref("privacy.fingerprintingProtection", true);
            lockPref("privacy.trackingprotection.enabled", true);
            lockPref("privacy.trackingprotection.fingerprinting.enabled", true);
            lockPref("privacy.query_stripping.enabled", true);
            """;
        var defaults = Directory.CreateDirectory(Path.Combine(runtime, "defaults", "pref"));
        WriteIfChanged(Path.Combine(runtime, "holy.cfg"), script);
        WriteIfChanged(Path.Combine(defaults.FullName, "holy.js"),
            "pref(\"general.config.filename\", \"holy.cfg\");\npref(\"general.config.obscure_value\", 0);\npref(\"general.config.sandbox_enabled\", false);\n");
    }

    internal static void WritePolicy(string folder)
    {
        var policies = new Dictionary<string, object> {
            ["DontCheckDefaultBrowser"] = true, ["OverrideFirstRunPage"] = "",
            ["OverridePostUpdatePage"] = "", ["DisableProfileImport"] = true,
            ["DisableTelemetry"] = true, ["DisableFirefoxStudies"] = true,
            ["UserMessaging"] = new {
                ExtensionRecommendations = false, FeatureRecommendations = false,
                SkipOnboarding = true, Locked = true
            }
        };

        // Applied at startup to existing profiles as well as new ones. Do not
        // delete saved history or passwords to prevent cross-container suggestions.
        var preferences = new Dictionary<string, bool> {
            ["privacy.globalprivacycontrol.enabled"] = true,
            ["browser.formfill.enable"] = false,
            ["browser.urlbar.suggest.history"] = false,
            ["browser.urlbar.suggest.openpage"] = false,
            ["browser.urlbar.suggest.topsites"] = false,
            ["browser.urlbar.autoFill"] = false,
            ["signon.autofillForms"] = false
        };
        policies["Preferences"] = preferences.ToDictionary(p => p.Key, p => new { Value = p.Value, Status = "locked" });
        policies["ExtensionSettings"] = new Dictionary<string, object>
        {
            [ProtonId] = new {
                installation_mode = "normal_installed",
                install_url = $"https://addons.mozilla.org/firefox/downloads/latest/{ProtonId}/latest.xpi",
                default_area = "navbar"
            },
            [UBlockId] = new {
                installation_mode = "normal_installed",
                install_url = "https://addons.mozilla.org/firefox/downloads/latest/ublock-origin/latest.xpi",
                default_area = "navbar"
            }
        };
        // Proton reads bex-config from browser.storage.managed, including for existing users.
        policies["3rdparty"] = new {
            Extensions = new Dictionary<string, object> {
                [ProtonId] = new Dictionary<string, object> {
                    ["bex-config"] = new Dictionary<string, object> {
                        ["auto-connect"] = new {
                            controllable = false, config = new { value = true },
                            controlMessage = "Holy Browser requests a VPN connection at startup."
                        },
                        ["split-tunneling"] = new {
                            controllable = false, config = new { enabled = false, mode = "exclude", value = Array.Empty<object>() }
                        },
                        ["prevent-webrtc-leak"] = new { controllable = false, config = new { value = true } }
                    }
                }
            }
        };
        var directory = Directory.CreateDirectory(Path.Combine(folder, "distribution"));
        WriteIfChanged(Path.Combine(directory.FullName, "policies.json"), JsonSerializer.Serialize(new { policies }));
    }

    private static void WriteIfChanged(string path, string contents)
    {
        if (File.Exists(path) && File.ReadAllText(path) == contents) return;
        File.WriteAllText(path + ".tmp", contents);
        File.Move(path + ".tmp", path, true);
    }

    public ProcessStartInfo Command(string start, bool skipSetup = false)
    {
        var info = new ProcessStartInfo(Executable) { UseShellExecute = false, WorkingDirectory = runtime };
        foreach (var arg in new[] { "-no-remote", "-new-instance", "-wait-for-browser",
            "-profile", Path.GetDirectoryName(start)!, "-url", skipSetup ? "about:blank#holy-container-start" : new Uri(start).AbsoluteUri })
            info.ArgumentList.Add(arg);
        return info;
    }
}
