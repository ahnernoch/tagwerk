using System.Globalization;
using Tagwerk.Core;

namespace Tagwerk.Tests;

public class RemindersTests
{
    static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    static CalEvent Ev(string id, DateTime s, DateTime e, bool allDay = false, int[]? alarms = null, string cal = "c") => new()
    {
        Id = id, Url = id, CalendarUrl = cal, Title = id, Start = s, End = e, AllDay = allDay, Alarms = alarms ?? [],
    };

    static readonly DateTime T = new(2026, 12, 23, 10, 0, 0);

    [Fact]
    public void StandardHinweisNurEinmal()
    {
        var notified = new HashSet<string>();
        var evs = new[] { Ev("a", T, T.AddHours(1)) };
        Assert.Empty(Reminders.Find(evs, T.AddMinutes(-11), 10, new HashSet<string>(), notified));
        Assert.Single(Reminders.Find(evs, T.AddMinutes(-10), 10, new HashSet<string>(), notified));
        Assert.Empty(Reminders.Find(evs, T.AddMinutes(-9), 10, new HashSet<string>(), notified));
    }

    [Fact]
    public void EigeneHinweiseStattStandard()
    {
        var evs = new[] { Ev("a", T, T.AddHours(1), alarms: [30, 0]) };
        Assert.Empty(Reminders.Find(evs, T.AddMinutes(-10), 10, new HashSet<string>(), new HashSet<string>()));
        Assert.Single(Reminders.Find(evs, T.AddMinutes(-29), 10, new HashSet<string>(), new HashSet<string>()));
        Assert.Single(Reminders.Find(evs, T, 10, new HashSet<string>(), new HashSet<string>()));
    }

    [Fact]
    public void ZuSpaetAusgeblendetGanztaegig()
    {
        var hidden = new HashSet<string> { "h" };
        var evs = new[]
        {
            Ev("spaet", T, T.AddHours(1)),
            Ev("versteckt", T.AddMinutes(10), T.AddHours(1), cal: "h"),
            Ev("ganz", T.Date, T.Date.AddDays(1), allDay: true),
        };
        Assert.Empty(Reminders.Find(evs, T.AddMinutes(-5).AddSeconds(1), 10, hidden, new HashSet<string>()));
        // ganztägig mit Hinweis 9:00 am Tag (-540)
        var g = Ev("ganz9", T.Date, T.Date.AddDays(1), allDay: true, alarms: [-540]);
        Assert.Single(Reminders.Find([g], T.Date.AddHours(9).AddMinutes(1), 10, hidden, new HashSet<string>()));
    }

    [Fact]
    public void Text()
    {
        Assert.Equal("um 10:00 (in 10 min)", Reminders.Body(Ev("a", T, T.AddHours(1)), T.AddMinutes(-10), De));
        Assert.Equal("jetzt (10:00)", Reminders.Body(Ev("a", T, T.AddHours(1)) with { Location = "Büro" }, T, De).Split('\n')[0]);
        Assert.Equal("Mittwoch, 23. Dezember (ganztägig)", Reminders.Body(Ev("a", T.Date, T.Date.AddDays(1), true), T, De));
    }

    [Fact]
    public void AgendaGruppenUndReihenfolge()
    {
        var evs = new[]
        {
            Ev("vorbei", T.AddHours(-2), T.AddHours(-1)),
            Ev("laeuft", T.AddMinutes(-30), T.AddMinutes(30)),
            Ev("morgen", T.AddDays(1), T.AddDays(1).AddHours(1)),
            Ev("ganzMorgen", T.Date.AddDays(1), T.Date.AddDays(2), true),
            Ev("weit", T.AddDays(9), T.AddDays(9).AddHours(1)),
        };
        var g = Agenda.Build(evs, T, new HashSet<string>(), De);
        Assert.Equal(["Heute", "Morgen"], g.Select(x => x.Label));
        Assert.Equal(["laeuft"], g[0].Events.Select(e => e.Id));
        Assert.Equal(["ganzMorgen", "morgen"], g[1].Events.Select(e => e.Id));
        Assert.Equal("jetzt", Agenda.Relative(evs[1], T));
        Assert.Equal("in 1 h 30 min", Agenda.Relative(Ev("x", T.AddMinutes(90), T.AddHours(2)), T));
    }
}
