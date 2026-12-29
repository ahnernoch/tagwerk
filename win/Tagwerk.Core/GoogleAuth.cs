using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Tagwerk.Core;

/// <summary>
/// Google-Anmeldung für Desktop-Programme: Browser + lokale Rücksprungadresse + PKCE.
/// Liefert einen Refresh-Token; daraus holt <see cref="AccessAsync"/> jeweils für eine Stunde einen Zugangs-Token.
/// </summary>
public static class GoogleAuth
{
    public static readonly Uri CalDav = new("https://apidata.googleusercontent.com/caldav/v2/");
    const string Scope = "openid email https://www.googleapis.com/auth/calendar";
    const string TokenUrl = "https://oauth2.googleapis.com/token";

    static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Eingebauter Schlüssel (nur in offiziellen Builds, siehe Tagwerk.Core.csproj); null = jeder braucht einen eigenen.</summary>
    public static readonly GoogleApp? BuiltIn = Meta("GoogleClientId") is { } id && Meta("GoogleClientSecret") is { } secret ? new(id, secret) : null;

    static string? Meta(string key) => typeof(GoogleAuth).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;

    /// <summary>Client-ID und -Schlüssel aus der heruntergeladenen client_secret_….json.</summary>
    public static GoogleApp ParseClientJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            var c = r.TryGetProperty("installed", out var i) ? i : r.TryGetProperty("web", out var w) ? w : r;
            var id = c.GetProperty("client_id").GetString();
            var secret = c.GetProperty("client_secret").GetString();
            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(secret)) return Check(id, secret);
        }
        catch (DavException) { throw; }
        catch { /* unten */ }
        throw new DavException("Das ist keine Google-Client-Datei (client_secret_….json).");
    }

    public static GoogleApp Check(string id, string secret)
    {
        id = id.Trim(); secret = secret.Trim();
        if (!id.EndsWith(".apps.googleusercontent.com", StringComparison.OrdinalIgnoreCase) || secret.Length == 0)
            throw new DavException("Client-ID (…apps.googleusercontent.com) und Clientschlüssel eintragen");
        return new GoogleApp(id, secret);
    }

    static string Page(string msg) =>
        "<!doctype html><meta charset=\"utf-8\"><title>Tagwerk</title><body style=\"font-family:system-ui;display:grid;place-items:center;height:90vh;color:#22252b\">" +
        $"<div style=\"text-align:center\"><div style=\"font-size:40px\">📅</div><h2>{WebUtility.HtmlEncode(msg)}</h2><p>Du kannst dieses Fenster schließen und zu Tagwerk zurückkehren. / You can close this window.</p></div>";

    /// <summary>Im Browser anmelden lassen. Wirft bei Abbruch (5 Minuten Zeit).</summary>
    public static async Task<(string Email, string RefreshToken)> SignInAsync(GoogleApp app, Action<string> openBrowser, HttpClient http, CancellationToken ct = default)
    {
        var verifier = B64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = B64Url(RandomNumberGenerator.GetBytes(16));

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var redirect = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
            var q = new Dictionary<string, string>
            {
                ["client_id"] = app.ClientId, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = Scope,
                ["access_type"] = "offline", ["prompt"] = "consent", ["code_challenge"] = challenge, ["code_challenge_method"] = "S256", ["state"] = state,
            };
            openBrowser("https://accounts.google.com/o/oauth2/v2/auth?" + string.Join("&", q.Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value))));

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(timeout.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                { throw new DavException("Google-Anmeldung abgebrochen (Zeit abgelaufen)"); }
                using (client)
                {
                    var stream = client.GetStream();
                    var target = await ReadRequestTarget(stream, timeout.Token);
                    var query = ParseQuery(target);
                    if (!target.StartsWith("/?") || query.GetValueOrDefault("state") != state)
                    {
                        await Respond(stream, 404, "");
                        continue; // z. B. favicon.ico
                    }
                    if (query.TryGetValue("error", out _) || !query.TryGetValue("code", out var code))
                    {
                        await Respond(stream, 200, Page("Anmeldung abgebrochen"));
                        throw new DavException("Google-Anmeldung abgebrochen");
                    }
                    try
                    {
                        var tok = await Token(http, new()
                        {
                            ["code"] = code, ["client_id"] = app.ClientId, ["client_secret"] = app.ClientSecret, ["redirect_uri"] = redirect,
                            ["grant_type"] = "authorization_code", ["code_verifier"] = verifier,
                        }, ct);
                        var refresh = tok.TryGetProperty("refresh_token", out var rt) ? rt.GetString() : null;
                        if (string.IsNullOrEmpty(refresh)) throw new DavException("kein Refresh-Token erhalten");
                        var email = EmailOf(tok.TryGetProperty("id_token", out var it) ? it.GetString() : null)
                            ?? throw new DavException("keine E-Mail-Adresse erhalten");
                        await Respond(stream, 200, Page("Google-Kalender verbunden ✓"));
                        return (email, refresh);
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        await Respond(stream, 200, Page("Anmeldung fehlgeschlagen"));
                        throw new DavException("Google-Anmeldung fehlgeschlagen: " + e.Message);
                    }
                }
            }
        }
        finally { listener.Stop(); }
    }

    /// <summary>Zugangs-Token (1 h gültig). Abgelaufene Anmeldung → <see cref="DavException.Relogin"/>.</summary>
    public static async Task<(string Token, DateTime ExpiresUtc)> AccessAsync(GoogleApp app, string refreshToken, HttpClient http, CancellationToken ct = default)
    {
        var tok = await Token(http, new()
        {
            ["client_id"] = app.ClientId, ["client_secret"] = app.ClientSecret, ["refresh_token"] = refreshToken, ["grant_type"] = "refresh_token",
        }, ct);
        var token = tok.GetProperty("access_token").GetString()!;
        var sec = tok.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var n) ? n : 3600;
        return (token, DateTime.UtcNow.AddSeconds(sec));
    }

    static async Task<JsonElement> Token(HttpClient http, Dictionary<string, string> form, CancellationToken ct)
    {
        using var res = await http.PostAsync(TokenUrl, new FormUrlEncodedContent(form), ct);
        var text = await res.Content.ReadAsStringAsync(ct);
        JsonElement j;
        try { j = JsonDocument.Parse(text).RootElement.Clone(); }
        catch { throw new DavException($"Google antwortet mit {(int)res.StatusCode}", res.StatusCode); }
        if (!res.IsSuccessStatusCode)
        {
            var err = j.TryGetProperty("error", out var x) ? x.GetString() : null;
            if (err == "invalid_grant") throw new DavException("Google-Anmeldung abgelaufen – bitte neu anmelden", res.StatusCode) { Relogin = true };
            var desc = j.TryGetProperty("error_description", out var d) ? d.GetString() : null;
            throw new DavException("Google: " + (desc ?? err ?? ((int)res.StatusCode).ToString()), res.StatusCode);
        }
        return j;
    }

    /// <summary>E-Mail aus dem id_token (JWT, Mittelteil) – die Signatur muss hier nicht geprüft werden, er kommt direkt von Google.</summary>
    internal static string? EmailOf(string? idToken)
    {
        var parts = idToken?.Split('.');
        if (parts is not { Length: >= 2 }) return null;
        var p = parts[1].Replace('-', '+').Replace('_', '/');
        p = p.PadRight(p.Length + (4 - p.Length % 4) % 4, '=');
        try
        {
            using var doc = JsonDocument.Parse(Convert.FromBase64String(p));
            return doc.RootElement.TryGetProperty("email", out var e) ? e.GetString() : null;
        }
        catch { return null; }
    }

    static async Task<string> ReadRequestTarget(NetworkStream s, CancellationToken ct)
    {
        var buf = new byte[8192];
        int len = 0;
        while (len < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(len), ct);
            if (n == 0) break;
            len += n;
            if (Encoding.ASCII.GetString(buf, 0, len).Contains("\r\n\r\n")) break;
        }
        var first = Encoding.ASCII.GetString(buf, 0, len).Split("\r\n")[0].Split(' ');
        return first.Length >= 2 ? first[1] : "";
    }

    internal static Dictionary<string, string> ParseQuery(string target)
    {
        var d = new Dictionary<string, string>();
        int q = target.IndexOf('?');
        if (q < 0) return d;
        foreach (var part in target[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            var k = Uri.UnescapeDataString((eq < 0 ? part : part[..eq]).Replace('+', ' '));
            var v = eq < 0 ? "" : Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' '));
            d[k] = v;
        }
        return d;
    }

    static async Task Respond(NetworkStream s, int status, string html)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await s.WriteAsync(head);
        await s.WriteAsync(body);
        await s.FlushAsync();
    }
}
