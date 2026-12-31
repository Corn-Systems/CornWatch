using System.Runtime.InteropServices;
using CornWatch.Core;

namespace CornWatch.UI.Dashboard;

// JS ↔ C# bridge, exposed to the dashboard as window.chrome.webview.hostObjects.cornBridge.
// Structured data crosses as JSON strings.
[ComVisible(true)]
public class CornBridge(MainForm form)
{
    public string GetVersion() => AppInfo.Version;

    public void OpenProcessManager() => MainForm.Launch("taskmgr.exe");

    public void OpenResourceMonitor() => MainForm.Launch("resmon.exe");

    public string GetGpuSensorDump() => form.Monitor?.GpuSensorDump ?? "Sensors are still starting — try again in a moment.";

    public bool GetStartupEnabled() => StartupManager.IsEnabled;

    public void SetStartupEnabled(bool enabled) => StartupManager.SetEnabled(enabled);

    public string GetSettings() => SettingsManager.ToJson();

    /// <summary>Validates and saves settings edited in the dashboard; returns the stored (clamped) values.</summary>
    public string SaveSettings(string json)
    {
        SettingsManager.Update(json);
        form.ApplySettings();
        return SettingsManager.ToJson();
    }

    // ── Online features, version and privacy in Settings ──

    public string GetDiscordState() => discordPresence.state.ToString();

    /// <summary>Checks GitHub once; the result arrives through window.cornWatch.onUpdateChecked.</summary>
    public void CheckForUpdateNow() => form.BeginInvoke((Action)form.CheckForUpdateNow);

    public void OpenReleases() => MainForm.Launch(AppInfo.ReleasesUrl + "/latest");

    /// <summary>Posted, because a dialog must not open from inside a call out of the dashboard.</summary>
    public void ShowPrivacyPolicy() => form.BeginInvoke((Action)form.ShowPrivacyPolicy);

    // ── Top Processes row actions. Each returns "" on success, otherwise a message to show. ──

    // name = the process name the row showed; the kill is refused if that PID now belongs to something else.
    public string KillProcess(int pid, string name) => ProcessActions.Kill(pid, name);

    public string KillProcessGroup(string name) => ProcessActions.KillAll(name);

    public string OpenProcessLocation(int pid) => ProcessActions.OpenLocation(pid);

    public void SearchProcessOnline(string name) => ProcessActions.SearchOnline(name);

    // Why the row can't be ended ("" when it can); shown in place of the End button.
    public string GetProcessProtection(string name) => ProcessActions.ProtectionReason(name);

    public bool GetOverlayEnabled() => SettingsManager.Current.OverlayEnabled;

    /// <summary>Last 24 hours of per-minute health scores.</summary>
    public string GetHealthHistory() => HealthHistory.Instance.ToJson();

    /// <summary>Captures the dashboard as a PNG (fire-and-forget; runs on the UI thread).</summary>
    public void ExportPng() => form.BeginInvoke((Action)form.ExportPngFromUi);

    /// <summary>Exports the last snapshot to the Snapshots folder and returns the file path.</summary>
    public string ExportSnapshot()
    {
        if (form.LastSnapshot is not { } snap) return "No snapshot available yet.";
        try
        {
            var path = SnapshotExporter.Export(snap);
            MainForm.OpenInExplorer(path);
            return path;
        }
        catch (Exception ex)
        {
            SessionLog.Write("BRIDGE_EXPORT", ex);
            return "Export failed: " + ex.Message;
        }
    }
}
