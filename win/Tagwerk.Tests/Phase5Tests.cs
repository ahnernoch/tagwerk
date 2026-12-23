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
