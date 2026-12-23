using System.Windows.Threading;
using Microsoft.Win32;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>
/// Läuft auch ohne Hauptfenster: lädt die Termine der nächsten 8 Tage (für Widget und Hinweise)
/// und meldet fällige Hinweise.
/// </summary>
public sealed class Background
{
    readonly SyncService sync;
    readonly UiPrefs prefs;
    readonly DispatcherTimer fetchTimer = new() { Interval = TimeSpan.FromMinutes(3) };
    readonly DispatcherTimer checkTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    readonly HashSet<string> notified = [];
    bool busy, again;

    public List<CalEvent> Upcoming { get; private set; } = [];
    /// <summary>Letzter Abruf ging schief (alter Stand bleibt).</summary>
    public bool Failed { get; private set; }
    public bool Loaded { get; private set; }
    /// <summary>Neue Termine oder andere Kalender-Einstellungen → Widget neu zeichnen.</summary>
    public event Action? Changed;
    /// <summary>Fälliger Hinweis: Termin, Text.</summary>
    public event Action<CalEvent, string>? Remind;
    /// <summary>Google-Anmeldung abgelaufen (höchstens einmal in 20 Stunden je Konto).</summary>
    public event Action<Account>? Relogin;
    readonly Dictionary<string, DateTime> reloginSaid = new();

    public Background(SyncService sync, UiPrefs prefs)
    {
        this.sync = sync;
        this.prefs = prefs;
        fetchTimer.Tick += (_, _) => _ = Refresh();
        checkTimer.Tick += (_, _) => Check();
        // nach dem Standby gleich neu laden
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == PowerModes.Resume) App.Current.Dispatcher.BeginInvoke(async () => { await Task.Delay(5000); await Refresh(); });
        };
    }

    public void Start()
    {
        fetchTimer.Start();
        checkTimer.Start();
        _ = Refresh();
    }

    /// <summary>Nur neu zeichnen (z. B. Farbe oder Sichtbarkeit eines Kalenders geändert).</summary>
    public void Redraw() => Changed?.Invoke();

    public async Task Refresh()
    {
        if (busy) { again = true; return; }
        busy = true;
        try
        {
            do
            {
                again = false;
                if (!sync.HasSources) { Upcoming = []; Failed = false; }
                else
                {
                    try
                    {
                        if (sync.Calendars.Count == 0) await sync.LoadCalendarsAsync();
                        Upcoming = await sync.LoadEventsAsync(DateTime.Today, DateTime.Today.AddDays(8));
                        Failed = false;
                    }
                    catch { Failed = true; }
                }
                Loaded = true;
                foreach (var a in sync.Accounts.Where(a => sync.Relogin.Contains(a.Id)))
                    if (!reloginSaid.TryGetValue(a.Id, out var t) || DateTime.Now - t > TimeSpan.FromHours(20))
                    {
                        reloginSaid[a.Id] = DateTime.Now;
                        Relogin?.Invoke(a);
                    }
                Changed?.Invoke();
                Check();
            } while (again);
        }
        finally { busy = false; }
    }

    void Check()
    {
        var now = DateTime.Now;
        foreach (var d in Reminders.Find(Upcoming, now, prefs.RemindMin, prefs.Hidden.ToHashSet(), notified))
            Remind?.Invoke(d.Event, Reminders.Body(d.Event, now, L.Culture));
    }
}
