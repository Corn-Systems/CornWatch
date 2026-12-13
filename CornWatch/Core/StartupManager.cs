using Microsoft.Win32;

namespace CornWatch.Core;

/// <summary>
/// Manages Windows startup registration via the HKCU Run registry key —
/// no admin rights needed, and it appears in Task Manager → Startup.
/// The value written is the path of the running exe (which may be CornWatch-Portable.exe),
/// and a launch repairs an entry whose exe no longer exists.
/// </summary>
public static class StartupManager
{
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    // The real path of this exe, whatever the file is called.
    private static string ExePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, AppInfo.Name + ".exe");

    private static string EntryValue => EntryFor(ExePath);

    internal static string EntryFor(string exePath) => $"\"{exePath}\" --minimized";

    // The exe a Run value starts: the quoted part, else everything before the first " --".
    internal static string? ExeOf(string? entry)
    {
        if (string.IsNullOrWhiteSpace(entry)) return null;
        entry = entry.Trim();
        if (entry.StartsWith('"'))
        {
            var close = entry.IndexOf('"', 1);
            return close > 1 ? entry[1..close] : null;
        }
        var args = entry.IndexOf(" --", StringComparison.Ordinal);
        return args > 0 ? entry[..args] : entry;
    }

    internal static bool SamePath(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex)
        {
            SessionLog.Write("STARTUP_PATH", ex);
            return false;
        }
    }

    private static string? StoredEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(AppInfo.Name) as string;
        }
        catch (Exception ex)
        {
            SessionLog.Write("STARTUP_READ", ex);
            return null;
        }
    }

    /// <summary>True only when the Run entry starts this exe; an entry for a moved or deleted copy reads as off.</summary>
    public static bool IsEnabled => SamePath(ExeOf(StoredEntry()), ExePath);

    /// <summary>
    /// Call once at launch. If startup is on but points at an exe that no longer exists
    /// (the portable exe was moved, or an old install folder is gone), point it at this one.
    /// An entry for another copy that still exists is left alone.
    /// </summary>
    public static void RepairIfStale()
    {
        var stored = ExeOf(StoredEntry());
        if (stored is null || SamePath(stored, ExePath)) return;
        try
        {
            if (File.Exists(stored)) return;
            SessionLog.Write($"[STARTUP] entry pointed at missing {stored}; repairing");
            SetEnabled(true);
        }
        catch (Exception ex) { SessionLog.Write("STARTUP_REPAIR", ex); }
    }

    /// <summary>Registers or removes the startup entry; logs and rethrows on failure.</summary>
    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true)
                ?? throw new InvalidOperationException("Could not open Run registry key.");
            if (enabled) key.SetValue(AppInfo.Name, EntryValue);
            else key.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
            SessionLog.Write(enabled ? "[STARTUP] enabled: " + EntryValue : "[STARTUP] disabled");
        }
        catch (Exception ex)
        {
            SessionLog.Write("STARTUP_SET", ex);
            throw;
        }
    }
}
