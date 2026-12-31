# 🌽 CornWatch — Windows System Health Dashboard

> *"Keeping an eye on your kernel"*

A companion utility to [Win11 Optimizer](https://github.com/Corn-Systems/win11op).
Real-time system health monitoring with a Corn Systems-themed WebView2 dashboard.

![CornWatch dashboard, shown with sample data](docs/dashboard.png)

---

## Download

Get the latest version from [Releases](https://github.com/Corn-Systems/CornWatch/releases/latest):

- **Installer:** `CornWatch-Setup-<version>.exe` installs to Program Files with Start Menu and Desktop shortcuts.
- **Portable:** `CornWatch-Portable.exe` runs from any folder, with nothing to install.

Needs 64-bit Windows 10 (1809 or later) or Windows 11. The WebView2 Runtime it uses comes with
Windows 11 and most Windows 10 PCs; if it's missing, CornWatch shows where to get it.

---

## Features

| Panel                | What it shows                                             |
| -------------------- | --------------------------------------------------------- |
| **CPU Gauge**        | Total usage ring, sparkline history, temperature          |
| **RAM Gauge**        | Usage ring, sparkline, used/total GB                      |
| **GPU Panel**        | Load, VRAM, temperature, fan, power — for every GPU       |
| **Network Chart**    | Live send/recv graph, Mbps readouts, active adapter       |
| **CPU Core Heatmap** | Per-core colour-coded usage grid                          |
| **Disk I/O & Space** | R/W MB/s, per-drive fill bars                             |
| **Drive Health**     | Windows' health verdict per drive; wear + temp as admin   |
| **Battery**          | Charge, power source, rate, time left, wear (laptops)     |
| **Top Processes**    | Top-8 process groups by CPU%; click one to end it, open its folder or search for it |
| **Health Alerts**    | Auto-generated warnings + critical flags (configurable)   |
| **Health Score**     | Composite 0–100 rating with a 24-hour history chart       |
| **Snapshot Export**  | One-click JSON or PNG snapshot to Documents               |
| **Tray Mode**        | Minimizes to tray, optional launch-at-startup toggle      |
| **Tray Status**      | Tooltip shows the score; icon gets an amber/red dot on alerts |
| **Overlay**          | Always-on-top, click-through CPU/GPU/RAM/battery readout for gaming (Ctrl+Alt+O) |
| **Notifications**    | Tray balloon when a new critical alert appears            |
| **Settings Panel**   | Poll interval, alert thresholds and toggles, in the UI    |
| **Update Check**     | Checks GitHub Releases at launch, if you turn it on       |
| **Discord**          | Optional Rich Presence with a link to cornsystems.dev     |

While minimized to the tray, polling automatically slows to 5s to stay out
of the way (unless the overlay is showing); it returns to the configured interval
when the window is reopened. Launching CornWatch again while it is running brings
the existing window forward.

---

## Architecture

```
CornWatch/
├── Program.cs                   Entry point (crash handler)
├── SingleInstance.cs            One copy per user; a second launch shows the first
├── AppResources.cs              Dashboard + icon embedded in the exe
├── NativeMethods.cs             Win32 calls (hotkey, overlay, process path)
├── AppInfo.cs                   Version, repo URL, User-Agent strings
├── AppPaths.cs                  All on-disk paths in one place
├── AppSettings.cs               User preferences + SettingsManager
├── SessionLog.cs                Persistent daily log
├── UpdateChecker.cs             GitHub Releases version check
├── Theme.cs                     Shared Corn Systems palette and fonts
├── DarkTitleBar.cs              Shared Corn Systems dark title bar helper
├── Dpi.cs                       Shared Corn Systems PerMonitorV2 DPI helper
├── app.manifest                 PerMonitorV2 DPI awareness, Common Controls v6
├── HealthHistory.cs             Rolling 24-hour health score history (per minute)
├── Core/
│   ├── SystemMonitor.cs         Background polling engine (builds each snapshot)
│   ├── HealthEvaluator.cs       Health score + alerts from one table of checks
│   ├── SustainTracker.cs        How long each usage check has been over its threshold
│   ├── AlertNotifier.cs         Which critical alerts get a tray balloon, and when
│   ├── RetryGate.cs             Spaces out retries of a sensor source that failed
│   ├── GpuMonitor.cs            Per-GPU load, VRAM and sensors
│   ├── HardwareSensors.cs       LibreHardwareMonitor wrapper (GPU/CPU/drive/battery sensors)
│   ├── DriveHealthMonitor.cs    Physical drive health, wear and temperature
│   ├── BatteryMonitor.cs        Laptop battery charge, rate and wear
│   ├── ProcessActions.cs        End / locate / search a process
│   ├── DxgiAdapters.cs          DXGI adapter enumeration (name, VRAM, LUID)
│   ├── MemoryInfo.cs            Physical memory via GlobalMemoryStatusEx
│   ├── NetworkMeter.cs          Throughput on the active network adapter
│   ├── ProcessWatchdog.cs       Top-N process sampling (CPU delta based)
│   ├── SnapshotExporter.cs      JSON snapshot export
│   ├── StartupManager.cs        HKCU Run key startup toggle
│   ├── PrivacyPolicy.cs         The policy text and its version
│   ├── DiscordPresence.cs       Discord Rich Presence over Discord's local pipe
│   └── Wmi.cs                   Disposing WMI query helper
├── Models/
│   └── SystemSnapshot.cs        Data model serialised to JSON
└── UI/
    ├── Dashboard/
    │   ├── MainForm.cs           WinForms host + WebView2 + tray + notifications
    │   ├── CornBridge.cs         JS ↔ C# bridge (exports, settings, history, process actions)
    │   └── Dashboard.html        HTML/CSS/JS dashboard frontend
    ├── Overlay/
    │   ├── OverlayForm.cs        Click-through in-game overlay
    │   └── HotkeyWindow.cs       Global Ctrl+Alt+O hotkey
    ├── Welcome/
    │   ├── WelcomeDialog.cs      Start-up window: privacy policy, update check and Discord questions
    │   ├── OptionCard.cs         One question with its switch
    │   ├── PolicyBox.cs          Draws the policy; ReportDialog.cs shows it from Settings
    │   └── …                     Shared Corn Systems controls (FlatButton, ToggleSwitch, DpiLayout…)
    └── Tray/
        ├── TrayStatusIcon.cs     Health-tinted tray icon + tooltip
        ├── TrayMenuRenderer.cs   Corn Systems-styled tray menu
        └── TrayColorTable.cs
```

Tests live in `CornWatch.Tests/` (xUnit); CI is `.github/workflows/build.yml`.

**Data flow:**

```
System APIs (PerformanceCounter + Win32 + WMI + DXGI)
       ↓
  SystemMonitor (background thread)
       ↓  SystemSnapshot (JSON)
  MainForm.OnSnapshotReady()
       ↓  ExecuteScriptAsync
  Dashboard.html → window.cornWatch.onSnapshot()
       ↓
  DOM updates (gauges, charts, tables, alerts)
```

---

## Tech Stack

- **C# .NET 10 + WinForms** — app host, system polling
- **PerformanceCounter** — CPU, disk, GPU engine and VRAM live metrics
- **Win32 / .NET APIs** — RAM (`GlobalMemoryStatusEx`), network (`NetworkInterface`)
- **WMI (System.Management)** — CPU name, temperature, drive health (`MSFT_PhysicalDisk`)
- **DXGI (P/Invoke)** — GPU name, LUID and true VRAM without the WMI 4GB cap
- **LibreHardwareMonitorLib** — GPU temperature / fan / power, battery, elevated CPU temperature and drive SMART
- **Microsoft.Web.WebView2** — Chromium-based HTML panel
- **Vanilla HTML/CSS/JS** — dashboard frontend (no frameworks needed)

---

## Building from Source

```
# Prerequisites: .NET 10 SDK, Windows 10/11, WebView2 Runtime
dotnet restore
dotnet run --project CornWatch
```

> **Note:** GPU temperature, fan speed and power draw work without admin rights.
> CPU temperature requires running as Administrator (Windows offers no
> unprivileged source); installing the [PawnIO](https://pawnio.eu/) driver gives
> accurate per-CPU readings, otherwise the ACPI thermal zone is used.
> Drive wear and temperature (SMART) also need Administrator; Windows' own
> drive health verdict works without it.
> The dashboard shows **N/A** for unavailable sensors rather than zero.

Run the tests with `dotnet test` from the repository root.

---

## Settings & Persistence

User preferences are stored at `%AppData%\CornSystems\CornWatch\settings.json`
and survive reinstalls. Everything except window size is editable from the
**⚙ Settings** button at the top right of the dashboard:

- Poll interval (default 1 s, slows to 5 s in tray)
- Usage alert delay: how long CPU / RAM / VRAM must stay over a threshold before alerting (default 30 s)
- Window size (stored in 96-DPI pixels, so it is the same on any monitor) and state
- Start minimized to tray
- All alert thresholds (CPU %, CPU temp, RAM %, disk %, GPU temp, VRAM %)
- Update check on/off (off until you turn it on)
- Discord Rich Presence on/off (off until you turn it on)
- Critical-alert tray notifications on/off
- Overlay on/off, corner and opacity

The first launch shows the [Corn Systems privacy policy](Corn_Systems_privacy_policy.pdf), which has to
be accepted to use the app, and asks about the update check and Discord. When the policy changes, update
the text in `Core/PrivacyPolicy.cs`, raise its `version` by one and replace the PDF: everyone is asked again.

Discord Rich Presence needs an Application ID in `Core/DiscordPresence.cs` (`clientId`), from an application
named CornWatch at <https://discord.com/developers/applications>. Until one is set, nothing is sent.

Health score history (last 24 hours, one averaged entry per minute) is stored
alongside settings in `history.json` and persists across restarts.

---

## Installer

A ready-to-compile Inno Setup 7 script (`CornWatch.iss`; 6 also works) is included next to
the `.csproj`. It produces a per-machine installer to `Program Files\CornWatch`
with Desktop and Start Menu shortcuts, an uninstaller entry, and an optional
WebView2 Evergreen bootstrapper.

The easy way: install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
and [Inno Setup 7](https://jrsoftware.org/isinfo.php), then double-click
`build-release.cmd` in the repo root (the same script in every Corn Systems C# app). It runs the tests, builds both exes, and
opens `CornWatch\release\` with:

- `CornWatch-Portable.exe`
- `CornWatch-Setup-<version>.exe`
- `SHA256SUMS.txt`
- `THIRD-PARTY-NOTICES.txt` (attach it to the release too)

Set `SKIP_TESTS=1` to skip the tests. Set `SIGN_CERT_SHA1` (a certificate
thumbprint) or `SIGN_PFX` + `SIGN_PFX_PASSWORD` first to sign the exes, the
installer and its uninstaller; see the top of the script.

By hand:

```
cd CornWatch
dotnet publish CornWatch.csproj -c Release -o publish
ISCC.exe CornWatch.iss
# → installer_output\CornWatch-Setup-<version>.exe
```

The published `CornWatch.exe` is also the portable build: the dashboard and
icon are embedded, so it runs on its own from any folder.

---

## Planned Features

- [x] GPU temp / fan / power via vendor sensors
- [x] Configurable alert thresholds in the UI (settings panel)
- [x] Tray balloon notifications on critical alerts
- [x] Multi-GPU view
- [x] Drive health and battery panels
- [x] In-game overlay
- [ ] CornTools hub integration (live health score in the hub)
- [ ] Accurate CPU % on 64+ thread machines ("Processor Information" counters)
- [ ] Dark / light theme toggle

---

## Related Projects

- [Win11 Optimizer](https://github.com/Corn-Systems/win11op) — Windows performance & privacy tweaks
- [CornDownloader](https://github.com/Corn-Systems/CornDownloader) — Utility auto-downloader for fresh installs
- [CornTools](https://github.com/Corn-Systems/CornTools) — Unified Corn Systems launcher

---

## Credits

Built by Corn Systems with development assistance from Claude by Anthropic.
Licensed under MIT. Bundled components and their licenses are listed in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).