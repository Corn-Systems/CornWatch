using System.Diagnostics;

namespace CornWatch.Core;

// Actions offered on a row of the Top Processes table. Each returns a short message for
// the dashboard (empty string = success) and never throws.
internal static class ProcessActions
{
    // Ending these logs the user out, blue-screens the PC, or breaks Windows until reboot.
    private static readonly HashSet<string> _protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "Secure System", "Memory Compression", "MemCompression",
        "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "svchost",
        "fontdrvhost", "dwm", "Ntoskrnl", "audiodg", "sihost", "spoolsv",
    };

    // CornWatch's dashboard runs in WebView2 processes with this name; ending them blanks it. Other
    // apps use the same name, and the processes can't be told apart in a grouped row.
    private const string WebViewName = "msedgewebview2";

    // This process's own name: "CornWatch", or "CornWatch-Portable" for the portable build.
    private static readonly string _selfName = ReadSelfName();

    private static string ReadSelfName()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            return self.ProcessName;
        }
        catch (Exception ex)
        {
            SessionLog.Write("PROCESS_SELF", ex);
            return AppInfo.Name;
        }
    }

    public static bool IsProtected(string name) => ProtectionReason(name).Length > 0;

    // Why a process can't be ended from CornWatch; empty when it can.
    public static string ProtectionReason(string name)
    {
        if (!IsValidName(name)) return "That process can't be ended from here.";
        if (_protected.Contains(name)) return $"{name} is a Windows system process and can't be ended from {AppInfo.Name}.";
        if (name.Equals(AppInfo.Name, StringComparison.OrdinalIgnoreCase) || name.Equals(_selfName, StringComparison.OrdinalIgnoreCase))
            return $"{AppInfo.Name} can't end itself. Use Exit in the tray menu.";
        if (name.Equals(WebViewName, StringComparison.OrdinalIgnoreCase))
            return $"{AppInfo.Name}'s own dashboard runs in {WebViewName}, so it can't be ended from here.";
        return string.Empty;
    }

    // The dashboard sends these back to us; anything else is refused before it reaches Process.*.
    internal static bool IsValidPid(int pid) => pid > 4;

    internal static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 260
        && name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0
        && !name.Any(char.IsControl);

    // expectedName is the name the dashboard showed. Windows reuses PIDs, so a menu left open
    // for a while could otherwise end whatever process has been given that PID since.
    public static string Kill(int pid, string expectedName)
    {
        if (!IsValidPid(pid) || !IsValidName(expectedName)) return "That process can't be ended from here.";
        if (pid == Environment.ProcessId) return $"{AppInfo.Name} can't end itself. Use Exit in the tray menu.";
        try
        {
            using var p = Process.GetProcessById(pid);
            if (!p.ProcessName.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
                return $"{expectedName} has already exited (PID {pid} now belongs to {p.ProcessName}).";
            if (ProtectionReason(p.ProcessName) is { Length: > 0 } reason) return reason;
            p.Kill(entireProcessTree: false);
            SessionLog.Write($"[PROCESS] ended {p.ProcessName} (PID {pid})");
            return string.Empty;
        }
        catch (ArgumentException) { return "That process has already exited."; }
        catch (Exception ex) { return Describe(ex, "end the process"); }
    }

    // Ends every process with this name (a grouped row such as "chrome (20)").
    public static string KillAll(string name)
    {
        if (ProtectionReason(name) is { Length: > 0 } reason) return reason;
        int ended = 0, failed = 0;
        string? firstError = null;
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
                try
                {
                    if (p.Id == Environment.ProcessId) continue;
                    p.Kill(entireProcessTree: false);
                    ended++;
                }
                catch (InvalidOperationException) { /* exited on its own meanwhile */ }
                catch (Exception ex)
                {
                    failed++;
                    firstError ??= Describe(ex, "end it");
                }

        SessionLog.Write($"[PROCESS] ended {ended} × {name}, {failed} failed");
        if (failed == 0) return ended == 0 ? "No matching processes are running." : string.Empty;
        return $"Ended {ended}, but {failed} could not be ended: {firstError}";
    }

    public static string OpenLocation(int pid)
    {
        if (!IsValidPid(pid)) return "Windows won't reveal where this process lives.";
        var path = NativeMethods.ProcessImagePath(pid);
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return "Windows won't reveal where this process lives (it may belong to the system or another user).";
        UI.Dashboard.MainForm.OpenInExplorer(path);
        return string.Empty;
    }

    public static void SearchOnline(string name)
    {
        if (!IsValidName(name)) return;
        UI.Dashboard.MainForm.Launch("https://duckduckgo.com/?q=" + Uri.EscapeDataString($"\"{name}.exe\" process"));
    }

    private static string Describe(Exception ex, string action) => ex switch
    {
        System.ComponentModel.Win32Exception { NativeErrorCode: 5 } =>
            $"Access denied — Windows won't let CornWatch {action}. Running CornWatch as administrator may help.",
        _ => $"Couldn't {action}: {ex.Message}",
    };
}
