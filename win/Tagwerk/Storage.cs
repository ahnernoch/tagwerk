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
