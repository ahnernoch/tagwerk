using Tagwerk.Core;

public class DayLayoutTests
{
    record E(string Id, DateTime S, DateTime End);
    static readonly DateTime D = new(2026, 12, 23);
    static E Ev(string id, double from, double to) => new(id, D.AddHours(from), D.AddHours(to));

    [Fact]
    public void Ohne_Ueberschneidung_volle_Breite()
    {
        var a = Ev("a", 9, 10); var b = Ev("b", 10, 11);
        var r = DayLayout.Columns([a, b], e => e.S, e => e.End);
        Assert.Equal((0, 1), r[a]);
        Assert.Equal((0, 1), r[b]);
    }

    [Fact]
    public void Ueberschneidung_nebeneinander_und_Luecke_wird_genutzt()
    {
        var a = Ev("a", 9, 12); var b = Ev("b", 9.5, 10); var c = Ev("c", 10, 11); var d = Ev("d", 10.5, 11.5);
        var r = DayLayout.Columns([a, b, c, d], e => e.S, e => e.End);
        Assert.Equal((0, 3), r[a]);
        Assert.Equal((1, 3), r[b]);
        Assert.Equal((1, 3), r[c]); // b ist um 10 vorbei
        Assert.Equal((2, 3), r[d]);
    }

    [Fact]
    public void Snap_rundet_auf_viertelstunde()
    {
        Assert.Equal(D.AddMinutes(15), DayLayout.Snap(D.AddMinutes(8)));
        Assert.Equal(D, DayLayout.Snap(D.AddMinutes(7)));
    }

    [Fact]
    public void Suche_findet_Woerter_ohne_Akzente()
    {
        var e = new CalEvent { Id = "1", Url = "", CalendarUrl = "c", Title = "Zahnärzt Müller", Start = D, End = D.AddHours(1), Location = "Straße 5" };
        Assert.True(Search.Matches(e, "zahnarzt"));
        Assert.True(Search.Matches(e, "muller strasse"));
        Assert.False(Search.Matches(e, "müller bahnhof"));
        Assert.False(Search.Matches(e, "  "));
    }

    [Fact]
    public void Suche_sortiert_kommende_zuerst()
    {
        CalEvent Mk(string id, int day) => new() { Id = id, Url = "", CalendarUrl = "c", Title = "Sport", Start = D.AddDays(day), End = D.AddDays(day).AddHours(1) };
        var r = Search.Find([Mk("alt2", -10), Mk("neu2", 5), Mk("alt1", -2), Mk("neu1", 1)], "sport", D.AddHours(12));
        Assert.Equal(["neu1", "neu2", "alt1", "alt2"], r.Select(x => x.Id));
    }
}
