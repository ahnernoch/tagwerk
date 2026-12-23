using System.Net;
using System.Text;
using Tagwerk.Core;

namespace Tagwerk.Tests;

/// <summary>Simulierter iCloud-Server: Weiterleitung auf anderen Host, Principal, Home, Kalender, REPORT.</summary>
class FakeICloud : HttpMessageHandler
{
    public List<string> Log { get; } = [];
    public string Auth = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("me@icloud.com:abcd-efgh"));

    static HttpResponseMessage Xml(string body) => new((HttpStatusCode)207) { Content = new StringContent(body, Encoding.UTF8, "application/xml") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var url = req.RequestUri!.AbsoluteUri;
        var body = req.Content == null ? "" : await req.Content.ReadAsStringAsync(ct);
        Log.Add($"{req.Method} {url}");
        if (req.Headers.Authorization?.ToString() != Auth) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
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
        var sync = new SyncService(store, new HttpClient(fake));
        await sync.AddICloudAsync(" me@icloud.com ", "abcd-efgh ");
        Assert.Single(store.Saved);

        var cals = await sync.LoadCalendarsAsync();
        var c = Assert.Single(cals);
        Assert.Equal("Privat", c.Name);
        Assert.Equal("#FF2968", c.Color);
        Assert.Equal("https://p42-caldav.icloud.com/123/calendars/home/", c.Url);

        var evs = await sync.LoadEventsAsync(new DateTime(2026, 11, 30), new DateTime(2027, 1, 11));
        var e = Assert.Single(evs);
        Assert.Equal("Bescherung & Essen", e.Title);
        Assert.Equal("\"abc\"", e.Etag);
        Assert.Equal("https://p42-caldav.icloud.com/123/calendars/home/x.ics", e.Url);
        Assert.Empty(sync.Errors);
    }

    [Fact]
    public async Task FalschesPasswort()
    {
        var sync = new SyncService(new MemStore(), new HttpClient(new FakeICloud()));
        var ex = await Assert.ThrowsAsync<DavException>(() => sync.AddICloudAsync("me@icloud.com", "falsch"));
        Assert.Contains("Anmeldung fehlgeschlagen", ex.Message);
        Assert.Empty(sync.Accounts);
    }

    [Fact]
    public async Task FehlerEinesKontosWirdGemerkt()
    {
        var store = new MemStore { Saved = [new Account("a1", "icloud", "me@icloud.com", "alt")] };
        var sync = new SyncService(store, new HttpClient(new FakeICloud()));
        await sync.LoadCalendarsAsync();
        Assert.True(sync.Errors.ContainsKey("a1"));
    }
}
