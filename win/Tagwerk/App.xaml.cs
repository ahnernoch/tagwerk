using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Tagwerk.Core;

namespace Tagwerk;

public partial class App : Application
{
    public static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    public static new App Current => (App)Application.Current;

    // gemeinsam für Hauptfenster, Widget und Hinweise
    public static readonly SyncService Sync = new(new DpapiAccountStore(), new JsonSubStore());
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

        // Oberfläche vorerst deutsch (Englisch kommt in Phase 5)
        CultureInfo.DefaultThreadCurrentCulture = De;
        CultureInfo.DefaultThreadCurrentUICulture = De;
        Thread.CurrentThread.CurrentCulture = De;
        Thread.CurrentThread.CurrentUICulture = De;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(De.IetfLanguageTag)));

        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show(ex.Exception.Message, "Tagwerk – Fehler", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown; // Fenster zu = im Hintergrund weiter
        Theme.Apply(Theme.SystemIsDark());
        Prefs = UiPrefs.Load();
        Bg = new Background(Sync, Prefs);
        Bg.Remind += (ev, text) => tray?.Notify(ev.Title, text, () => ShowMain(ev));

        tray = new TrayIcon { Menu = TrayMenu };
        tray.Click += () => ShowMain();

        // Hell/Dunkel von Windows live übernehmen
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, ev) =>
        {
            if (ev.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
            Dispatcher.Invoke(() =>
            {
                var dark = Theme.SystemIsDark();
                if (dark == Theme.Dark) return;
                Theme.Apply(dark);
                main?.ThemeChanged();
                widget?.Render();
            });
        };

        bool hidden = e.Args.Contains("--hidden");
        if (!hidden) ShowMain();
        // unsichtbar gestartet: wenigstens das Widget (sonst wäre gar nichts zu sehen)
        if (Prefs.Widget || hidden) ShowWidget();
        Bg.Start();
    }

    // ---------- Fenster ----------

    /// <summary>Hauptfenster zeigen (wird beim ersten Mal erstellt), optional zu einem Termin springen.</summary>
    public static void ShowMain(CalEvent? ev = null)
    {
        if (main == null)
        {
            main = new MainWindow();
            Current.MainWindow = main;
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
        yield return Item("Kalender öffnen", () => ShowMain());
        yield return new Separator();
        yield return Item("Widget anzeigen", () => SetWidget(!Prefs.Widget), Prefs.Widget);
        yield return Item("Widget immer im Vordergrund", () =>
        {
            Prefs.WidgetOnTop = !Prefs.WidgetOnTop;
            Prefs.Save();
            if (widget != null) widget.Topmost = Prefs.WidgetOnTop;
        }, Prefs.WidgetOnTop);

        var remind = new MenuItem { Header = "Standard-Hinweis", Padding = new Thickness(28, 6, 10, 6) };
        foreach (var m in new[] { 0, 5, 10, 15, 30, 60 })
            remind.Items.Add(Item(m == 0 ? "Aus" : $"{m} min vorher", () => { Prefs.RemindMin = m; Prefs.Save(); }, Prefs.RemindMin == m));
        remind.ToolTip = "Für Termine ohne eigenen Hinweis (nicht ganztägig)";
        yield return remind;

        yield return new Separator();
        bool auto = Autostart.Enabled;
        yield return Item("Mit Windows starten", () => Autostart.Set(!auto, Prefs.StartHidden), auto);
        var startHidden = Item("Beim Start nur das Widget", () =>
        {
            Prefs.StartHidden = !Prefs.StartHidden;
            Prefs.Save();
            if (Autostart.Enabled) Autostart.Set(true, Prefs.StartHidden);
        }, Prefs.StartHidden);
        startHidden.IsEnabled = auto;
        yield return startHidden;
        yield return new Separator();
        yield return Item("Beenden", Quit);
    }
}
