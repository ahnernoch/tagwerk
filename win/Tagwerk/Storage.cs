using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tagwerk.Core;

namespace Tagwerk;

public static class Paths
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tagwerk-nativ");
    public static string File(string name) { Directory.CreateDirectory(Dir); return Path.Combine(Dir, name); }
}

/// <summary>Konten verschlüsselt mit DPAPI (nur dieser Windows-Benutzer kann sie lesen).</summary>
public sealed class DpapiAccountStore : IAccountStore
{
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Tagwerk-nativ/konten");
    readonly string path = Paths.File("konten.bin");

    public List<Account> Load()
    {
        try
        {
            if (!System.IO.File.Exists(path)) return [];
            var raw = ProtectedData.Unprotect(System.IO.File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<List<Account>>(raw) ?? [];
        }
        catch { return []; }
    }

    public void Save(List<Account> accounts) => Write(path, JsonSerializer.SerializeToUtf8Bytes(accounts));

    static void Write(string file, byte[] raw)
    {
        var tmp = file + ".tmp";
        System.IO.File.WriteAllBytes(tmp, ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser));
        System.IO.File.Move(tmp, file, true);
    }

    // ---------- Google-Schlüssel (eigene Datei, gleich verschlüsselt) ----------
    readonly string googlePath = Paths.File("google.bin");

    public GoogleApp? LoadGoogleApp()
    {
        try
        {
            if (!System.IO.File.Exists(googlePath)) return null;
            return JsonSerializer.Deserialize<GoogleApp>(ProtectedData.Unprotect(System.IO.File.ReadAllBytes(googlePath), Entropy, DataProtectionScope.CurrentUser));
        }
        catch { return null; }
    }

    public void SaveGoogleApp(GoogleApp? app)
    {
        if (app == null) { try { System.IO.File.Delete(googlePath); } catch { } return; }
        Write(googlePath, JsonSerializer.SerializeToUtf8Bytes(app));
    }
}

/// <summary>Oberflächen-Einstellungen (Fenster, ausgeblendete Kalender).</summary>
public sealed class UiPrefs
{
    public List<string> Hidden { get; set; } = [];
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
    public bool Maximized { get; set; }
    /// <summary>Zuletzt benutzter Kalender für neue Termine.</summary>
    public string? DefaultCalendar { get; set; }
    /// <summary>Ansicht: Day, ThreeDay, Week, Month.</summary>
    public string View { get; set; } = "Week";
    /// <summary>Eigene Namen/Farben je Kalender-URL (nur in Tagwerk, ändert nichts in iCloud).</summary>
    public Dictionary<string, string> CalNames { get; set; } = new();
    public Dictionary<string, string> CalColors { get; set; } = new();

    // ---------- Hintergrund (Phase 4) ----------
    /// <summary>Standard-Hinweis in Minuten für Termine ohne eigene Hinweise (0 = aus).</summary>
    public int RemindMin { get; set; } = 10;
    public bool Widget { get; set; } = true;
    public bool WidgetOnTop { get; set; }
    public double? WidgetLeft { get; set; }
    public double? WidgetTop { get; set; }
    public double? WidgetWidth { get; set; }
    public double? WidgetHeight { get; set; }
    /// <summary>Beim Windows-Start nur das Widget zeigen (Fenster bleibt zu).</summary>
    public bool StartHidden { get; set; } = true;

    // ---------- Einstellungen (Phase 5) ----------
    /// <summary>Sprache: auto (wie Windows), de, en – gilt nach Neustart.</summary>
    public string Lang { get; set; } = "auto";
    /// <summary>Design: system, light, dark.</summary>
    public string Theme { get; set; } = "system";
    /// <summary>Hervorgehobene Tageszeit (Woche/Tag).</summary>
    public int WorkStart { get; set; } = 8;
    public int WorkEnd { get; set; } = 18;
    /// <summary>Kalenderwochen in der Monatsansicht.</summary>
    public bool WeekNumbers { get; set; }
    /// <summary>Erinnerung für neue Termine (Minuten vorher, null = ohne).</summary>
    public int? DefaultAlarm { get; set; }
    /// <summary>Zuletzt eingeladene Personen (Vorschläge, neueste zuerst).</summary>
    public List<Contact> Guests { get; set; } = [];
    /// <summary>Einstellungen aus Tagwerk 1.x (Electron) wurden übernommen.</summary>
    public bool Imported { get; set; }

    /// <summary>Gäste merken (neueste zuerst, höchstens 300).</summary>
    public void Remember(IEnumerable<Attendee> list)
    {
        var add = list.Select(a => new Contact(a.Name ?? "", a.Email)).ToList();
        var keys = add.Select(a => a.Email.ToLowerInvariant()).ToHashSet();
        Guests = [.. add, .. Guests.Where(g => !keys.Contains(g.Email.ToLowerInvariant()))];
        if (Guests.Count > 300) Guests = Guests[..300];
    }

    public static bool Exists => System.IO.File.Exists(Paths.File("oberflaeche.json"));

    static string PathOf => Paths.File("oberflaeche.json");

    public static UiPrefs Load()
    {
        try { return JsonSerializer.Deserialize<UiPrefs>(System.IO.File.ReadAllText(PathOf)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        try
        {
            // erst daneben schreiben, dann ersetzen: ein Abbruch (Herunterfahren) lässt die alte Datei heil
            var tmp = PathOf + ".tmp";
            System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            System.IO.File.Move(tmp, PathOf, true);
        }
        catch { /* nicht schlimm */ }
    }
}

/// <summary>Abos (Links, Name, Farbe) – keine Geheimnisse, darum einfache JSON-Datei.</summary>
public sealed class JsonSubStore : ISubStore
{
    static string PathOf => Paths.File("abos.json");

    public List<Subscription> Load()
    {
        try { return JsonSerializer.Deserialize<List<Subscription>>(System.IO.File.ReadAllText(PathOf)) ?? []; }
        catch { return []; }
    }

    public void Save(List<Subscription> subs) =>
        System.IO.File.WriteAllText(PathOf, JsonSerializer.Serialize(subs, new JsonSerializerOptions { WriteIndented = true }));
}
