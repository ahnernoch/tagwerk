using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>
/// Übernahme aus Tagwerk 1.x (Electron, %APPDATA%\Tagwerk): Abos, Widget, Hinweise, Design, Sprache,
/// eigene Kalenderfarben/-namen, ausgeblendete Kalender, Ansicht-Einstellungen, gemerkte Gäste.
/// Konten nicht (anderes Verschlüsselungsverfahren) – iCloud/Google einmal neu anmelden.
/// </summary>
public static class Migration
{
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tagwerk");
    const string Ical = "ical:";

    static T? Val<T>(JsonNode? n) where T : struct => n is JsonValue v && v.TryGetValue<T>(out var x) ? x : null;
    static double? D(this JsonNode? n) => Val<double>(n);
    static bool? B(this JsonNode? n) => Val<bool>(n);
    static string? S(this JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var x) ? x : null;

    public static bool Available => File.Exists(Path.Combine(Dir, "prefs.json")) || File.Exists(Path.Combine(Dir, "oberflaeche.json"));

    static JsonNode? Read(string name)
    {
        try { return JsonNode.Parse(File.ReadAllText(Path.Combine(Dir, name))); }
        catch { return null; }
    }

    /// <summary>
    /// fresh = Tagwerk-nativ wird zum ersten Mal benutzt: dann alles übernehmen.
    /// Sonst nur, was hier noch nicht eingestellt ist (eigene Farben/Namen, Abos, Gäste). Liefert, was übernommen wurde.
    /// </summary>
    public static List<string> Run(UiPrefs p, SyncService sync, bool fresh)
    {
        var done = new List<string>();
        var prefs = Read("prefs.json");
        if (prefs != null)
        {
            if (fresh)
            {
                if (prefs["remindMin"].D() is { } rm) p.RemindMin = (int)rm;
                if (prefs["widget"].B() is { } w) p.Widget = w;
                if (prefs["widgetOnTop"].B() is { } wt) p.WidgetOnTop = wt;
                if (prefs["startHidden"].B() is { } sh) p.StartHidden = sh;
                if (prefs["widgetBounds"] is JsonObject b)
                {
                    p.WidgetLeft = b["x"].D(); p.WidgetTop = b["y"].D();
                    p.WidgetWidth = b["width"].D(); p.WidgetHeight = b["height"].D();
                }
                if (prefs["theme"].S() is { } th && th is "system" or "light" or "dark") p.Theme = th;
                if (prefs["lang"].S() is { } lg && lg is "auto" or "de" or "en") p.Lang = lg;
                if (prefs["hiddenCals"] is JsonArray hc && p.Hidden.Count == 0)
                    p.Hidden = hc.Select(x => x.S()).OfType<string>().Where(u => !u.StartsWith(SyncService.BdayPrefix)).ToList();
                done.Add(L.T("Widget, Hinweise und Start"));
            }
            // Abos: gleiche Id behalten (dann passen ausgeblendete Kalender, Farben und Namen)
            if (prefs["subs"] is JsonArray subs)
            {
                var have = sync.Subscriptions.Select(s => s.Url.ToLowerInvariant()).ToHashSet();
                int n = 0;
                foreach (var s in subs)
                {
                    var id = s?["id"].S(); var url = s?["url"].S();
                    if (id == null || url == null || have.Contains(url.ToLowerInvariant())) continue;
                    sync.ImportSubscription(new Subscription(id, url, s?["name"].S() ?? "Abo", s?["color"].S() ?? "#1aa3b8"));
                    n++;
                }
                if (n > 0) done.Add(L.T("{0} Abo(s)", n));
            }
        }

        // Oberfläche: Kopie des Browser-Speichers (Schlüssel → JSON-Text)
        var ui = Read("oberflaeche.json");
        if (ui?["tagwerk-kalender-v2"].S() is { } stateText && JsonNode.Parse(stateText) is JsonObject state)
        {
            int n = 0;
            foreach (var c in state["calendars"] as JsonArray ?? [])
            {
                var id = c?["id"].S();
                if (id == null || !id.StartsWith(Ical)) continue;
                var url = id[Ical.Length..];
                if (url.StartsWith(SyncService.BdayPrefix)) continue; // Konto-Ids sind neu
                if (c?["colorOverride"].S() is { } col && !p.CalColors.ContainsKey(url)) { p.CalColors[url] = col; n++; }
                if (c?["nameOverride"].S() is { } nm && !p.CalNames.ContainsKey(url)) { p.CalNames[url] = nm; n++; }
                if (fresh && c?["visible"].B() == false && !p.Hidden.Contains(url)) p.Hidden.Add(url);
            }
            if (n > 0) done.Add(L.T("Kalenderfarben und -namen"));
            if (fresh && state["settings"] is JsonObject s)
            {
                if (s["workStart"].D() is { } ws) p.WorkStart = (int)ws;
                if (s["workEnd"].D() is { } we) p.WorkEnd = (int)we;
                if (s["weekNumbers"].B() is { } wn) p.WeekNumbers = wn;
                if (s["defaultAlarm"].D() is { } dav) p.DefaultAlarm = (int)dav;
                if (s["defaultCalendarId"].S() is { } dc && dc.StartsWith(Ical)) p.DefaultCalendar = dc[Ical.Length..];
                if (s["theme"].S() is { } th && th is "system" or "light" or "dark") p.Theme = th;
                done.Add(L.T("Ansicht und neue Termine"));
            }
        }
        if (ui?["tagwerk-gaeste"].S() is { } guestText)
        {
            try
            {
                var list = JsonNode.Parse(guestText) as JsonArray ?? [];
                var guests = list.Select(g => (g?["email"].S(), g?["name"].S()))
                    .Where(g => g.Item1 != null).Select(g => new Attendee(g.Item1!, g.Item2)).ToList();
                var before = p.Guests.Count;
                p.Guests = [.. p.Guests, .. guests.Where(g => !p.Guests.Any(x => x.Email.Equals(g.Email, StringComparison.OrdinalIgnoreCase)))
                    .Select(g => new Contact(g.Name ?? "", g.Email))];
                if (p.Guests.Count > before) done.Add(L.T("{0} gemerkte Gäste", p.Guests.Count - before));
            }
            catch { /* ungültig */ }
        }
        if (fresh && ui?["tagwerk-lang"].S() is { } lang && lang is "auto" or "de" or "en") p.Lang = lang;
        p.Imported = true;
        p.Save();
        return done;
    }
}
