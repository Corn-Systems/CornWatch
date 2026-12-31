using CornWatch.UI.Dashboard;
using CornWatch.UI.Welcome;

namespace CornWatch;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // First, before any window (including the "already running" box): applies PerMonitorV2 DPI
        // (ApplicationHighDpiMode in the .csproj, backing up app.manifest) and visual styles.
        ApplicationConfiguration.Initialize();

        var minimizedArg = args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            // Already running: a normal launch brings that window forward; the startup entry
            // (--minimized) has nothing to do. Only explain when the running copy can't be reached.
            if (!minimizedArg && !SingleInstance.SignalExisting())
                MessageBox.Show("CornWatch is already running (as administrator).\nUse its tray icon to open it.",
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        SessionLog.SessionHeader();
        Application.ThreadException += (_, e) => SessionLog.Write("UNHANDLED_THREAD", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) SessionLog.Write("UNHANDLED_DOMAIN", ex);
        };

        MainForm? form = null;
        instance.ListenForShowRequests(() =>
        {
            if (form is { } running) running.ShowFromAnotherLaunch();
            else welcomeDialog.bringToFront();
        });

        // Nothing is monitored, contacted or written to the history until the privacy policy is
        // accepted. This also asks when Windows starts CornWatch minimized at sign-in.
        if (!welcomeDialog.ensureAccepted(SettingsManager.Current)) return;

        try
        {
            Core.StartupManager.RepairIfStale();

            // --minimized overrides the stored preference for this session only (used by the startup registry entry).
            var startMinimized = SettingsManager.Current.StartMinimized || minimizedArg;

            _ = HealthHistory.Instance; // warm up the singleton so the first write is fast
            form = new MainForm(startMinimized);
            Application.Run(form);
        }
        finally
        {
            HealthHistory.Instance.Flush();
        }
    }
}
