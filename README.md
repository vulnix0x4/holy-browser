<p align="center">
  <img src="assets/icon.svg" width="76" height="76" alt="">
</p>

<h1 align="center">Holy Browser</h1>

<p align="center">
  <strong>Separate website logins. One Proton VPN sign-in.</strong><br>
  A Windows dashboard for Firefox containers, with uBlock Origin and a browser-only VPN guard.
</p>

<p align="center">
  <a href="#quick-start">Quick start</a> &nbsp;·&nbsp;
  <a href="#updates">Updates</a> &nbsp;·&nbsp;
  <a href="#containers">Containers</a> &nbsp;·&nbsp;
  <a href="#privacy">Privacy</a> &nbsp;·&nbsp;
  <a href="#build-and-test">Build and test</a>
</p>

![Holy Browser on first launch, with Proton VPN setup above the Personal, Research and Work containers](assets/first-run.png)

Open your work inbox in **Work** and your personal inbox in **Personal**. Both can stay signed in to the same site at once. Firefox keeps their cookies and site data separate while one Proton VPN extension handles browsing for both.

**All shared containers use the same VPN location.** Changing servers affects every tab in that Firefox profile. Other apps keep their existing network settings.

## Quick start

You'll need **Windows x64**, a standard installation of [64-bit Firefox](https://www.firefox.com/) and a Proton account. Allow roughly 400 MB for the dedicated Firefox copy, plus space for your profile.

Download **`HolyBrowser-Setup.exe`** from the latest release on [GitHub](https://github.com/vulnix0x4/holy-browser/releases/latest) or [GitLab](https://gitlab.com/vulnix0x4/holy-browser/-/releases) and run it. It installs for your Windows account without administrator access and adds a Start menu shortcut.

Prefer a portable copy? Download `HolyBrowser.exe` instead and keep it in a folder you can edit, since [updates](#updates) replace it in place. Both files are unsigned, so Windows SmartScreen may show a warning. Compare your download with the release’s `SHA256SUMS.txt` before you continue.

To run from source instead, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and clone from [GitHub](https://github.com/vulnix0x4/holy-browser) or [GitLab](https://gitlab.com/vulnix0x4/holy-browser). In PowerShell, run the following from the repository root.

```powershell
dotnet run --project src -c Release
```

1. **Open Firefox.** Choose **VPN setup → Open Firefox**. Holy Browser copies Firefox into its own folder and asks Firefox to install [Proton VPN](https://addons.mozilla.org/en-US/firefox/addon/proton-vpn-firefox-extension/) and [uBlock Origin](https://addons.mozilla.org/en-US/firefox/addon/ublock-origin/) from Mozilla.
2. **Connect once.** Open Proton VPN from the toolbar or Extensions menu, sign in and select **Keep me signed in**. Pick a server and wait for **Connected**. Holy Browser requests [Auto connect](https://github.com/ProtonVPN/proton-vpn-browser-extension/blob/main/doc/mdm-example/managed-storage.json) on later launches.
3. **Open a container.** Choose **Open** beside **Personal** or create your own. Check for **HB /** and the container name in the address bar before signing in to a website. A regular new tab can open outside a container.

Once Firefox reports that Proton is enabled, the [dashboard](assets/dashboard.png) hides the setup banner. You can reopen the instructions under **Privacy → VPN setup**.

> **Before you run it**<br>
> Holy Browser uses privileged local Firefox configuration in its dedicated copies. Review the [integration details](#firefox-integration) before running a build from an unfamiliar source.

## Updates

The dashboard checks [GitHub releases](https://github.com/vulnix0x4/holy-browser/releases) when it opens and every 6 hours. It downloads a new version in the background and verifies its SHA-256 checksum. Select **Restart to update** to switch right away, or close the dashboard to install it for next time. Containers, logins and settings stay in place.

Checks and downloads go straight to GitHub and bypass the Proton extension, so GitHub can see your PC's IP address. To stop them, turn off **Privacy → Automatic updates**.

Version 1.0.0 has no updater. Run the latest installer once to move to a version that does. Copies run from source update through Git.

## Containers

| Action | What happens |
| --- | --- |
| **New container** | Choose a name, color and icon. Site logins persist between launches. |
| **Open** or **Switch** | Start a named tab or jump to the one already open. The most recently opened containers are listed first, below your pins. Select **Name** to sort alphabetically. |
| **•••** | Pin a favorite, edit its details or delete a closed container. Rename it here so Firefox stays in sync. |
| **Temporary** | Start fresh. Firefox requests site-data cleanup after the last tab in that container closes. |
| **Previous profiles** | Open an older, independent Firefox profile with its own extensions and Proton login. Choose **Shared containers** to return. |

Temporary sessions can still leave history, bookmarks, saved passwords, downloads and backups. If cleanup is interrupted, it can resume on the next launch.

<p align="center">
  <img src="assets/editor.png" width="46%" alt="Choosing a name, color and icon for a Shopping container">
  &nbsp;
  <img src="assets/privacy.png" width="46%" alt="Privacy settings with uBlock Origin enabled and Resist Fingerprinting on">
</p>

<details>
<summary><strong>Keyboard shortcuts</strong></summary>

| Shortcut | Action |
| --- | --- |
| <kbd>Ctrl</kbd> + <kbd>K</kbd> or <kbd>Ctrl</kbd> + <kbd>F</kbd> | Search the current view |
| <kbd>Enter</kbd> | Open the first search result |
| <kbd>Ctrl</kbd> + <kbd>1</kbd> through <kbd>9</kbd> | Open a visible row by position |
| <kbd>Ctrl</kbd> + <kbd>N</kbd> | Create a saved container |
| <kbd>Ctrl</kbd> + <kbd>T</kbd> | Open a temporary container |
| <kbd>Esc</kbd> | Clear search or close a dialog |
| <kbd>F1</kbd> | Show shortcuts |

</details>

## Privacy

[Firefox containers](https://support.mozilla.org/en-US/kb/how-use-firefox-containers) isolate cookies and site storage. The shared browser still has one history, bookmark library, password manager and extension set. **Containers do not create distinct devices.** A shared IP address, device characteristics, tracking links or reused accounts can connect visits.

- **Content blocking.** uBlock Origin installs by default. Check its status under **Privacy** or manage it in Firefox’s Add-ons Manager.
- **Fingerprinting.** [Resist Fingerprinting](https://support.mozilla.org/en-US/kb/resist-fingerprinting) is on by default. The **Privacy → Resist fingerprinting** switch applies to every container and previous profile. Select **Done**, close all Holy Browser Firefox windows and reopen from the dashboard. If you turn it off, Firefox’s [built-in fingerprinting protection](https://support.mozilla.org/en-US/kb/firefox-protection-against-fingerprinting) stays enabled.
- **Tracking and suggestions.** Firefox strips known tracking parameters, sends [Global Privacy Control](https://support.mozilla.org/en-US/kb/global-privacy-control) and disables telemetry and studies. History, open tabs and top sites stay out of address bar suggestions. Form history and automatic password filling are off. Existing passwords and history remain on disk.

### How the VPN guard works

For each new HTTP, HTTPS or WebSocket request, the guard checks the route Firefox selected. Ordinary browsing and searches require an HTTPS proxy supplied by the Proton extension. When the extension is starting, disconnected, missing or disabled, the guard blocks direct browsing.

**Seeing “Blocked Page”?** Open the Proton extension, wait for **Connected** and select **Retry**. The dashboard’s guard indicator tells you the checks loaded. Only Proton reports its connection status.

<details>
<summary><strong>Exceptions and limits</strong></summary>

The [guard rules](src/VpnGuard.cfg) allow limited HTTPS traffic for Proton sign-in and setup, Firefox DNS over HTTPS, and Mozilla add-on and browser maintenance. Split tunneling, WebRTC, HTTP/3, speculative connections and remote search suggestions are disabled. Voice and video calls that rely on WebRTC, including Discord’s, are unavailable. Some local sites may be too.

The guard applies to new browser requests. It cannot close existing connections, block offline cache reads, cover every non-web protocol or control other programs. Holy Browser makes no changes to Windows VPN or firewall settings.

</details>

## Build and test

To produce a self-contained, unsigned Windows executable, close the dashboard and run this command from the repository root.

```powershell
dotnet publish src/HolyBrowser.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -o dist
```

To package that executable as `dist\HolyBrowser-Setup.exe`, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and run its compiler on the [installer script](installer/HolyBrowser.iss).

```powershell
winget install --id JRSoftware.InnoSetup --exact
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" installer\HolyBrowser.iss
```

Launch `dist\HolyBrowser.exe`. Pass `--open-shared` to open the shared browser with the dashboard. After an update, close Holy Browser’s Firefox windows and reopen them from the dashboard to load the new configuration.

| Check | Command |
| --- | --- |
| Dashboard, storage and policy tests | `dotnet run --project tests -c Release` |
| Route rules with Node.js | `node tests/guard.test.mjs` |
| Full Firefox integration | `dotnet run --project tests -c Release -- --firefox` |

### Publish a release

Installed copies update to the latest GitHub release, so its details must match:

1. Raise `<Version>` in [HolyBrowser.csproj](src/HolyBrowser.csproj) and build the executable and installer above.
2. Tag the commit `v` plus that version, such as `v1.1.0`.
3. Attach `HolyBrowser.exe`, `HolyBrowser-Setup.exe` and a `SHA256SUMS.txt` that covers both. The updater downloads `HolyBrowser.exe` and rejects it if its version differs from the tag.

Drafts and prereleases are not offered as updates.

### Test coverage

The integration suite opens a disposable Firefox copy and needs internet access to install the extensions. It exercises container switching, cleanup, privacy preferences and blocked navigation. Local listeners test proxy routing and fallback, including WebSockets, without signing in to Proton.

## Firefox integration

Holy Browser is a C# and WPF application. The [launcher](src/Firefox.cs) prepares a dedicated Firefox installation and its extension policies. The [dashboard](src/SharedTabs.cs) sends local requests to the [container integration](src/ContainerTabs.cfg), which maps saved entries to native Firefox container IDs. The dashboard checks extension metadata and leaves Proton authentication inside the extension.

The dedicated copies set `general.config.sandbox_enabled` to `false` for Firefox AutoConfig. The local scripts run with Firefox application privileges. Treat those scripts and the dedicated copies as trusted program files. Holy Browser opens no remote debugging port and leaves your standard Firefox installation alone.

<details>
<summary><strong>Data locations and Firefox updates</strong></summary>

All paths below are relative to `%LOCALAPPDATA%\Holy Browser`.

| Path | Contents |
| --- | --- |
| `Shared\SharedProfile` | The shared Firefox profile and extension data |
| `Shared\Containers` | Container names, icons, colors and pins |
| `Containers` | Previous independent profiles |
| `Shared\Firefox` and `Firefox` | Dedicated Firefox installations |
| `Update` | A downloaded Holy Browser version waiting to be installed |

Uninstall from **Windows Settings → Apps → Installed apps**. This keeps the folder above, including your logins. Delete it yourself to remove everything.

A source Firefox installation with an existing enterprise policy file cannot be copied during setup. Use **Help → About Firefox** in each dedicated browser to keep it updated. The integration uses Firefox internals tested with Firefox 162.0.1 and can require changes after a Firefox update.

</details>

---

<p align="center">
  <strong>Holy Browser</strong> &nbsp;·&nbsp;
  <a href="https://github.com/vulnix0x4/holy-browser">GitHub</a> &nbsp;·&nbsp;
  <a href="https://gitlab.com/vulnix0x4/holy-browser">GitLab</a>
</p>
