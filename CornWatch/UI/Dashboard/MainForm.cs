using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using CornSystems;
using CornWatch.Core;
using CornWatch.Models;
using CornWatch.UI.Overlay;
using CornWatch.UI.Tray;
using CornWatch.UI.Welcome;

namespace CornWatch.UI.Dashboard;

public class MainForm : Form
{
    private const int TrayPollIntervalMs = 5000;
    private const int BalloonMaxChars = 250;             // Shell limit is 255 including the terminator
    private const float FallbackFontPx = 40f / 3f;       // 10 pt at 96 DPI, scaled by hand (AutoScaleMode.None)
    private static readonly TimeSpan _alertCooldown = TimeSpan.FromMinutes(5);
    // The dashboard is restarted if its WebView2 process stops, but not over and over.
    private const int MaxDashboardRestarts = 3;
    private static readonly TimeSpan _restartWindow = TimeSpan.FromMinutes(5);
    // 96-DPI ("logical") pixels; scaled with Dpi.S() for the monitor the window is on.
    private static readonly Size _minLogicalSize = new(960, 640);

    private readonly AppSettings _settings = SettingsManager.Current;
    private readonly NotifyIcon _trayIcon;
    private readonly Icon _trayBaseIcon;
    private readonly ToolStripMenuItem _overlayItem = new("Show overlay") { ShortcutKeyDisplayString = OverlayForm.HotkeyText };
    private readonly HotkeyWindow _overlayHotkey;
    private readonly CancellationTokenSource _cts = new();

    // Built on a background thread (see StartMonitorAsync); null for the first moment after launch.
    private SystemMonitor? _monitor;
    private OverlayForm? _overlay;
    private Icon? _trayStatusIcon;                       // owned; null while the plain icon is shown
    private TrayStatusIcon.Level _trayLevel = TrayStatusIcon.Level.Ok;
    private bool _closing;

    private readonly AlertNotifier _notifier = new(_alertCooldown); // only touched on the poll thread

    private WebView2? _webView;
    private Label? _fallbackLabel;
    private Action? _balloonAction;
    private readonly List<DateTime> _dashboardRestartsUtc = [];
    private FormWindowState _restoreState = FormWindowState.Normal;
    private volatile bool _webViewReady, _inTray; // read on the poll thread
    private bool _startHidden, _trayHintShown, _webViewStarted;

    internal SystemSnapshot? LastSnapshot { get; private set; }
    internal SystemMonitor? Monitor => _monitor;
    private bool OverlayVisible => _overlay is { Visible: true };

    public MainForm(bool startMinimized = false)
    {
        Dpi.Update(this);
        AutoScaleMode = AutoScaleMode.None; // every pixel value goes through Dpi.S(); never let WinForms double-scale
        Text = "🌽 CornWatch — System Health Dashboard";
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = theme.bg;
        DarkTitleBar.Apply(this, theme.dusk, theme.textPri, theme.duskLine);
        ApplyWindowSize();
        if (_settings.WindowState == "Maximized") WindowState = _restoreState = FormWindowState.Maximized;
        DpiChanged += OnFormDpiChanged;

        // Load each icon at the size it is drawn at, so the multi-size .ico stays sharp at any scaling.
        Icon? trayImage = null;
        try
        {
            Icon = AppResources.LoadIcon(SystemInformation.IconSize);
            trayImage = AppResources.LoadIcon(SystemInformation.SmallIconSize);
        }
        catch (Exception ex) { SessionLog.Write("MAINFORM_ICON", ex); }

        _trayBaseIcon = trayImage ?? Icon ?? SystemIcons.Application;
        _trayIcon = CreateTrayIcon(_trayBaseIcon);
        _startHidden = _inTray = startMinimized;

        _overlayHotkey = new HotkeyWindow(NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, Keys.O);
        _overlayHotkey.Pressed += () => SetOverlayVisible(!OverlayVisible);
        if (!_overlayHotkey.IsRegistered) _overlayItem.ShortcutKeyDisplayString = null;

        _ = StartMonitorAsync(PollInterval);
        if (_settings.CheckForUpdates) _ = CheckForUpdateAsync();
        discordPresence.apply(_settings.DiscordRichPresence);
    }

    // Polls slowly from the tray, unless the overlay is up and needs live numbers.
    private int PollInterval => _inTray && !OverlayVisible
        ? Math.Max(TrayPollIntervalMs, _settings.PollIntervalMs)
        : _settings.PollIntervalMs;

    private void UpdatePolling()
    {
        if (_monitor is null) return;
        _monitor.ReadProcesses = !_inTray;
        _monitor.SetPollInterval(PollInterval);
    }

    // LibreHardwareMonitor, WMI and the performance counters take a second or two to open.
    // Doing that off the UI thread lets the window and the dashboard appear straight away.
    private async Task StartMonitorAsync(int intervalMs)
    {
        try
        {
            var monitor = await Task.Run(() => new SystemMonitor(intervalMs));
            if (_closing)
            {
                monitor.Dispose();
                return;
            }
            _monitor = monitor;
            monitor.SnapshotReady += OnSnapshotReady;
            UpdatePolling(); // the window may have moved to or from the tray meanwhile
        }
        catch (Exception ex) { SessionLog.Write("MONITOR_START", ex); }
    }

    // Another launch of CornWatch asked for the window (called on a thread-pool thread).
    internal void ShowFromAnotherLaunch() => Post(ShowWindow);

    internal static void Launch(string file, string args = "")
    {
        try { using var proc = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); }
        catch (Exception ex) { SessionLog.Write($"[SHELL] {file}", ex); }
    }

    internal static void OpenInExplorer(string path) => Launch("explorer.exe", $"/select,\"{path}\"");

    // Called by the bridge after the dashboard saved new settings.
    internal void ApplySettings()
    {
        if (_settings.OverlayEnabled != OverlayVisible) SetOverlayVisible(_settings.OverlayEnabled);
        else _overlay?.ApplySettings(_settings);
        UpdatePolling();
        discordPresence.apply(_settings.DiscordRichPresence);
    }

    // Opened from Settings in the dashboard.
    internal void ShowPrivacyPolicy()
    {
        Dpi.Update(this);
        reportDialog.show(this, "Privacy Policy", "// PRIVACY POLICY", new policyBox(), ("close", "Close", true));
    }

    // Check Now in Settings: one check, whether or not the launch check is on. The answer goes back to the dashboard.
    internal async void CheckForUpdateNow()
    {
        var info = await UpdateChecker.CheckAsync(_cts.Token);
        if (_closing || _webView?.CoreWebView2 is not { } core) return;
        var result = JsonSerializer.Serialize(new { ok = info is not null, isNewer = info?.IsNewer == true, tag = info?.LatestTag });
        try { await core.ExecuteScriptAsync($"window.cornWatch?.onUpdateChecked({result})"); }
        catch (Exception ex) { SessionLog.Write("UPDATE_CHECK", ex); }
    }

    // Overlay on/off from the hotkey, tray menu or dashboard; remembered for next launch.
    internal void SetOverlayVisible(bool visible)
    {
        if (_closing) return;
        if (visible)
        {
            _overlay ??= new OverlayForm();
            _overlay.ApplySettings(_settings);
            if (LastSnapshot is { } snap) _overlay.UpdateSnapshot(snap);
            _overlay.Show();
        }
        else _overlay?.Hide();

        _overlayItem.Checked = visible;
        if (_settings.OverlayEnabled != visible)
        {
            _settings.OverlayEnabled = visible;
            SettingsManager.Save();
        }
        UpdatePolling();
    }

    internal async void ExportPngFromUi()
    {
        try
        {
            if (_webView?.CoreWebView2 is not { } core) return;
            var path = AppPaths.SnapshotFile(DateTime.Now, "png");
            await using (var fs = File.Create(path))
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);

            SessionLog.Write("[EXPORT] PNG written to " + path);
            OpenInExplorer(path);
        }
        catch (Exception ex)
        {
            SessionLog.Write("EXPORT_PNG", ex);
            MessageBox.Show("PNG export failed: " + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // --minimized / "start minimized": swallow the first show so the window never flashes,
    // but still create the handle so the poll thread can post to the UI thread.
    protected override void SetVisibleCore(bool value)
    {
        if (_startHidden)
        {
            _startHidden = false;
            if (!IsHandleCreated) CreateHandle();
            value = false;
        }
        base.SetVisibleCore(value);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_webViewStarted) return;
        _webViewStarted = true;

        // The constructor could only see the system DPI. If the window was created on a monitor
        // with a different scale, size it for that monitor before it is first shown.
        if (DeviceDpi != (int)Dpi.Current)
        {
            Dpi.Update(DeviceDpi);
            ApplyWindowSize();
            if (WindowState == FormWindowState.Normal) CenterToScreen();
        }
        _ = InitWebViewAsync();
        if (_settings.OverlayEnabled) BeginInvoke(() => SetOverlayVisible(true));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState != FormWindowState.Minimized)
        {
            _restoreState = WindowState;
            return;
        }

        HideToTray();
        if (_trayHintShown) return;
        _trayHintShown = true;
        ShowBalloon(AppInfo.Name, "Still running in the tray — double-click the icon to restore.", ToolTipIcon.Info, ShowWindow);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // X button → minimise to tray; tray Exit actually quits.
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        // Stored in 96-DPI pixels so the window comes back the same apparent size on any monitor.
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (bounds.Width >= MinimumSize.Width && bounds.Height >= MinimumSize.Height)
        {
            _settings.WindowWidth = (int)Math.Round(bounds.Width / Dpi.Scale);
            _settings.WindowHeight = (int)Math.Round(bounds.Height / Dpi.Scale);
        }
        _settings.WindowState = _restoreState == FormWindowState.Maximized ? "Maximized" : "Normal";
        SettingsManager.Save();

        _closing = true;
        _cts.Cancel();
        discordPresence.apply(false);
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _trayStatusIcon?.Dispose();
        _overlayHotkey.Dispose();
        _overlay?.Dispose();
        _monitor?.Dispose();
        base.OnFormClosing(e);
    }

    // Settings size is in 96-DPI pixels. Clamped to the screen so a size saved on a larger
    // monitor (or by 0.3.0 and earlier, which stored physical pixels) can't open off-screen.
    private void ApplyWindowSize()
    {
        var min = Dpi.S(_minLogicalSize);
        var wanted = Dpi.S(new Size(_settings.WindowWidth, _settings.WindowHeight));
        var area = (IsHandleCreated ? Screen.FromHandle(Handle) : Screen.FromPoint(Cursor.Position)).WorkingArea;
        MinimumSize = min;
        Size = new Size(
            Math.Clamp(wanted.Width, min.Width, Math.Max(min.Width, area.Width)),
            Math.Clamp(wanted.Height, min.Height, Math.Max(min.Height, area.Height)));
    }

    // Window dragged to a monitor with a different scale (or the scale changed in Settings).
    private void OnFormDpiChanged(object? sender, DpiChangedEventArgs e)
    {
        Dpi.Update(e.DeviceDpiNew);
        // Drop the old minimum first: sized for the old DPI, it would stop the window
        // shrinking to the suggested bounds when moving to a lower-scale monitor.
        MinimumSize = Size.Empty;
        if (WindowState == FormWindowState.Normal && e.SuggestedRectangle != Rectangle.Empty)
            SetBounds(e.SuggestedRectangle.X, e.SuggestedRectangle.Y, e.SuggestedRectangle.Width, e.SuggestedRectangle.Height);
        MinimumSize = Dpi.S(_minLogicalSize);
        if (_fallbackLabel is not null) SetFallbackFont(_fallbackLabel);
        // The WebView2 control follows the monitor scale on its own (RasterizationScale).
    }

    private static void SetFallbackFont(Label label)
    {
        var old = label.Font;
        label.Font = new Font("Courier New", Dpi.S(FallbackFontPx), FontStyle.Regular, GraphicsUnit.Pixel);
        old.Dispose();
    }

    private NotifyIcon CreateTrayIcon(Icon image)
    {
        var startupItem = new ToolStripMenuItem("Launch at startup") { CheckOnClick = true };
        startupItem.Click += (_, _) =>
        {
            try { StartupManager.SetEnabled(startupItem.Checked); }
            catch (Exception ex)
            {
                startupItem.Checked = StartupManager.IsEnabled;
                MessageBox.Show("Could not update startup: " + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        _overlayItem.Click += (_, _) => SetOverlayVisible(!OverlayVisible);

        var menu = new ContextMenuStrip
        {
            Renderer = new TrayMenuRenderer(),
            Font = new Font("Courier New", 9f),
            ShowImageMargin = true,
        };
        menu.Items.Add(new ToolStripMenuItem($"{AppInfo.Name} v{AppInfo.Version}") { Enabled = false, Tag = "header" });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open dashboard", null, (_, _) => ShowWindow());
        menu.Items.Add(_overlayItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Application.Exit());
        // The dashboard has its own startup toggle, so re-read the real state each time the menu opens.
        menu.Opening += (_, _) =>
        {
            startupItem.Checked = StartupManager.IsEnabled;
            _overlayItem.Checked = OverlayVisible;
        };

        var icon = new NotifyIcon
        {
            Text = AppInfo.Name,
            Icon = image,
            Visible = true,
            ContextMenuStrip = menu,
        };
        icon.DoubleClick += (_, _) => ShowWindow();
        icon.BalloonTipClicked += (_, _) => _balloonAction?.Invoke();
        return icon;
    }

    // One balloon at a time; clicking it runs the action of whichever balloon was shown last.
    private void ShowBalloon(string title, string text, ToolTipIcon icon, Action onClick)
    {
        _balloonAction = onClick;
        // Several critical alerts at once can exceed what the shell accepts.
        if (text.Length > BalloonMaxChars) text = text[..(BalloonMaxChars - 1)] + "…";
        _trayIcon.ShowBalloonTip(6000, title, text, icon);
    }

    private void ShowWindow()
    {
        _inTray = false;
        ShowInTaskbar = true;
        Show();
        WindowState = _restoreState;
        Activate();
        UpdatePolling();
    }

    private void HideToTray()
    {
        _inTray = true;
        ShowInTaskbar = false;
        Hide();
        UpdatePolling();
    }

    private async Task CheckForUpdateAsync()
    {
        var ct = _cts.Token;
        try
        {
            await Task.Delay(3000, ct); // let the dashboard render first
            var info = await UpdateChecker.CheckAsync(ct);
            if (info?.IsNewer != true) return;

            ShowBalloon("CornWatch update available", $"Version {info.LatestTag ?? "?"} is available — click to download.",
                ToolTipIcon.Info, () => Launch(info.ReleaseUrl ?? AppInfo.ReleasesUrl));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { SessionLog.Write("UPDATE_CHECK", ex); }
    }

    private async Task InitWebViewAsync()
    {
        // AllowExternalDrop = false: a file or link dropped on the window would otherwise load in
        // place of the dashboard, with cornBridge (which can end processes) still exposed to it.
        var view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = theme.bg, AllowExternalDrop = false };
        try
        {
            Controls.Add(view);
            AppPaths.EnsureDir(AppPaths.WebViewDataDir);
            var environment = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebViewDataDir);
            await view.EnsureCoreWebView2Async(environment);

            var dashboardPath = AppResources.ExtractDashboard();

            var core = view.CoreWebView2;
            core.AddHostObjectToScript("cornBridge", new CornBridge(this));
#if !DEBUG
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            // F5 would wipe the live charts and Ctrl+wheel / Ctrl+± would break the fixed layout.
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
#endif
            // The dashboard is the only page this WebView may ever show.
            core.NavigationStarting += (_, e) =>
            {
                if (IsDashboard(e.Uri, dashboardPath)) return;
                e.Cancel = true;
                SessionLog.Write("[WEBVIEW2] blocked navigation to " + e.Uri);
            };
            core.FrameNavigationStarting += (_, e) =>
            {
                if (IsDashboard(e.Uri, dashboardPath)) return;
                e.Cancel = true;
                SessionLog.Write("[WEBVIEW2] blocked frame navigation to " + e.Uri);
            };
            // Only the blank GPU / Sensor Debug window may open; any other popup is dropped.
            core.NewWindowRequested += (_, e) =>
            {
                if (e.Uri is "" or "about:blank") return;
                e.Handled = true;
                SessionLog.Write("[WEBVIEW2] blocked new window for " + e.Uri);
            };
            core.ProcessFailed += (_, e) => OnDashboardProcessFailed(view, e.ProcessFailedKind);
            core.NavigationCompleted += (_, e) => _webViewReady = e.IsSuccess && IsDashboard(core.Source, dashboardPath);
            core.Navigate(new Uri(dashboardPath).AbsoluteUri);
            _webView = view;
        }
        catch (Exception ex)
        {
            SessionLog.Write("WEBVIEW2_INIT", ex);
            if (IsDisposed) return;
            RemoveView(view);
            ShowFallback(ex is WebView2RuntimeNotFoundException
                ? "⚠  WebView2 Runtime is not installed.\n\n" +
                  "Download it from:\nhttps://developer.microsoft.com/en-us/microsoft-edge/webview2/\n\n" +
                  "Restart CornWatch after installing."
                : "⚠  The dashboard could not be started.\n\n" + ex.Message +
                  "\n\nDetails are in the log under %AppData%\\CornSystems\\CornWatch\\logs.");
        }
    }

    private void ShowFallback(string text)
    {
        if (_fallbackLabel is null)
        {
            _fallbackLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = theme.warning,
                BackColor = theme.bg,
            };
            SetFallbackFont(_fallbackLabel);
            Controls.Add(_fallbackLabel);
        }
        _fallbackLabel.Text = text;
    }

    private void RemoveView(WebView2 view)
    {
        if (ReferenceEquals(_webView, view)) _webView = null;
        Controls.Remove(view);
        view.Dispose();
    }

    // WebView2 runs in separate processes that can crash or be ended (Task Manager). Without this
    // the dashboard stayed blank until CornWatch was restarted. Called on the UI thread.
    private void OnDashboardProcessFailed(WebView2 view, CoreWebView2ProcessFailedKind kind)
    {
        SessionLog.Write($"[WEBVIEW2] process failed: {kind}");
        // The other kinds (GPU, utility, unresponsive) recover without help.
        if (kind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)) return;
        _webViewReady = false;
        // Posted: the control must not be disposed from inside its own event.
        Post(() => _ = RestartDashboardAsync(view));
    }

    private async Task RestartDashboardAsync(WebView2 failed)
    {
        // Both kinds can be reported for one crash; only the first finds the view still in place.
        if (_closing || failed.IsDisposed) return;
        try { RemoveView(failed); }
        catch (Exception ex) { SessionLog.Write("WEBVIEW2_REMOVE", ex); }

        var now = DateTime.UtcNow;
        _dashboardRestartsUtc.RemoveAll(t => now - t > _restartWindow);
        if (_dashboardRestartsUtc.Count >= MaxDashboardRestarts)
        {
            ShowFallback("⚠  The dashboard keeps stopping.\n\nExit CornWatch from its tray icon and start it again." +
                         "\n\nDetails are in the log under %AppData%\\CornSystems\\CornWatch\\logs.");
            return;
        }
        _dashboardRestartsUtc.Add(now);
        try { await Task.Delay(500, _cts.Token); } // let the old processes release the profile folder
        catch (OperationCanceledException) { return; }
        await InitWebViewAsync();
    }

    // True for the extracted dashboard file itself (any #fragment or ?query ignored). Compared as
    // file paths, not URI strings, so percent-encoding differences can't block the real page.
    internal static bool IsDashboard(string? uri, string dashboardPath)
    {
        if (string.IsNullOrEmpty(uri) || !Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !parsed.IsFile) return false;
        try
        {
            return string.Equals(Path.GetFullPath(parsed.LocalPath), Path.GetFullPath(dashboardPath), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            SessionLog.Write("WEBVIEW2_URI", ex);
            return false;
        }
    }

    // Runs on the poll thread; posts to the UI thread without blocking it.
    private void OnSnapshotReady(SystemSnapshot snap)
    {
        LastSnapshot = snap;
        NotifyNewCriticalAlerts(snap);
        Post(() =>
        {
            UpdateTrayStatus(snap);
            if (OverlayVisible) _overlay!.UpdateSnapshot(snap);
        });
        // Nobody can see the dashboard from the tray, so don't make it re-render every tick.
        // ShowWindow() resets the poll timer, which pushes a fresh snapshot straight away.
        if (!_webViewReady || _inTray) return;

        var script = $"window.cornWatch?.onSnapshot({SnapshotExporter.ToJson(snap)})";
        Post(() =>
        {
            // Checked again: the dashboard's process may have stopped since this was queued.
            if (_webViewReady) _ = _webView?.CoreWebView2?.ExecuteScriptAsync(script);
        });
    }

    // Tray balloon for new critical alerts; AlertNotifier decides which are due.
    private void NotifyNewCriticalAlerts(SystemSnapshot snap)
    {
        var due = _notifier.Due(snap.Alerts, DateTime.UtcNow, _settings.NotifyOnCritical);
        if (due.Count == 0) return;

        var text = string.Join("\n", due.Select(a => a.Message));
        Post(() =>
        {
            if (ContainsFocus) return; // already looking at the dashboard
            ShowBalloon("CornWatch — critical alert", text, ToolTipIcon.Warning, ShowWindow);
        });
    }

    // Tooltip shows the score; the icon gains an amber/red dot while warnings/critical alerts are active.
    private void UpdateTrayStatus(SystemSnapshot snap)
    {
        if (_closing) return;
        var tip = TrayStatusIcon.Tooltip(snap);
        if (_trayIcon.Text != tip) _trayIcon.Text = tip;

        var level = TrayStatusIcon.LevelOf(snap);
        if (level == _trayLevel) return;
        _trayLevel = level;
        var old = _trayStatusIcon;
        try
        {
            _trayStatusIcon = level == TrayStatusIcon.Level.Ok ? null : TrayStatusIcon.Render(_trayBaseIcon, level);
            _trayIcon.Icon = _trayStatusIcon ?? _trayBaseIcon;
        }
        catch (Exception ex) { SessionLog.Write("TRAY_STATUS_ICON", ex); }
        old?.Dispose();
    }

    private void Post(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); }
        catch (InvalidOperationException) { /* form handle gone — closing */ }
    }
}
