namespace Tagwerk.Core;

/// <summary>Speicher für Konten (Windows: DPAPI-verschlüsselte Datei).</summary>
public interface IAccountStore
{
    List<Account> Load();
    void Save(List<Account> accounts);
}

/// <summary>Speicher für Abos (keine Geheimnisse, einfache Datei).</summary>
public interface ISubStore
{
    List<Subscription> Load();
    void Save(List<Subscription> subs);
}

public sealed class MemSubStore : ISubStore
{
    List<Subscription> subs = [];
    public List<Subscription> Load() => [.. subs];
    public void Save(List<Subscription> s) => subs = [.. s];
}

/// <summary>Lädt und schreibt Kalender und Termine aller Konten, dazu Abos und Geburtstage (nur lesen).</summary>
public sealed class SyncService(IAccountStore store, ISubStore? subStore = null, HttpClient? http = null, Uri? server = null, Uri? contactsServer = null)
{
    public const string BdayPrefix = "bday:", SubPrefix = "sub:";

    readonly HttpClient http = http ?? CalDavClient.CreateHttp();
    readonly ISubStore subStore = subStore ?? new MemSubStore();
    readonly Dictionary<string, CalDavClient> clients = new();
    List<Account> accounts = store.Load();
    List<Subscription>? subs;

    public IReadOnlyList<Account> Accounts => accounts;
    public IReadOnlyList<Subscription> Subscriptions => subs ??= this.subStore.Load();
    public Dictionary<string, string> Errors { get; } = new();
    public List<CalendarInfo> Calendars { get; private set; } = [];
    public bool HasSources => accounts.Count > 0 || Subscriptions.Count > 0;

    CalDavClient Client(Account a)
    {
        if (!clients.TryGetValue(a.Id, out var c))
            clients[a.Id] = c = new CalDavClient(http, a.User, a.Pass, server);
        return c;
    }

    /// <summary>iCloud-Konto prüfen und speichern. Wirft bei falschen Zugangsdaten.</summary>
    public async Task AddICloudAsync(string user, string pass, CancellationToken ct = default)
    {
        user = user.Trim();
        pass = new string(pass.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (user.Length == 0 || pass.Length == 0) throw new DavException("Apple-ID und Passwort eingeben");
        var acc = new Account(Guid.NewGuid().ToString("N")[..8], "icloud", user, pass);
        await Client(acc).CalendarsAsync(ct); // wirft bei falscher Anmeldung
        accounts = [.. accounts.Where(a => !(a.Kind == "icloud" && a.User.Equals(user, StringComparison.OrdinalIgnoreCase))), acc];
        store.Save(accounts);
    }

    public void RemoveAccount(string id)
    {
        accounts = accounts.Where(a => a.Id != id).ToList();
        clients.Remove(id);
        cards.Remove(id);
        Errors.Remove(id);
        Calendars = Calendars.Where(c => c.AccountId != id).ToList();
        store.Save(accounts);
    }

    // ---------- Geburtstage ----------
    readonly Dictionary<string, (DateTime at, List<Birthday>? list)> cards = new();

    async Task<List<Birthday>?> BirthdaysOf(Account a, bool force, CancellationToken ct)
    {
        if (a.Kind != "icloud") return null;
        if (cards.TryGetValue(a.Id, out var hit) && !force && DateTime.UtcNow - hit.at < (hit.list != null ? TimeSpan.FromHours(6) : TimeSpan.FromMinutes(30)))
            return hit.list;
        try
        {
            var c = new CalDavClient(http, a.User, a.Pass, contactsServer ?? CalDavClient.ICloudContacts);
            var list = Birthdays.Parse(await c.CardsAsync(ct));
            cards[a.Id] = (DateTime.UtcNow, list);
            return list;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            cards[a.Id] = (DateTime.UtcNow, hit.list); // Kontakte nicht erreichbar → alten Stand behalten
            return hit.list;
        }
    }

    // ---------- Abos ----------
    readonly Dictionary<string, (DateTime at, string data)> subCache = new();
    public Dictionary<string, string> SubErrors { get; } = new();

    static string HttpsUrl(string url) => System.Text.RegularExpressions.Regex.Replace(url.Trim(), "^webcals?://", "https://", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    async Task<string> FetchSub(Subscription s, bool force, CancellationToken ct)
    {
        if (!force && subCache.TryGetValue(s.Id, out var hit) && DateTime.UtcNow - hit.at < TimeSpan.FromMinutes(15)) return hit.data;
        var data = await FetchIcs(s.Url, ct);
        subCache[s.Id] = (DateTime.UtcNow, data);
        return data;
    }

    async Task<string> FetchIcs(string url, CancellationToken ct)
    {
        // eigener Aufruf mit Weiterleitungen (Abo-Server leiten oft um)
        var u = new Uri(HttpsUrl(url));
        for (int hop = 0; hop < 5; hop++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, u);
            req.Headers.UserAgent.ParseAdd("Tagwerk-Kalender");
            using var res = await http.SendAsync(req, ct);
            if ((int)res.StatusCode is >= 300 and < 400 && res.Headers.Location is { } loc) { u = loc.IsAbsoluteUri ? loc : new Uri(u, loc); continue; }
            if (!res.IsSuccessStatusCode) throw new DavException($"Abo nicht erreichbar ({(int)res.StatusCode})", res.StatusCode);
            var data = await res.Content.ReadAsStringAsync(ct);
            if (!data.Contains("BEGIN:VCALENDAR")) throw new DavException("Unter diesem Link ist kein Kalender (.ics)");
            return data;
        }
        throw new DavException("Zu viele Weiterleitungen");
    }

    /// <summary>Abo prüfen und speichern. Ohne Namen wird X-WR-CALNAME genommen.</summary>
    public async Task<Subscription> AddSubscriptionAsync(string url, string? name, string color, CancellationToken ct = default)
    {
        url = url.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(url, "^(https?|webcals?)://", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new DavException("Bitte einen Link mit webcal:// oder https:// eingeben");
        var data = await FetchIcs(url, ct);
        if (string.IsNullOrWhiteSpace(name))
        {
            var m = System.Text.RegularExpressions.Regex.Match(data, @"X-WR-CALNAME[^:\r\n]*:([^\r\n]+)");
            name = m.Success ? m.Groups[1].Value.Trim().Replace("\\,", ",") : "Abo";
        }
        var s = new Subscription(Guid.NewGuid().ToString("N")[..8], HttpsUrl(url), name.Trim(), color);
        subCache[s.Id] = (DateTime.UtcNow, data);
        subs = [.. Subscriptions, s];
        subStore.Save(subs);
        return s;
    }

    public void RemoveSubscription(string id)
    {
        subs = Subscriptions.Where(s => s.Id != id).ToList();
        subCache.Remove(id);
        SubErrors.Remove(id);
        Calendars = Calendars.Where(c => c.Url != SubPrefix + id).ToList();
        subStore.Save(subs);
    }

    // ---------- Lesen ----------

    public async Task<List<CalendarInfo>> LoadCalendarsAsync(bool force = false, CancellationToken ct = default)
    {
        if (force) subCache.Clear();
        var tasks = accounts.Select(async a =>
        {
            var list = new List<CalendarInfo>();
            try
            {
                var cals = await Client(a).CalendarsAsync(ct);
                Errors.Remove(a.Id);
                list.AddRange(cals.Select(c => new CalendarInfo(c.Url, c.Name, c.Color ?? "#a259d9", a.Id, a.Label, a.Kind, false) { CTag = c.CTag }));
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Errors[a.Id] = e.Message;
                // alten Stand dieses Kontos behalten
                list.AddRange(Calendars.Where(c => c.AccountId == a.Id && c.Kind != "birthdays"));
            }
            if (await BirthdaysOf(a, force, ct) != null)
                list.Add(new CalendarInfo(BdayPrefix + a.Id, "Geburtstage", "#30a46c", a.Id, a.Label, "birthdays", true));
            return list;
        });
        var all = (await Task.WhenAll(tasks)).SelectMany(x => x).ToList();
        foreach (var s in Subscriptions)
            all.Add(new CalendarInfo(SubPrefix + s.Id, s.Name, s.Color, "", "Abos", "sub", true));
        Calendars = all;
        return Calendars;
    }

    /// <summary>Termine aller Kalender im Zeitraum. Wirft, wenn ein Konto nicht erreichbar ist.</summary>
    public async Task<List<CalEvent>> LoadEventsAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var byAcc = accounts.ToDictionary(a => a.Id);
        var tasks = Calendars.Where(c => c.Kind is not ("birthdays" or "sub") && byAcc.ContainsKey(c.AccountId)).Select(async cal =>
        {
            var a = byAcc[cal.AccountId];
            try
            {
                var objs = await Client(a).EventsAsync(cal.Url, from, to, ct);
                return objs.SelectMany(o => Ics.Expand(o.Data, o.Url, o.Etag, cal.Url, from, to)).ToList();
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Errors[a.Id] = e.Message;
                throw;
            }
        }).ToList();
        foreach (var cal in Calendars.Where(c => c.Kind == "birthdays" && byAcc.ContainsKey(c.AccountId)))
        {
            var a = byAcc[cal.AccountId];
            async Task<List<CalEvent>> Bday() => Birthdays.Events(await BirthdaysOf(a, false, ct) ?? [], cal.Url, from, to);
            tasks.Add(Bday());
        }
        foreach (var s in Subscriptions.ToList())
        {
            async Task<List<CalEvent>> Sub()
            {
                try
                {
                    var data = await FetchSub(s, false, ct);
                    SubErrors.Remove(s.Id);
                    return Ics.Expand(data, SubPrefix + s.Id, "", SubPrefix + s.Id, from, to);
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    SubErrors[s.Id] = e.Message;
                    return new List<CalEvent>();
                }
            }
            tasks.Add(Sub());
        }
        return (await Task.WhenAll(tasks)).SelectMany(x => x).ToList();
    }

    // ---------- Schreiben ----------

    (Account acc, CalendarInfo cal) Writable(string calendarUrl)
    {
        var cal = Calendars.FirstOrDefault(c => c.Url == calendarUrl) ?? throw new DavException("Kalender nicht gefunden – bitte neu abgleichen");
        if (cal.ReadOnly) throw new DavException("Dieser Kalender ist nur zum Ansehen");
        var acc = accounts.FirstOrDefault(a => a.Id == cal.AccountId) ?? throw new DavException("Konto nicht gefunden");
        return (acc, cal);
    }

    /// <summary>Neuen Termin anlegen.</summary>
    public async Task CreateAsync(string calendarUrl, EventFields f, CancellationToken ct = default)
    {
        var (a, cal) = Writable(calendarUrl);
        var uid = Guid.NewGuid().ToString().ToUpperInvariant();
        var url = new Uri(new Uri(cal.Url.EndsWith('/') ? cal.Url : cal.Url + "/"), uid + ".ics").AbsoluteUri;
        await Client(a).PutAsync(url, IcsWriter.Create(uid, f), null, ct);
    }

    /// <summary>
    /// Termin ändern (bei Serien die ganze Serie, Zeit relativ zum bearbeiteten Vorkommen).
    /// Anderer Kalender: dort neu anlegen, hier löschen.
    /// </summary>
    public async Task UpdateAsync(CalEvent ev, EventFields f, string? newCalendarUrl = null, CancellationToken ct = default)
    {
        var (a, _) = Writable(ev.CalendarUrl);
        var c = Client(a);
        var obj = await c.GetAsync(ev.Url, ct) ?? throw new DavException("Den Termin gibt es nicht mehr – bitte neu laden.");
        if (newCalendarUrl != null && newCalendarUrl != ev.CalendarUrl && !ev.Recurring)
        {
            var (a2, cal2) = Writable(newCalendarUrl);
            var uid = Guid.NewGuid().ToString().ToUpperInvariant();
            var url = new Uri(new Uri(cal2.Url.EndsWith('/') ? cal2.Url : cal2.Url + "/"), uid + ".ics").AbsoluteUri;
            // Inhalt übernehmen (Teilnehmer usw. bleiben), nur UID neu
            var moved = IcsWriter.Apply(obj.Data, f, ev.ToFields());
            moved = System.Text.RegularExpressions.Regex.Replace(moved, @"(?m)^UID:.*\r$", "UID:" + uid + "\r");
            await Client(a2).PutAsync(url, moved, null, ct);
            await c.DeleteAsync(ev.Url, obj.Etag, ct);
            return;
        }
        var ics = IcsWriter.Apply(obj.Data, f, ev.ToFields(), ev.Recurring ? ev.OccurrenceStart : null);
        await c.PutAsync(ev.Url, ics, string.IsNullOrEmpty(obj.Etag) ? ev.Etag : obj.Etag, ct);
    }

    /// <summary>Termin (bei Serien: ganze Serie) löschen.</summary>
    public async Task DeleteAsync(CalEvent ev, CancellationToken ct = default)
    {
        var (a, _) = Writable(ev.CalendarUrl);
        var c = Client(a);
        var obj = await c.GetAsync(ev.Url, ct);
        if (obj == null) return;
        await c.DeleteAsync(ev.Url, obj.Etag, ct);
    }
}
