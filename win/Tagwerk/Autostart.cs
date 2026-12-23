using Microsoft.Win32;

namespace Tagwerk;

/// <summary>„Mit Windows starten“ über HKCU\…\Run (eigener Name, damit die Electron-Version ihren Eintrag behält).</summary>
public static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Tagwerk-nativ";
    static string Exe => Environment.ProcessPath ?? "";

    public static bool Enabled
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(Key);
                return k?.GetValue(Name) is string v && v.Contains(Exe, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }

    public static void Set(bool on, bool hidden)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            if (on) k.SetValue(Name, $"\"{Exe}\"" + (hidden ? " --hidden" : ""));
            else k.DeleteValue(Name, false);
        }
        catch { /* z. B. durch Richtlinie gesperrt */ }
    }
}
