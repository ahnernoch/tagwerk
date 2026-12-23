using System.Net;
using System.Text;
using Tagwerk.Core;

namespace Tagwerk.Tests;

/// <summary>Simulierter iCloud-Server: Weiterleitung auf anderen Host, Principal, Home, Kalender, REPORT.</summary>
class FakeICloud : HttpMessageHandler
{
    public List<string> Log { get; } = [];
    public Dictionary<string, (string etag, string data)> Objects { get; } = new();
    int etagN;
    public string Auth = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("me@icloud.com:abcd-efgh"));

    static HttpResponseMessage Xml(string body) => new((HttpStatusCode)207) { Content = new StringContent(body, Encoding.UTF8, "application/xml") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var url = req.RequestUri!.AbsoluteUri;
        var body = req.Content == null ? "" : await req.Content.ReadAsStringAsync(ct);
        Log.Add($"{req.Method} {url}");
        if (url == "https://feed.example/ferien.ics")
            return new(HttpStatusCode.OK) { Content = new StringContent("BEGIN:VCALENDAR\r\nX-WR-CALNAME:Ferien NRW\r\nBEGIN:VEVENT\r\nUID:a\r\nDTSTART;VALUE=DATE:20261221\r\nDTEND;VALUE=DATE:20270107\r\nSUMMARY:Weihnachtsferien\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nUID:b\r\nDTSTART;VALUE=DATE:20270329\r\nDTEND;VALUE=DATE:20270411\r\nSUMMARY:Osterferien\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n") };
        if (url == "https://feed.example/kaputt") return new(HttpStatusCode.OK) { Content = new StringContent("<html>") };
        if (req.Headers.Authorization?.ToString() != Auth) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        // Kalenderobjekte lesen/schreiben
        if (url.Contains("/123/calendars/") && url.EndsWith(".ics"))
        {
            var m = req.Method.Method;
            Objects.TryGetValue(url, out var cur);
            string? ifMatch = req.Headers.TryGetValues("If-Match", out var im) ? im.First() : null;
            bool ifNone = req.Headers.Contains("If-None-Match");
            if (m == "GET")
                return cur.data == null ? new(HttpStatusCode.NotFound) : new(HttpStatusCode.OK) { Content = new StringContent(cur.data), Headers = { ETag = new System.Net.Http.Headers.EntityTagHeaderValue(cur.etag) } };
            if (m == "PUT")
            {
                if ((ifNone && cur.data != null) || (ifMatch != null && ifMatch != cur.etag)) return new(HttpStatusCode.PreconditionFailed);
                Assert.Equal("text/calendar", req.Content!.Headers.ContentType!.MediaType);
                var et = $"\"e{++etagN}\"";
                Objects[url] = (et, body);
                return new(HttpStatusCode.Created) { Headers = { ETag = new System.Net.Http.Headers.EntityTagHeaderValue(et) } };
            }
            if (m == "DELETE")
            {
                if (cur.data == null) return new(HttpStatusCode.NotFound);
                if (ifMatch != null && ifMatch != cur.etag) return new(HttpStatusCode.PreconditionFailed);
                Objects.Remove(url);
                return new(HttpStatusCode.NoContent);
            }
        }
        // Kontakte
        if (url == "https://contacts.icloud.com/")
            return Xml("""<multistatus xmlns="DAV:"><response><href>/</href><propstat><prop><current-user-principal><href>/123/principal/</href></current-user-principal></prop><status>HTTP/1.1 200 OK</status></propstat></response></multistatus>""");
        if (url == "https://contacts.icloud.com/123/principal/")
            return Xml("""<multistatus xmlns="DAV:" xmlns:c="urn:ietf:params:xml:ns:carddav"><response><href>/123/principal/</href><propstat><prop><c:addressbook-home-set><href>https://p42-contacts.icloud.com/123/carddavhome/</href></c:addressbook-home-set></prop><status>HTTP/1.1 200 OK</status></propstat></response></multistatus>""");
        if (url == "https://p42-contacts.icloud.com/123/carddavhome/" && req.Method.Method == "PROPFIND")
            return Xml("""<multistatus xmlns="DAV:" xmlns:c="urn:ietf:params:xml:ns:carddav"><response><href>/123/carddavhome/</href><propstat><prop><resourcetype><collection/></resourcetype></prop></propstat></response><response><href>/123/carddavhome/card/</href><propstat><prop><resourcetype><collection/><c:addressbook/></resourcetype></prop></propstat></response></multistatus>""");
        if (url == "https://p42-contacts.icloud.com/123/carddavhome/card/" && req.Method.Method == "REPORT")
            return Xml("""<multistatus xmlns="DAV:" xmlns:c="urn:ietf:params:xml:ns:carddav"><response><href>/123/carddavhome/card/a.vcf</href><propstat><prop><c:address-data>"""
                + "BEGIN:VCARD&#13;\nVERSION:3.0&#13;\nFN:Anna Muster&#13;\nBDAY;X-APPLE-OMIT-YEAR=1604:1604-12-24&#13;\nEND:VCARD&#13;\n"
                + "</c:address-data></prop></propstat></response></multistatus>");
        if (url == "https://caldav.icloud.com/")
            return new HttpResponseMessage(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri("https://p42-caldav.icloud.com/") } };
        if (url == "https://p42-caldav.icloud.com/")
            return Xml("""<multistatus xmlns="DAV:"><response><href>/</href><propstat><prop><current-user-principal><href>/123/principal/</href></current-user-principal></prop><status>HTTP/1.1 200 OK</status></propstat></response></multistatus>""");
        if (url.EndsWith("/123/principal/"))
            return Xml("""<d:multistatus xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:response><d:href>/123/principal/</d:href><d:propstat><d:prop><c:calendar-home-set><d:href xmlns:d="DAV:">https://p42-caldav.icloud.com:443/123/calendars/</d:href></c:calendar-home-set></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response></d:multistatus>""");
        if (url.EndsWith("/123/calendars/") && req.Method.Method == "PROPFIND")
            return Xml("""
                <multistatus xmlns="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav" xmlns:A="http://apple.com/ns/ical/" xmlns:CS="http://calendarserver.org/ns/">
                 <response><href>/123/calendars/</href><propstat><prop><resourcetype><collection/></resourcetype></prop><status>HTTP/1.1 200 OK</status></propstat></response>
                 <response><href>/123/calendars/home/</href><propstat><prop><resourcetype><collection/><C:calendar/></resourcetype><displayname>Privat</displayname><A:calendar-color>#FF2968FF</A:calendar-color><CS:getctag>c1</CS:getctag><C:supported-calendar-component-set><C:comp name="VEVENT"/></C:supported-calendar-component-set></prop><status>HTTP/1.1 200 OK</status></propstat></response>
                 <response><href>/123/calendars/tasks/</href><propstat><prop><resourcetype><collection/><C:calendar/></resourcetype><displayname>Erinnerungen</displayname><C:supported-calendar-component-set><C:comp name="VTODO"/></C:supported-calendar-component-set></prop><status>HTTP/1.1 200 OK</status></propstat></response>
                 <response><href>/123/calendars/inbox/</href><propstat><prop><resourcetype><collection/><C:schedule-inbox/></resourcetype></prop><status>HTTP/1.1 200 OK</status></propstat></response>
                </multistatus>
                """);
        if (url.EndsWith("/123/calendars/home/") && req.Method.Method == "REPORT" && Objects.Count > 0)
            return Xml("<multistatus xmlns=\"DAV:\" xmlns:C=\"urn:ietf:params:xml:ns:caldav\">" + string.Concat(Objects.Select(o =>
                $"<response><href>{new Uri(o.Key).AbsolutePath}</href><propstat><prop><getetag>{System.Security.SecurityElement.Escape(o.Value.etag)}</getetag><C:calendar-data>{System.Security.SecurityElement.Escape(o.Value.data)}</C:calendar-data></prop><status>HTTP/1.1 200 OK</status></propstat></response>")) + "</multistatus>");
        if (url.EndsWith("/123/calendars/home/") && req.Method.Method == "REPORT")
        {
            Assert.Contains("time-range", body);
            Assert.Equal("1", req.Headers.GetValues("Depth").Single());
            return Xml("""
                <multistatus xmlns="DAV:" xmlns:C="urn:ietf:params:xml:ns:caldav">
                 <response><href>/123/calendars/home/x.ics</href><propstat><prop><getetag>"abc"</getetag><C:calendar-data>BEGIN:VCALENDAR
                VERSION:2.0
                BEGIN:VEVENT
                UID:x
                DTSTART;TZID=Europe/Berlin:20261224T180000
                DTEND;TZID=Europe/Berlin:20261224T200000
                SUMMARY:Bescherung &amp; Essen
                END:VEVENT
                END:VCALENDAR
                </C:calendar-data></prop><status>HTTP/1.1 200 OK</status></propstat></response>
                </multistatus>
                """);
        }
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }
}

class MemStore : IAccountStore
{
    public List<Account> Saved = [];
    public List<Account> Load() => [.. Saved];
    public void Save(List<Account> a) => Saved = [.. a];
}

public class CalDavTests
{
    [Fact]
    public async Task AnmeldenKalenderUndTermine()
    {
        var fake = new FakeICloud();
        var store = new MemStore();
        var sync = new SyncService(store, http: new HttpClient(fake));
        await sync.AddICloudAsync(" me@icloud.com ", "abcd-efgh ");
        Assert.Single(store.Saved);

        var cals = await sync.LoadCalendarsAsync();
        var c = Assert.Single(cals, c => c.Kind == "icloud");
        Assert.Equal("Privat", c.Name);
        Assert.Equal("#FF2968", c.Color);
        Assert.Equal("https://p42-caldav.icloud.com/123/calendars/home/", c.Url);

        var evs = await sync.LoadEventsAsync(new DateTime(2026, 11, 30), new DateTime(2027, 1, 11));
        var e = Assert.Single(evs, e => e.Url.EndsWith(".ics"));
        Assert.Equal("Bescherung & Essen", e.Title);
        Assert.Equal("\"abc\"", e.Etag);
        Assert.Equal("https://p42-caldav.icloud.com/123/calendars/home/x.ics", e.Url);
        Assert.Empty(sync.Errors);
    }

    [Fact]
    public async Task FalschesPasswort()
    {
        var sync = new SyncService(new MemStore(), http: new HttpClient(new FakeICloud()));
        var ex = await Assert.ThrowsAsync<DavException>(() => sync.AddICloudAsync("me@icloud.com", "falsch"));
        Assert.Contains("Anmeldung fehlgeschlagen", ex.Message);
        Assert.Empty(sync.Accounts);
    }

    [Fact]
    public async Task FehlerEinesKontosWirdGemerkt()
    {
        var store = new MemStore { Saved = [new Account("a1", "icloud", "me@icloud.com", "alt")] };
        var sync = new SyncService(store, http: new HttpClient(new FakeICloud()));
        await sync.LoadCalendarsAsync();
        Assert.True(sync.Errors.ContainsKey("a1"));
    }

    static async Task<SyncService> Ready(FakeICloud fake)
    {
        var sync = new SyncService(new MemStore(), http: new HttpClient(fake));
        await sync.AddICloudAsync("me@icloud.com", "abcd-efgh");
        await sync.LoadCalendarsAsync();
        return sync;
    }

    [Fact]
    public async Task AnlegenAendernLoeschen()
    {
        var fake = new FakeICloud();
        var sync = await Ready(fake);
        var home = "https://p42-caldav.icloud.com/123/calendars/home/";
        await sync.CreateAsync(home, new EventFields { Title = "Neu", Start = new(2026, 12, 28, 9, 0, 0), End = new(2026, 12, 28, 10, 0, 0), Alarms = [15] });
        var (url, obj) = Assert.Single(fake.Objects);
        Assert.StartsWith(home, url);
        Assert.Contains("SUMMARY:Neu", obj.data);

        var from = new DateTime(2026, 11, 30); var to = new DateTime(2027, 1, 11);
        var ev = Assert.Single(await sync.LoadEventsAsync(from, to), e => e.Url != "");
        Assert.Equal("Neu", ev.Title);
        Assert.Equal([15], ev.Alarms);

        // verschieben (Ziehen auf anderen Tag)
        await sync.UpdateAsync(ev, ev.ToFields() with { Start = ev.Start.AddDays(2), End = ev.End.AddDays(2) });
        var ev2 = Assert.Single(await sync.LoadEventsAsync(from, to), e => e.Url != "");
        Assert.Equal(new DateTime(2026, 12, 30, 9, 0, 0), ev2.Start);
        Assert.Equal([15], ev2.Alarms);

        // veraltetes ETag stört nicht (wird frisch geholt), gelöscht wird mit If-Match
        await sync.DeleteAsync(ev);
        Assert.Empty(fake.Objects);
    }

    [Fact]
    public async Task GeburtstageAusKontakten()
    {
        var fake = new FakeICloud();
        var sync = await Ready(fake);
        Assert.Contains(sync.Calendars, c => c.Kind == "birthdays" && c.ReadOnly);
        var evs = await sync.LoadEventsAsync(new DateTime(2026, 11, 30), new DateTime(2027, 1, 11));
        var b = Assert.Single(evs, e => e.CalendarUrl.StartsWith(SyncService.BdayPrefix));
        Assert.Equal("🎁 Anna Muster", b.Title);
        Assert.Equal(new DateTime(2026, 12, 24), b.Start);
        Assert.Null(b.Notes);
        await Assert.ThrowsAsync<DavException>(() => sync.DeleteAsync(b));
    }

    [Fact]
    public async Task AboHinzufuegen()
    {
        var subs = new MemSubStore();
        var sync = new SyncService(new MemStore(), subs, http: new HttpClient(new FakeICloud()));
        await Assert.ThrowsAsync<DavException>(() => sync.AddSubscriptionAsync("https://feed.example/kaputt", null, "#123456"));
        var s = await sync.AddSubscriptionAsync("webcal://feed.example/ferien.ics", "", "#1aa3b8");
        Assert.Equal("Ferien NRW", s.Name);
        Assert.Equal("https://feed.example/ferien.ics", s.Url);
        Assert.Single(subs.Load());
        Assert.True(sync.HasSources);
        var cals = await sync.LoadCalendarsAsync();
        Assert.Contains(cals, c => c.Kind == "sub" && c.ReadOnly);
        var e = Assert.Single(await sync.LoadEventsAsync(new DateTime(2026, 11, 30), new DateTime(2027, 1, 11)));
        Assert.Equal("Weihnachtsferien", e.Title);
        Assert.Equal(SyncService.SubPrefix + s.Id, e.CalendarUrl);
        sync.RemoveSubscription(s.Id);
        Assert.Empty(subs.Load());
    }
}
