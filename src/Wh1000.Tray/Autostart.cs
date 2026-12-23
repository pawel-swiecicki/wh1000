using Microsoft.Win32;

namespace Wh1000.Tray;

/// <summary>Uruchamianie po zalogowaniu bieżącego użytkownika (HKCU, bez uprawnień administratora).</summary>
static class Autostart
{
    const string ValueName = "Wh1000Tray";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Tu Windows zapisuje wyłączenie programu w Menedżerze zadań lub Ustawieniach.
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (!string.Equals(run?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase)) return false;
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            // Nieparzysty pierwszy bajt oznacza wpis wyłączony przez użytkownika.
            return approved?.GetValue(ValueName) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0;
        }
    }

    public static void Set(bool enabled)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) run.SetValue(ValueName, Command);
        else run.DeleteValue(ValueName, throwOnMissingValue: false);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
