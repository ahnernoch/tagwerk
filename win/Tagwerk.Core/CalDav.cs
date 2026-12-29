using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;

namespace Tagwerk.Core;

public sealed class DavException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
    public bool Conflict => Status == HttpStatusCode.PreconditionFailed;
    /// <summary>Google-Anmeldung abgelaufen: Konto muss neu angemeldet werden.</summary>
    public bool Relogin { get; init; }
}

/// <summary>Ein Kalenderobjekt (.ics) vom Server.</summary>
public sealed record DavObject(string Url, string Etag, string Data);

/// <summary>Schlanker CalDAV-Client (PROPFIND/REPORT) mit Basic-Anmeldung.</summary>
public sealed class CalDavClient
{
    public static readonly Uri ICloud = new("https://caldav.icloud.com/");

    static readonly XNamespace D = "DAV:";
    static readonly XNamespace C = "urn:ietf:params:xml:ns:caldav";
    static readonly XNamespace CS = "http://calendarserver.org/ns/";
    static readonly XNamespace A = "http://apple.com/ns/ical/";

    readonly HttpClient http;
    readonly Func<CancellationToken, Task<string>> auth;
    readonly Uri server;
    Uri? home;

    /// <summary>Name für Kalender ohne Namen.</summary>
    public string DefaultName { get; init; } = "iCloud";
    /// <summary>Hauptkalender (Google): wird ergänzt, wenn er in der Liste des Servers fehlt.</summary>
    public Uri? Primary { get; init; }
    /// <summary>Warum der Hauptkalender nicht ergänzt werden konnte (null = alles gut).</summary>
    public string? PrimaryError { get; private set; }
    public string UnauthorizedMessage { get; init; } = "Anmeldung fehlgeschlagen – Apple-ID oder app-spezifisches Passwort falsch?";

    public CalDavClient(HttpClient http, string user, string pass, Uri? server = null)
        : this(http, Basic(user, pass), server ?? ICloud) { }

    /// <summary>Mit eigener Anmeldung (z. B. Google: „Bearer …“, wird bei jeder Anfrage geholt).</summary>
    public CalDavClient(HttpClient http, Func<CancellationToken, Task<string>> auth, Uri server)
    {
        this.http = http;
        this.auth = auth;
        this.server = server;
    }

    static Func<CancellationToken, Task<string>> Basic(string user, string pass)
    {
        var h = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + pass));
        return _ => Task.FromResult(h);
    }

    /// <summary>HttpClient ohne automatische Weiterleitung (sonst fällt die Anmeldung beim Hostwechsel weg).</summary>
    public static HttpClient CreateHttp() => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
    })
    { Timeout = TimeSpan.FromSeconds(60) };

    async Task<(HttpResponseMessage res, Uri url)> Send(string method, Uri url, string? body, int depth, CancellationToken ct,
        string contentType = "application/xml", (string name, string value)[]? headers = null, bool allow404 = false)
    {
        for (int hop = 0; hop < 5; hop++)
        {
            var req = new HttpRequestMessage(new HttpMethod(method), url);
            req.Headers.TryAddWithoutValidation("Authorization", await auth(ct));
            req.Headers.UserAgent.ParseAdd("Tagwerk/2.0");
            if (method is "PROPFIND" or "REPORT") req.Headers.Add("Depth", depth.ToString());
            foreach (var (n, v) in headers ?? []) req.Headers.TryAddWithoutValidation(n, v);
            if (body != null) req.Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue(contentType) { CharSet = "utf-8" });
            var res = await http.SendAsync(req, ct);
            if ((int)res.StatusCode is >= 300 and < 400 && res.Headers.Location is { } loc)
            {
                url = loc.IsAbsoluteUri ? loc : new Uri(url, loc);
                res.Dispose();
                continue;
            }
            if (res.StatusCode == HttpStatusCode.Unauthorized)
                throw new DavException(UnauthorizedMessage, res.StatusCode);
            if (res.StatusCode == HttpStatusCode.PreconditionFailed)
                throw new DavException("Der Termin wurde inzwischen woanders geändert. Bitte neu laden und noch einmal versuchen.", res.StatusCode);
            if (allow404 && res.StatusCode == HttpStatusCode.NotFound) return (res, url);
            if (!res.IsSuccessStatusCode)
                throw new DavException($"Server antwortet mit {(int)res.StatusCode}", res.StatusCode);
            return (res, url);
        }
        throw new DavException("Zu viele Weiterleitungen");
    }

    async Task<(XDocument doc, Uri url)> Xml(string method, Uri url, string body, int depth, CancellationToken ct)
    {
        var (res, final) = await Send(method, url, body, depth, ct);
        using (res)
        {
            var text = await res.Content.ReadAsStringAsync(ct);
            return (XDocument.Parse(text), final);
        }
    }

    static string? Href(XElement? e) => e?.Element(D + "href")?.Value.Trim();

    /// <summary>Adresse der Kalender-Sammlung (calendar-home-set) ermitteln.</summary>
    public async Task<Uri> HomeAsync(CancellationToken ct = default)
    {
        if (home != null) return home;
        var (doc, url) = await Xml("PROPFIND", server,
            """<d:propfind xmlns:d="DAV:"><d:prop><d:current-user-principal/></d:prop></d:propfind>""", 0, ct);
        var principal = Href(doc.Descendants(D + "current-user-principal").FirstOrDefault())
            ?? throw new DavException("Server liefert kein Benutzerkonto (current-user-principal)");
        var pUrl = new Uri(url, principal);
        var (doc2, url2) = await Xml("PROPFIND", pUrl,
            """<d:propfind xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop><c:calendar-home-set/></d:prop></d:propfind>""", 0, ct);
        var h = Href(doc2.Descendants(C + "calendar-home-set").FirstOrDefault())
            ?? throw new DavException("Server liefert keine Kalender-Sammlung (calendar-home-set)");
        home = new Uri(url2, h);
        return home;
    }

    /// <summary>Alle Kalender mit Terminen (VEVENT).</summary>
    public async Task<List<(string Url, string Name, string? Color, string? CTag)>> CalendarsAsync(CancellationToken ct = default)
    {
        const string props =
            """
            <d:propfind xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav" xmlns:cs="http://calendarserver.org/ns/" xmlns:a="http://apple.com/ns/ical/">
              <d:prop><d:resourcetype/><d:displayname/><a:calendar-color/><cs:getctag/><c:supported-calendar-component-set/></d:prop>
            </d:propfind>
            """;
        var h = await HomeAsync(ct);
        var (doc, url) = await Xml("PROPFIND", h, props, 1, ct);
        var list = ParseCalendars(doc, url, DefaultName);
        PrimaryError = null;
        if (Primary != null && !list.Any(c => SameCalendar(c.Url, Primary.AbsoluteUri)))
        {
            // direkt nach dem Hauptkalender fragen; klappt das nicht, bleiben die anderen Kalender trotzdem da
            try
            {
                var (d, u) = await Xml("PROPFIND", Primary, props, 0, ct);
                var main = ParseCalendars(d, u, DefaultName);
                if (main.Count > 0) list.Insert(0, main[0]);
                else PrimaryError = "Google liefert den Hauptkalender nicht";
            }
            catch (DavException e) when (!e.Relogin) { PrimaryError = "Google-Hauptkalender: " + e.Message; }
        }
        return list;
    }

    /// <summary>Gleiche Kalenderadresse? (%40 = @, Groß/Klein, Schrägstrich am Ende, googlemail.com = gmail.com)</summary>
    internal static bool SameCalendar(string a, string b)
    {
        static string N(string u) => Uri.UnescapeDataString(u).TrimEnd('/').ToLowerInvariant().Replace("@googlemail.com", "@gmail.com");
        return N(a) == N(b);
    }

    /// <summary>Eigene Kalenderadressen (calendar-user-address-set, ohne „mailto:“).</summary>
    public async Task<List<string>> AddressesAsync(CancellationToken ct = default)
    {
        var (doc, url) = await Xml("PROPFIND", server,
            """<d:propfind xmlns:d="DAV:"><d:prop><d:current-user-principal/></d:prop></d:propfind>""", 0, ct);
        var principal = Href(doc.Descendants(D + "current-user-principal").FirstOrDefault());
        if (principal == null) return [];
        var (doc2, _) = await Xml("PROPFIND", new Uri(url, principal),
            """<d:propfind xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop><c:calendar-user-address-set/></d:prop></d:propfind>""", 0, ct);
        return doc2.Descendants(C + "calendar-user-address-set").Elements(D + "href").Select(h => h.Value.Trim())
            .Where(h => h.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)).Select(h => h[7..].Trim()).ToList();
    }

    internal static List<(string Url, string Name, string? Color, string? CTag)> ParseCalendars(XDocument doc, Uri baseUrl, string defaultName = "iCloud")
    {
        var list = new List<(string, string, string?, string?)>();
        foreach (var r in doc.Descendants(D + "response"))
        {
            var href = r.Element(D + "href")?.Value.Trim();
            if (href == null) continue;
            // nur Eigenschaften mit Status 200
            var props = r.Elements(D + "propstat")
                .Where(ps => (ps.Element(D + "status")?.Value ?? "200").Contains(" 200"))
                .Select(ps => ps.Element(D + "prop")).Where(p => p != null).ToList();
            XElement? P(XName n) => props.Select(p => p!.Element(n)).FirstOrDefault(e => e != null);
            if (P(D + "resourcetype")?.Element(C + "calendar") == null) continue;
            var comps = P(C + "supported-calendar-component-set")?.Elements(C + "comp").Select(c => (string?)c.Attribute("name")).ToList();
            if (comps is { Count: > 0 } && !comps.Contains("VEVENT")) continue;
            var color = P(A + "calendar-color")?.Value.Trim();
            if (color is { Length: >= 7 } && color[0] == '#') color = color[..7]; else color = null;
            var name = P(D + "displayname")?.Value.Trim();
            list.Add((new Uri(baseUrl, href).AbsoluteUri, string.IsNullOrEmpty(name) ? defaultName : name, color, P(CS + "getctag")?.Value.Trim()));
        }
        return list;
    }

    static string Utc(DateTime t) => t.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'");

    /// <summary>Termine eines Kalenders im Zeitraum (Server filtert, Serien kommen ganz).</summary>
    public async Task<List<DavObject>> EventsAsync(string calendarUrl, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var body = $"""
            <c:calendar-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
              <d:prop><d:getetag/><c:calendar-data/></d:prop>
              <c:filter><c:comp-filter name="VCALENDAR"><c:comp-filter name="VEVENT">
                <c:time-range start="{Utc(from)}" end="{Utc(to)}"/>
              </c:comp-filter></c:comp-filter></c:filter>
            </c:calendar-query>
            """;
        var (doc, url) = await Xml("REPORT", new Uri(calendarUrl), body, 1, ct);
        return ParseObjects(doc, url);
    }

    static string? Etag(HttpResponseMessage res) =>
        res.Headers.ETag?.ToString() ?? (res.Headers.TryGetValues("ETag", out var v) ? v.FirstOrDefault() : null);

    /// <summary>Ein Kalenderobjekt direkt holen (null = nicht mehr vorhanden).</summary>
    public async Task<DavObject?> GetAsync(string url, CancellationToken ct = default)
    {
        var (res, _) = await Send("GET", new Uri(url), null, 0, ct, allow404: true);
        using (res)
        {
            if (res.StatusCode == HttpStatusCode.NotFound) return null;
            return new DavObject(url, Etag(res) ?? "", await res.Content.ReadAsStringAsync(ct));
        }
    }

    /// <summary>Kalenderobjekt schreiben. etag = null: nur neu anlegen (If-None-Match), sonst nur, wenn unverändert (If-Match).</summary>
    public async Task<string?> PutAsync(string url, string ics, string? etag, CancellationToken ct = default)
    {
        (string, string)[] h = string.IsNullOrEmpty(etag) ? [("If-None-Match", "*")] : [("If-Match", etag)];
        var (res, _) = await Send("PUT", new Uri(url), ics, 0, ct, "text/calendar", h);
        using (res) return Etag(res);
    }

    /// <summary>Kalenderobjekt löschen (schon weg = auch gut).</summary>
    public async Task DeleteAsync(string url, string? etag, CancellationToken ct = default)
    {
        (string, string)[] h = string.IsNullOrEmpty(etag) ? [] : [("If-Match", etag)];
        var (res, _) = await Send("DELETE", new Uri(url), null, 0, ct, headers: h, allow404: true);
        res.Dispose();
    }

    // ---------- CardDAV (Kontakte, nur lesen) ----------

    public static readonly Uri ICloudContacts = new("https://contacts.icloud.com/");

    /// <summary>Alle vCards aller Adressbücher (Server = Kontakte-Server).</summary>
    public async Task<List<string>> CardsAsync(CancellationToken ct = default)
    {
        XNamespace CARD = "urn:ietf:params:xml:ns:carddav";
        var (doc, url) = await Xml("PROPFIND", server,
            """<d:propfind xmlns:d="DAV:"><d:prop><d:current-user-principal/></d:prop></d:propfind>""", 0, ct);
        var principal = Href(doc.Descendants(D + "current-user-principal").FirstOrDefault())
            ?? throw new DavException("Kontakte: kein Benutzer gefunden");
        var pUrl = new Uri(url, principal);
        var (doc2, url2) = await Xml("PROPFIND", pUrl,
            """<d:propfind xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav"><d:prop><card:addressbook-home-set/></d:prop></d:propfind>""", 0, ct);
        var h = Href(doc2.Descendants(CARD + "addressbook-home-set").FirstOrDefault())
            ?? throw new DavException("Kontakte: kein Adressbuch gefunden");
        var hUrl = new Uri(url2, h);
        var (doc3, url3) = await Xml("PROPFIND", hUrl, """<d:propfind xmlns:d="DAV:"><d:prop><d:resourcetype/></d:prop></d:propfind>""", 1, ct);
        var books = doc3.Descendants(D + "response")
            .Where(r => r.Descendants(CARD + "addressbook").Any())
            .Select(r => r.Element(D + "href")?.Value.Trim()).Where(x => x != null)
            .Select(x => new Uri(url3, x!)).ToList();
        var all = new List<string>();
        foreach (var book in books)
        {
            var (q, _) = await Xml("REPORT", book,
                """<card:addressbook-query xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav"><d:prop><d:getetag/><card:address-data/></d:prop></card:addressbook-query>""", 1, ct);
            all.AddRange(q.Descendants(CARD + "address-data").Select(e => e.Value).Where(v => !string.IsNullOrWhiteSpace(v)));
        }
        return all;
    }

    internal static List<DavObject> ParseObjects(XDocument doc, Uri baseUrl)
    {
        var list = new List<DavObject>();
        foreach (var r in doc.Descendants(D + "response"))
        {
            var href = r.Element(D + "href")?.Value.Trim();
            var data = r.Descendants(C + "calendar-data").FirstOrDefault()?.Value;
            if (href == null || string.IsNullOrWhiteSpace(data)) continue;
            var etag = r.Descendants(D + "getetag").FirstOrDefault()?.Value.Trim() ?? "";
            list.Add(new DavObject(new Uri(baseUrl, href).AbsoluteUri, etag, data));
        }
        return list;
    }
}
