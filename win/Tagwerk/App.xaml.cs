using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Tagwerk.Core;

namespace Tagwerk;

public partial class App : Application
{
    public static new App Current => (App)Application.Current;

    // gemeinsam für Hauptfenster, Widget und Hinweise
#if SHOTS
    public static readonly SyncService Sync = Shots.Sync();
#else
    public static readonly SyncService Sync = new(new DpapiAccountStore(), new JsonSubStore());
#endif
    public static UiPrefs Prefs { get; private set; } = null!;
    public static Background Bg { get; private set; } = null!;

    static MainWindow? main;
    static WidgetWindow? widget;
    static TrayIcon? tray;
    static Mutex? single;
    static EventWaitHandle? showSignal;
    static bool quitting;
    public static bool Quitting => quitting;

    protected override void OnStartup(StartupEventArgs e)
    {
        // nur eine Tagwerk-nativ: eine zweite holt das Fenster der ersten nach vorn
        single = new Mutex(true, @"Local\Tagwerk-nativ", out bool first);
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Tagwerk-nativ-zeigen");
        if (!first)
        {
            showSignal.Set();
            Shutdown();
            return;
        }
        new Thread(() =>
        {
            while (showSignal.WaitOne()) Dispatcher.BeginInvoke(() => ShowMain());
        }) { IsBackground = true }.Start();

#if SHOTS
        Shots.Prepare();
#endif
        // Einstellungen laden, beim ersten Mal aus Tagwerk 1.x übernehmen
        bool fresh = !UiPrefs.Exists;
        Prefs = UiPrefs.Load();
        if (!Prefs.Imported)
        {
            try { if (Migration.Available) Migration.Run(Prefs, Sync, fresh); }
            catch { /* dann eben nicht */ }
            Prefs.Imported = true;
            Prefs.Save();
        }

        // Sprache (Texte, Datumsformate, Datumsfelder)
        L.Init(Prefs.Lang);
        var c = L.Culture;
        CultureInfo.DefaultThreadCurrentCulture = c;
        CultureInfo.DefaultThreadCurrentUICulture = c;
        Thread.CurrentThread.CurrentCulture = c;
        Thread.CurrentThread.CurrentUICulture = c;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(c.IetfLanguageTag)));

        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show(L.Err(ex.Exception.Message), L.T("Tagwerk – Fehler"), MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown; // Fenster zu = im Hintergrund weiter
        Theme.Apply(WantDark());
        Bg = new Background(Sync, Prefs);
        Bg.Remind += (ev, text) => tray?.Notify(ev.Title, text, () => ShowMain(ev));
        Bg.Relogin += a => tray?.Notify(L.T("Google-Kalender neu anmelden"),
            L.T("{0}: Anmeldung abgelaufen – klicken und „Neu anmelden“ wählen.", a.Label), () => ShowSettings());

        tray = new TrayIcon { Menu = TrayMenu };
        tray.Click += () => ShowMain();

        // Hell/Dunkel von Windows live übernehmen
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, ev) =>
        {
            if (ev.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
            Dispatcher.Invoke(ApplyTheme);
        };

        _ = Autostart.InitAsync();
        // Store-Version: von Windows beim Anmelden gestartet → wie --hidden, falls „nur Widget“ eingestellt
        bool hidden = e.Args.Contains("--hidden") || (Autostart.LaunchedAtLogin() && Prefs.StartHidden);
        if (!hidden) ShowMain();
        // unsichtbar gestartet: wenigstens das Widget (sonst wäre gar nichts zu sehen)
        if (Prefs.Widget || hidden) ShowWidget();
        Bg.Start();
#if SHOTS
        Shots.Run(main!, widget!);
#endif
        // nur Widget: nach dem ersten Abgleich Speicher aufräumen
        if (hidden) new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(20), System.Windows.Threading.DispatcherPriority.ApplicationIdle,
            (t, _) => { ((System.Windows.Threading.DispatcherTimer)t!).Stop(); Trim(); }, Dispatcher).Start();
    }

    /// <summary>Dunkel: fest eingestellt oder wie Windows.</summary>
    static bool WantDark() => Prefs.Theme switch { "dark" => true, "light" => false, _ => Theme.SystemIsDark() };

    /// <summary>Design neu anwenden (Windows hat gewechselt oder Einstellung geändert).</summary>
    public static void ApplyTheme()
    {
        var dark = WantDark();
        if (dark == Theme.Dark) return;
        Theme.Apply(dark);
        main?.ThemeChanged();
        widget?.Render();
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

    /// <summary>
    /// Speicher aufräumen, wenn nur noch Widget und Hinweise laufen: Müll einsammeln und den Arbeitsspeicher an Windows zurückgeben
    /// (was danach gebraucht wird, holt Windows sofort wieder).
    /// </summary>
    public static void Trim()
    {
        if (main != null) return;
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect();
        try { SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, -1, -1); } catch { }
    }

    /// <summary>Tagwerk neu starten (z. B. nach dem Sprachwechsel).</summary>
    public static void Restart()
    {
        var exe = Environment.ProcessPath;
        if (exe == null) return;
        // Einzelinstanz freigeben, sonst holt der neue Start nur das alte Fenster nach vorn
        single?.ReleaseMutex();
        single?.Dispose();
        single = null;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false });
        Quit();
    }

    // ---------- Fenster ----------

    static SettingsWindow? settings;

    /// <summary>Einstellungen öffnen (tab: konten, allgemein).</summary>
    public static void ShowSettings(string tab = "konten")
    {
        ShowMain();
        if (settings != null) { settings.Activate(); settings.Show(tab); return; }
        settings = new SettingsWindow(tab) { Owner = main };
        settings.Closed += (_, _) => settings = null;
        settings.Show();
    }

    /// <summary>Konten, Kalender oder Einstellungen haben sich geändert: Hauptfenster und Widget auffrischen.</summary>
    public static void SettingsChanged(bool reload = false)
    {
        main?.SettingsChanged(reload);
        widget?.Render();
        if (reload) DataChanged();
    }

    public static void SetWidgetOnTop(bool on)
    {
        Prefs.WidgetOnTop = on;
        Prefs.Save();
        if (widget != null) widget.Topmost = on;
    }

    /// <summary>Hauptfenster zeigen (wird beim ersten Mal erstellt), optional zu einem Termin springen.</summary>
    public static void ShowMain(CalEvent? ev = null)
    {
        if (main == null)
        {
            main = new MainWindow();
            Current.MainWindow = main;
            main.Closed += (_, _) =>
            {
                main = null;
                Current.MainWindow = null;
                if (!quitting) Current.Dispatcher.BeginInvoke(Trim, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            };
        }
        if (!main.IsVisible) main.Show();
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        main.Activate();
        if (ev != null) main.GoTo(ev);
    }

    static void ShowWidget()
    {
        if (widget != null) { widget.Show(); return; }
        widget = new WidgetWindow();
        widget.Closed += (_, _) => widget = null;
        widget.Show();
    }

    public static void SetWidget(bool on)
    {
        Prefs.Widget = on;
        Prefs.Save();
        if (on) ShowWidget();
        else widget?.Close();
    }

    /// <summary>Termine oder Kalender haben sich geändert (im Hauptfenster bearbeitet, angemeldet …).</summary>
    public static void DataChanged() => _ = Bg.Refresh();

    public static void Quit()
    {
        quitting = true;
        main?.Close();
        widget?.Close();
        tray?.Dispose();
        tray = null;
        Current.Shutdown();
    }

    /// <summary>Windows fährt herunter oder meldet ab: Fensterlage noch sichern.</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        main?.SavePlacement();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        tray?.Dispose();
        base.OnExit(e);
    }

    // ---------- Menü im Infobereich ----------

    static MenuItem Item(string text, Action act, bool? check = null)
    {
        var m = new MenuItem { Header = text, IsCheckable = check != null, IsChecked = check == true };
        if (check == null) m.Padding = new Thickness(28, 6, 10, 6); // bündig mit den Häkchen-Einträgen
        m.Click += (_, _) => act();
        return m;
    }

    static IEnumerable<object> TrayMenu()
    {
        yield return Item(L.T("Kalender öffnen"), () => ShowMain());
        yield return Item(L.T("Einstellungen …"), () => ShowSettings("allgemein"));
        yield return new Separator();
        yield return Item(L.T("Widget anzeigen"), () => SetWidget(!Prefs.Widget), Prefs.Widget);
        yield return Item(L.T("Widget immer im Vordergrund"), () => SetWidgetOnTop(!Prefs.WidgetOnTop), Prefs.WidgetOnTop);

        var remind = new MenuItem { Header = L.T("Standard-Hinweis"), Padding = new Thickness(28, 6, 10, 6) };
        foreach (var m in RemindChoices)
            remind.Items.Add(Item(RemindLabel(m), () => { Prefs.RemindMin = m; Prefs.Save(); }, Prefs.RemindMin == m));
        remind.ToolTip = L.T("Für Termine ohne eigenen Hinweis (nicht ganztägig)");
        yield return remind;

        yield return new Separator();
        bool auto = Autostart.Enabled;
        yield return Item(L.T("Mit Windows starten"), () => SetAutostart(!auto), auto);
        var startHidden = Item(L.T("Beim Start nur das Widget"), () => SetStartHidden(!Prefs.StartHidden), Prefs.StartHidden);
        startHidden.IsEnabled = auto;
        yield return startHidden;
        yield return new Separator();
        yield return Item(L.T("Beenden"), Quit);
    }

    public static readonly int[] RemindChoices = [0, 5, 10, 15, 30, 60, 1440];
    public static string RemindLabel(int m) => m == 0 ? L.T("Aus") : m == 1440 ? L.T("1 Tag vorher") : m == 60 ? L.T("1 Stunde vorher") : L.T("{0} Minuten vorher", m);

    public static void SetAutostart(bool on) => Autostart.Set(on, Prefs.StartHidden);

    public static void SetStartHidden(bool on)
    {
        Prefs.StartHidden = on;
        Prefs.Save();
        if (Autostart.Enabled) Autostart.Set(true, Prefs.StartHidden);
    }
}
