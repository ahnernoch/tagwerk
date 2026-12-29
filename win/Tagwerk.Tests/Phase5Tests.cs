using System.Text;
using Tagwerk.Core;

namespace Tagwerk.Tests;

public class Phase5Tests
{
    static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    static List<CalEvent> Read(string ics) => Ics.Expand(ics, "https://x/c/a.ics", "", "https://x/c/", new(2026, 1, 1), new(2028, 1, 1), Berlin);

    static readonly EventFields Base = new() { Title = "Treffen", Start = new(2026, 7, 1, 10, 0, 0), End = new(2026, 7, 1, 11, 0, 0) };

    [Fact]
    public void EinladenSchreibtOrganisatorUndGaeste()
    {
        var f = Base with { Attendees = [new("anna@example.com", "Anna; B."), new("me@icloud.com"), new("kein-mail")] };
        var ics = IcsWriter.Create("U1", f, Berlin, Now, me: "me@icloud.com");
        Assert.Contains("ORGANIZER:mailto:me@icloud.com", ics.Replace("\r\n ", ""));
        var e = Assert.Single(Read(ics));
        Assert.Equal("me@icloud.com", e.Organizer);
        Assert.Equal(2, e.Attendees.Count); // ich (CHAIR) + Anna; ungültige Adresse fällt weg
        var anna = e.Attendees.Single(a => a.Email == "anna@example.com");
        Assert.Equal("needs-action", anna.Status);
        Assert.Equal("Anna; B.", anna.Name);
        Assert.Equal("accepted", e.Attendees.Single(a => a.Email == "me@icloud.com").Status);
    }

    [Fact]
    public void GaesteBehaltenIhrenStatusUndLassenSichEntfernen()
    {
        var ics = IcsWriter.Create("U1", Base with { Attendees = [new("anna@example.com"), new("bob@example.com")] }, Berlin, Now, me: "me@icloud.com");
        ics = ics.Replace("\r\n ", "").Replace("PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:anna", "PARTSTAT=ACCEPTED:mailto:anna");
        var e = Read(ics)[0];
        // Bob entfernen, Carla dazu
        var f = e.ToFields() with { Attendees = [.. e.Attendees.Where(a => a.Email != "bob@example.com"), new("carla@example.com")] };
        var e2 = Read(IcsWriter.Apply(ics, f, e.ToFields(), null, Berlin, Now, "me@icloud.com"))[0];
        Assert.Equal(["anna@example.com", "carla@example.com", "me@icloud.com"], e2.Attendees.Select(a => a.Email).Order());
        Assert.Equal("accepted", e2.Attendees.Single(a => a.Email == "anna@example.com").Status);
        // alle entfernen → auch kein Organisator mehr
        var e3 = Read(IcsWriter.Apply(ics, f with { Attendees = [] }, e.ToFields(), null, Berlin, Now, "me@icloud.com"))[0];
        Assert.Empty(e3.Attendees);
        Assert.Null(e3.Organizer);
    }

    [Fact]
    public void FremdeEinladungBleibtUnveraendert()
    {
        var ics = IcsWriter.Create("U1", Base with { Attendees = [new("me@icloud.com"), new("x@example.com")] }, Berlin, Now, me: "chef@firma.de");
        var e = Read(ics)[0];
        var f = e.ToFields() with { Title = "Neu", Attendees = [] };
        var out1 = IcsWriter.Apply(ics, f, e.ToFields(), null, Berlin, Now, "me@icloud.com");
        var e2 = Read(out1)[0];
        Assert.Equal("chef@firma.de", e2.Organizer);
        Assert.Equal(3, e2.Attendees.Count);
        Assert.Equal("Neu", e2.Title);
    }

    [Fact]
    public void OhneAenderungDerGaesteBleibtAllesStehen()
    {
        var ics = IcsWriter.Create("U1", Base with { Attendees = [new("anna@example.com")] }, Berlin, Now, me: "me@icloud.com");
        var marked = ics.Replace("\r\n ", "").Replace("RSVP=TRUE", "RSVP=TRUE;X-FOO=1");
        var e = Read(marked)[0];
        var out1 = IcsWriter.Apply(marked, e.ToFields() with { Title = "Anders" }, e.ToFields(), null, Berlin, Now, "me@icloud.com");
        Assert.Contains("X-FOO=1", out1.Replace("\r\n ", ""));
    }

    [Fact]
    public void KontakteMitMail()
    {
        var cards = new[]
        {
            "BEGIN:VCARD\r\nFN:Anna Beispiel\r\nitem1.EMAIL;type=INTERNET;type=pref:anna@example.com\r\nEMAIL:anna.work@firma.de\r\nEND:VCARD",
            "BEGIN:VCARD\r\nN:Muster;Max;;;\r\nEMAIL:kaputt\r\nEND:VCARD",
        };
        var list = Birthdays.ParseEmails(cards);
        Assert.Equal(2, list.Count);
        Assert.All(list, c => Assert.Equal("Anna Beispiel", c.Name));
    }

    [Fact]
    public void GoogleHilfen()
    {
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"email\":\"a.b@gmail.com\",\"sub\":\"1\"}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal("a.b@gmail.com", GoogleAuth.EmailOf("x." + payload + ".y"));
        var q = GoogleAuth.ParseQuery("/?state=ab%2Fc&code=4%2F0Ab");
        Assert.Equal("ab/c", q["state"]);
        Assert.Equal("4/0Ab", q["code"]);
        var app = GoogleAuth.ParseClientJson("{\"installed\":{\"client_id\":\"123-abc.apps.googleusercontent.com\",\"client_secret\":\"GOCSPX-x\"}}");
        Assert.Equal("GOCSPX-x", app.ClientSecret);
        Assert.Throws<DavException>(() => GoogleAuth.ParseClientJson("{\"foo\":1}"));
    }
}

/// <summary>Google-Server, dessen Kalenderliste den Hauptkalender nicht enthält.</summary>
class FakeGoogle(bool primaryOk, bool listed = false) : HttpMessageHandler
{
    const string Cal = "<propstat><prop><resourcetype><collection/><C:calendar/></resourcetype><displayname>{0}</displayname></prop><status>HTTP/1.1 200 OK</status></propstat>";
    static HttpResponseMessage Xml(string inner) => new((System.Net.HttpStatusCode)207)
    { Content = new StringContent("<multistatus xmlns=\"DAV:\" xmlns:C=\"urn:ietf:params:xml:ns:caldav\">" + inner + "</multistatus>", Encoding.UTF8, "application/xml") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct) => Task.FromResult(Answer(req));

    HttpResponseMessage Answer(HttpRequestMessage req)
    {
        var url = Uri.UnescapeDataString(req.RequestUri!.AbsoluteUri);
        if (url.StartsWith("https://oauth2.googleapis.com/"))
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"t\",\"expires_in\":3600}") };
        Assert.Equal("Bearer t", req.Headers.GetValues("Authorization").Single());
        if (url.EndsWith("/me@gmail.com/events/"))
            return primaryOk ? Xml("<response><href>/caldav/v2/me%40gmail.com/events/</href>" + string.Format(Cal, "me@gmail.com") + "</response>") : new(System.Net.HttpStatusCode.Forbidden);
        if (url.EndsWith("/caldav/v2/"))
            return Xml("<response><href>/caldav/v2/</href><propstat><prop><current-user-principal><href>/caldav/v2/me%40gmail.com/user</href></current-user-principal></prop></propstat></response>");
        if (url.EndsWith("/user"))
            return Xml("<response><href>/caldav/v2/me%40gmail.com/user</href><propstat><prop><C:calendar-home-set><href>/caldav/v2/me%40gmail.com/</href></C:calendar-home-set></prop></propstat></response>");
        if (url.EndsWith("/me@gmail.com/"))
            return Xml("<response><href>/caldav/v2/abfall%40group.calendar.google.com/events/</href>" + string.Format(Cal, "Abfallkalender") + "</response>"
                + (listed ? "<response><href>/caldav/v2/me@gmail.com/events</href>" + string.Format(Cal, "me@gmail.com") + "</response>" : ""));
        return new(System.Net.HttpStatusCode.NotFound);
    }
}

public class GoogleKalenderTests
{
    class Store : IAccountStore
    {
        public List<Account> Load() => [new("g1", "google", "me@gmail.com", "refresh")];
        public void Save(List<Account> a) { }
        public GoogleApp? LoadGoogleApp() => new("id", "secret");
    }

    [Fact]
    public async Task HauptkalenderWirdErgaenzt()
    {
        var s = new SyncService(new Store(), http: new HttpClient(new FakeGoogle(true)));
        var cals = await s.LoadCalendarsAsync();
        Assert.Equal(["Google", "Abfallkalender"], cals.Select(c => c.Name));
        Assert.All(cals, c => Assert.Equal("Google", c.AccountLabel));
        Assert.Empty(s.Errors);
    }

    [Fact]
    public async Task HauptkalenderNichtDoppelt()
    {
        var s = new SyncService(new Store(), http: new HttpClient(new FakeGoogle(true, listed: true)));
        Assert.Equal(["Abfallkalender", "Google"], (await s.LoadCalendarsAsync()).Select(c => c.Name));
    }

    [Fact]
    public async Task HauptkalenderFehlerLaesstAndereStehen()
    {
        var s = new SyncService(new Store(), http: new HttpClient(new FakeGoogle(false)));
        Assert.Equal(["Abfallkalender"], (await s.LoadCalendarsAsync()).Select(c => c.Name));
        Assert.Contains("403", s.Errors["g1"]);
    }
}

public class SpracheTests
{
    [Fact]
    public void FormateUndFehler()
    {
        Assert.Equal("Sign in again", L.Err("Sign in again")); // Deutsch aktiv: unverändert
        Assert.Equal("ddd, d. MMM", L.F("ddd, d. MMM"));
        Assert.Equal("Ganztägig", L.T("Ganztägig")); // erzwingt das Laden des Wörterbuchs (doppelte Schlüssel würden hier scheitern)
    }
}
