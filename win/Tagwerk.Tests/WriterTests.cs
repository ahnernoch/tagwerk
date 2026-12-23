using Tagwerk.Core;

namespace Tagwerk.Tests;

public class WriterTests
{
    static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    static readonly DateTime From = new(2026, 1, 1), To = new(2028, 1, 1);

    static List<CalEvent> Read(string ics) => Ics.Expand(ics, "https://x/c/a.ics", "", "https://x/c/", From, To, Berlin);

    [Fact]
    public void NeuerTerminRundreise()
    {
        var f = new EventFields
        {
            Title = "Zahnarzt; Kontrolle, kurz", Location = "Praxis", Notes = "Zeile 1\nZeile 2", Link = "https://example.com/a?b=1",
            Start = new(2026, 7, 1, 10, 0, 0), End = new(2026, 7, 1, 11, 30, 0), Alarms = [15, 1440], TravelMin = 30,
        };
        var ics = IcsWriter.Create("U1", f, Berlin, Now);
        Assert.Contains("BEGIN:VTIMEZONE", ics);
        Assert.Contains("DTSTART;TZID=Europe/Berlin:20260701T100000", ics);
        Assert.Contains(@"SUMMARY:Zahnarzt\; Kontrolle\, kurz", ics);
        var e = Assert.Single(Read(ics));
        Assert.Equal(f.Title, e.Title);
        Assert.Equal(f.Start, e.Start);
        Assert.Equal(f.End, e.End);
        Assert.Equal("Zeile 1\nZeile 2", e.Notes);
        Assert.Equal(f.Link, e.Link);
        Assert.Equal([15, 1440], e.Alarms.Order());
        Assert.Equal(30, e.TravelMin);
        Assert.Equal(Repeat.None, e.Repeat);
        Assert.All(ics.Split("\r\n"), l => Assert.True(System.Text.Encoding.UTF8.GetByteCount(l) <= 75));
    }

    [Fact]
    public void GanztaegigUndLangerText()
    {
        var f = new EventFields { Title = "Urlaub " + new string('ä', 60), AllDay = true, Start = new(2026, 8, 3), End = new(2026, 8, 8), Alarms = [-540] };
        var ics = IcsWriter.Create("U2", f, Berlin, Now);
        Assert.Contains("DTSTART;VALUE=DATE:20260803", ics);
        Assert.Contains("DTEND;VALUE=DATE:20260808", ics);
        Assert.DoesNotContain("VTIMEZONE", ics);
        var e = Assert.Single(Read(ics));
        Assert.True(e.AllDay);
        Assert.Equal(f.Title, e.Title);
        Assert.Equal(f.End, e.End);
        Assert.Equal([-540], e.Alarms);
    }

    const string Apple = """
        BEGIN:VCALENDAR
        VERSION:2.0
        PRODID:-//Apple Inc.//iOS 18//EN
        BEGIN:VTIMEZONE
        TZID:Europe/Berlin
        BEGIN:STANDARD
        DTSTART:19701025T030000
        RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU
        TZOFFSETFROM:+0200
        TZOFFSETTO:+0100
        END:STANDARD
        BEGIN:DAYLIGHT
        DTSTART:19700329T020000
        RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU
        TZOFFSETFROM:+0100
        TZOFFSETTO:+0200
        END:DAYLIGHT
        END:VTIMEZONE
        BEGIN:VEVENT
        UID:S1
        DTSTART;TZID=Europe/Berlin:20260105T090000
        DTEND;TZID=Europe/Berlin:20260105T100000
        RRULE:FREQ=WEEKLY;BYDAY=MO
        SUMMARY:Jour fixe
        ATTENDEE;CN="Bob, B.";PARTSTAT=ACCEPTED:mailto:bob@example.com
        X-APPLE-STRUCTURED-LOCATION;VALUE=URI;X-TITLE=Büro:geo:1,2
        LOCATION:Büro
        SEQUENCE:3
        BEGIN:VALARM
        ACTION:DISPLAY
        TRIGGER:-PT10M
        X-WR-ALARMUID:A1
        END:VALARM
        END:VEVENT
        BEGIN:VEVENT
        UID:S1
        RECURRENCE-ID;TZID=Europe/Berlin:20260112T090000
        DTSTART;TZID=Europe/Berlin:20260112T110000
        DTEND;TZID=Europe/Berlin:20260112T120000
        SUMMARY:Jour fixe (verlegt)
        END:VEVENT
        END:VCALENDAR
        """;

    static string A => Apple.Replace("\n", "\r\n") + "\r\n";

    [Fact]
    public void NurGeaendertesWirdGeschrieben()
    {
        var occ = Read(A).First(e => e.Start == new DateTime(2026, 3, 2, 9, 0, 0));
        Assert.Equal(Repeat.Weekly, occ.Repeat);
        var ics = IcsWriter.Apply(A, occ.ToFields() with { Title = "Jour fixe neu" }, occ.ToFields(), occ.OccurrenceStart, Berlin, Now);
        Assert.Contains("SUMMARY:Jour fixe neu", ics);
        Assert.Contains("ATTENDEE;CN=\"Bob, B.\";PARTSTAT=ACCEPTED:mailto:bob@example.com", ics);
        Assert.Contains("X-APPLE-STRUCTURED-LOCATION", ics);
        Assert.Contains("X-WR-ALARMUID:A1", ics);
        Assert.Contains("RRULE:FREQ=WEEKLY;BYDAY=MO", ics);
        Assert.Contains("DTSTART;TZID=Europe/Berlin:20260105T090000", ics);
        Assert.Contains("SEQUENCE:4", ics);
        Assert.Contains("SUMMARY:Jour fixe (verlegt)", ics); // Ausnahme bleibt
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(ics, "BEGIN:VTIMEZONE"));
    }

    [Fact]
    public void SerieRelativVerschieben()
    {
        // Vorkommen am 2.3. um 9:00 auf Dienstag 10:30 → ganze Serie Di 10:30 ab 6.1.
        var occ = Read(A).First(e => e.Start == new DateTime(2026, 3, 2, 9, 0, 0));
        var f = occ.ToFields() with { Start = new(2026, 3, 3, 10, 30, 0), End = new(2026, 3, 3, 11, 30, 0) };
        var ics = IcsWriter.Apply(A, f, occ.ToFields(), occ.OccurrenceStart, Berlin, Now);
        Assert.Contains("DTSTART;TZID=Europe/Berlin:20260106T103000", ics);
        Assert.Contains("DTEND;TZID=Europe/Berlin:20260106T113000", ics);
        Assert.Contains("RRULE:FREQ=WEEKLY;BYDAY=TU", ics);
        Assert.DoesNotContain(Read(ics), e => e.Start.DayOfWeek == DayOfWeek.Monday && e.Title == "Jour fixe");
        // Sommerzeit: Uhrzeit bleibt 10:30
        Assert.Contains(Read(ics), e => e.Start == new DateTime(2026, 7, 7, 10, 30, 0));
    }

    [Fact]
    public void WiederholungAendernUndEntfernen()
    {
        var occ = Read(A).First();
        var f = occ.ToFields() with { Repeat = Repeat.Monthly, RepeatUntil = new DateOnly(2026, 6, 30), Alarms = [] };
        var ics = IcsWriter.Apply(A, f, occ.ToFields(), occ.OccurrenceStart, Berlin, Now);
        Assert.Contains("RRULE:FREQ=MONTHLY;UNTIL=20260630T215959Z", ics);
        Assert.DoesNotContain("ACTION:DISPLAY", ics);
        Assert.Contains("ACTION:NONE", ics);
        Assert.Empty(Read(ics).First().Alarms);
        var l = Read(ics).Where(e => e.Title == "Jour fixe").ToList();
        Assert.Equal(new DateTime(2026, 6, 5, 9, 0, 0), l.Max(e => e.Start));
        Assert.All(l, e => Assert.Equal(new DateOnly(2026, 6, 30), e.RepeatUntil));

        var none = IcsWriter.Apply(A, occ.ToFields() with { Repeat = Repeat.None }, occ.ToFields(), occ.OccurrenceStart, Berlin, Now);
        Assert.DoesNotContain("RRULE:FREQ=WEEKLY", none);
        Assert.DoesNotContain("RECURRENCE-ID", none);
        Assert.Single(Read(none));
    }

    [Fact]
    public void EigeneZeitzoneAlsVTimeZone()
    {
        var lines = IcsWriter.VTimeZone("Europe/Berlin", Berlin);
        Assert.Contains("RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU", lines);
        Assert.Contains("RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU", lines);
        Assert.Contains("TZOFFSETTO:+0200", lines);
        Assert.Contains("DTSTART:19700329T020000", lines);
        Assert.Contains("DTSTART:19701025T030000", lines);
    }

    [Fact]
    public void GeburtstageAusVCards()
    {
        var l = Birthdays.Parse([
            "BEGIN:VCARD\r\nFN:Max\r\nBDAY:1990-02-28\r\nEND:VCARD",
            "BEGIN:VCARD\r\nN:Muster;Erika;;;\r\nitem1.BDAY;VALUE=date:--0229\r\nEND:VCARD",
            "BEGIN:VCARD\r\nFN:Ohne\r\nEND:VCARD",
        ]);
        Assert.Equal(2, l.Count);
        Assert.Equal("Erika Muster", l[1].Name);
        var evs = Birthdays.Events(l, "bday:x", new DateTime(2027, 1, 1), new DateTime(2027, 12, 31));
        Assert.Contains(evs, e => e.Title == "🎁 Erika Muster" && e.Start == new DateTime(2027, 2, 28));
        Assert.Contains(evs, e => e.Notes == "wird 37 (geboren 28.2.1990)");
    }

    [Fact]
    public void Hinweise_mit_Sperre_gegen_iCloud_Standard()
    {
        var f = new EventFields { Title = "X", Start = new(2026, 7, 1, 10, 0, 0), End = new(2026, 7, 1, 11, 0, 0), Alarms = [1440] };
        var ics = IcsWriter.Create("u1", f);
        Assert.Contains("ACTION:NONE", ics);
        var e = Ics.Expand(ics, "/x.ics", "", "c", new(2026, 6, 1), new(2026, 8, 1)).Single();
        Assert.Equal([1440], e.Alarms);
    }
}
