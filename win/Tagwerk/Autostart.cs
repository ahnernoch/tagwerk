using Microsoft.Win32;

namespace Tagwerk;

/// <summary>
/// „Mit Windows starten“. Normale exe: HKCU\…\Run (eigener Name, damit die Electron-Version ihren Eintrag behält).
/// Store-Version (STORE): StartupTask aus dem Paket – in Store-Apps landen Registry-Einträge in einer privaten Kopie und würden nicht wirken.
/// </summary>
public static class Autostart
{
#if STORE
    const string TaskId = "TagwerkStartup";
    static Windows.ApplicationModel.StartupTask? task;

    /// <summary>Zustand einmal beim Start holen (die Abfrage ist asynchron).</summary>
    public static async Task InitAsync()
    {
        try { task = await Windows.ApplicationModel.StartupTask.GetAsync(TaskId); } catch { task = null; }
    }

    public static bool Enabled => task?.State is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;

    /// <summary>„Beim Start nur das Widget“ liest App aus den Einstellungen, hidden ist hier ohne Bedeutung.</summary>
    public static async void Set(bool on, bool hidden)
    {
        try
        {
            task ??= await Windows.ApplicationModel.StartupTask.GetAsync(TaskId);
            if (on && !Enabled)
            {
                var st = await task.RequestEnableAsync();
                if (st == Windows.ApplicationModel.StartupTaskState.DisabledByUser)
                    System.Windows.MessageBox.Show(Tagwerk.Core.L.T("Autostart wurde im Task-Manager ausgeschaltet. Bitte dort unter „Autostart von Apps“ für Tagwerk wieder einschalten."), "Tagwerk");
            }
            else if (!on) task.Disable();
        }
        catch { /* nicht verfügbar */ }
    }

    /// <summary>Wurde Tagwerk von Windows beim Anmelden gestartet?</summary>
    public static bool LaunchedAtLogin()
    {
        try { return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
        catch { return false; }
    }
#else
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Tagwerk-nativ";
    static string Exe => Environment.ProcessPath ?? "";

    public static Task InitAsync() => Task.CompletedTask;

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

    public static bool LaunchedAtLogin() => false;
#endif
}
