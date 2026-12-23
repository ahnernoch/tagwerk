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

    public void Save(List<Account> accounts)
    {
        var raw = JsonSerializer.SerializeToUtf8Bytes(accounts);
        var tmp = path + ".tmp";
        System.IO.File.WriteAllBytes(tmp, ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser));
        System.IO.File.Move(tmp, path, true);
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

    static string PathOf => Paths.File("oberflaeche.json");

    public static UiPrefs Load()
    {
        try { return JsonSerializer.Deserialize<UiPrefs>(System.IO.File.ReadAllText(PathOf)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        try { System.IO.File.WriteAllText(PathOf, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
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
