using Tagwerk.Core;

namespace Tagwerk.Tests;

public class IcsTests
{
    static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    static List<CalEvent> X(string body, DateTime from, DateTime to) =>
        Ics.Expand("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//T//DE\r\n" + body.Replace("\n", "\r\n").Trim() + "\r\nEND:VCALENDAR\r\n",
            "https://x/cal/a.ics", "\"e1\"", "https://x/cal/", from, to, Berlin);

    [Fact]
    public void EinfacherTerminMitZeitzone()
    {
        var l = X("""
            BEGIN:VEVENT
            UID:a
            DTSTART;TZID=Europe/Berlin:20261223T100000
            DTEND;TZID=Europe/Berlin:20261223T113000
            SUMMARY:Zahnarzt
            LOCATION:Praxis
            BEGIN:VALARM
            ACTION:DISPLAY
            TRIGGER:-PT15M
            END:VALARM
            END:VEVENT
            """, new(2026, 12, 1), new(2027, 1, 1));
        var e = Assert.Single(l);
        Assert.Equal("Zahnarzt", e.Title);
        Assert.Equal(new DateTime(2026, 12, 23, 10, 0, 0), e.Start);
        Assert.Equal(new DateTime(2026, 12, 23, 11, 30, 0), e.End);
        Assert.False(e.AllDay);
        Assert.Equal("Praxis", e.Location);
        Assert.Equal([15], e.Alarms);
        Assert.Equal("\"e1\"", e.Etag);
    }

    [Fact]
    public void UtcWirdLokal()
    {
        var e = Assert.Single(X("""
            BEGIN:VEVENT
            UID:a
            DTSTART:20260701T080000Z
            DTEND:20260701T090000Z
            SUMMARY:Sommer
            END:VEVENT
            """, new(2026, 7, 1), new(2026, 7, 2)));
        Assert.Equal(new DateTime(2026, 7, 1, 10, 0, 0), e.Start); // MESZ
    }

    [Fact]
    public void GanztaegigMehrtaegig()
    {
        var e = Assert.Single(X("""
            BEGIN:VEVENT
            UID:a
            DTSTART;VALUE=DATE:20261224
            DTEND;VALUE=DATE:20261227
            SUMMARY:Weihnachten
            END:VEVENT
            """, new(2026, 12, 1), new(2027, 1, 1)));
        Assert.True(e.AllDay);
        Assert.Equal(new DateTime(2026, 12, 24), e.Start);
        Assert.Equal(new DateTime(2026, 12, 27), e.End);
    }

    [Fact]
    public void GanztaegigOhneEnde()
    {
        var e = Assert.Single(X("""
            BEGIN:VEVENT
            UID:a
            DTSTART;VALUE=DATE:20261224
            SUMMARY:Heiligabend
            END:VEVENT
            """, new(2026, 12, 1), new(2027, 1, 1)));
        Assert.Equal(new DateTime(2026, 12, 25), e.End);
    }

    [Fact]
    public void AusserhalbDesZeitraums()
    {
        Assert.Empty(X("""
            BEGIN:VEVENT
            UID:a
            DTSTART:20260101T080000Z
            DTEND:20260101T090000Z
            SUMMARY:Alt
            END:VEVENT
            """, new(2026, 12, 1), new(2027, 1, 1)));
    }

    [Fact]
    public void WoechentlicheSerieMitAusnahmeUndAenderung()
    {
        var l = X("""
            BEGIN:VEVENT
            UID:s
            DTSTART;TZID=Europe/Berlin:20261005T090000
            DTEND;TZID=Europe/Berlin:20261005T100000
            RRULE:FREQ=WEEKLY;COUNT=10
            EXDATE;TZID=Europe/Berlin:20261012T090000
            SUMMARY:Jour fixe
            END:VEVENT
            BEGIN:VEVENT
            UID:s
            RECURRENCE-ID;TZID=Europe/Berlin:20261019T090000
            DTSTART;TZID=Europe/Berlin:20261019T140000
            DTEND;TZID=Europe/Berlin:20261019T150000
            SUMMARY:Jour fixe (verlegt)
            END:VEVENT
            """, new(2026, 10, 1), new(2026, 11, 1));
        // 5.10., (12.10. fällt aus), 19.10. verlegt, 26.10. (Winterzeit: weiterhin 9:00 lokal)
        Assert.Equal(3, l.Count);
        Assert.All(l, e => Assert.True(e.Recurring));
        Assert.Equal(new DateTime(2026, 10, 5, 9, 0, 0), l[0].Start);
        Assert.Equal("Jour fixe (verlegt)", l[1].Title);
        Assert.Equal(new DateTime(2026, 10, 19, 14, 0, 0), l[1].Start);
        Assert.Equal(new DateTime(2026, 10, 19, 9, 0, 0), l[1].OccurrenceStart);
        Assert.Equal(new DateTime(2026, 10, 26, 9, 0, 0), l[2].Start);
        Assert.Equal(3, l.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public void JaehrlicheGanztaegigeSerie()
    {
        var l = X("""
            BEGIN:VEVENT
            UID:g
            DTSTART;VALUE=DATE:20000315
            DTEND;VALUE=DATE:20000316
            RRULE:FREQ=YEARLY
            SUMMARY:Jahrestag
            END:VEVENT
            """, new(2027, 3, 1), new(2027, 4, 1));
        var e = Assert.Single(l);
        Assert.Equal(new DateTime(2027, 3, 15), e.Start);
        Assert.True(e.AllDay);
    }

    [Fact]
    public void SerieDieVorDemZeitraumBeginntUndHineinreicht()
    {
        var l = X("""
            BEGIN:VEVENT
            UID:u
            DTSTART;VALUE=DATE:20261130
            DTEND;VALUE=DATE:20261203
            RRULE:FREQ=MONTHLY
            SUMMARY:Monatswechsel
            END:VEVENT
            """, new(2026, 12, 1), new(2027, 1, 1));
        Assert.Contains(l, e => e.Start == new DateTime(2026, 11, 30));
        Assert.Contains(l, e => e.Start == new DateTime(2026, 12, 30));
    }

    [Fact]
    public void KaputteDatenWerfenNicht()
    {
        Assert.Empty(Ics.Expand("kein kalender", "u", "", "c", DateTime.MinValue, DateTime.MaxValue));
    }

    [Fact]
    public void AboMitMehrerenUids()
    {
        var l = X("""
            BEGIN:VEVENT
            UID:1
            DTSTART;VALUE=DATE:20261201
            SUMMARY:A
            END:VEVENT
            BEGIN:VEVENT
            UID:2
            DTSTART;VALUE=DATE:20261202
            SUMMARY:B
            END:VEVENT
            """, new(2026, 12, 1), new(2027, 1, 1));
        Assert.Equal(2, l.Count);
        Assert.NotEqual(l[0].Url, l[1].Url);
    }
}
