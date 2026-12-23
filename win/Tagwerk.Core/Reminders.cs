using System.Globalization;

namespace Tagwerk.Core;

/// <summary>Fällige Hinweise (Windows-Benachrichtigungen), wie in electron/main.ts.</summary>
public static class Reminders
{
    public sealed record Due(CalEvent Event, int Minutes, DateTime At);

    /// <summary>Höchstens so lange nach dem Zeitpunkt wird noch gemeldet (z. B. PC kurz im Standby).</summary>
    public static readonly TimeSpan Late = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Hinweise, die jetzt fällig sind und noch nicht gemeldet wurden (trägt sie in <paramref name="notified"/> ein).
    /// Ohne eigene Hinweise gilt <paramref name="defaultMin"/> (nicht bei ganztägigen Terminen, 0 = aus).
    /// </summary>
    public static List<Due> Find(IEnumerable<CalEvent> events, DateTime now, int defaultMin, ISet<string> hidden, ISet<string> notified)
    {
        var res = new List<Due>();
        foreach (var e in events)
        {
            if (hidden.Contains(e.CalendarUrl)) continue;
            IEnumerable<int> triggers = e.Alarms.Count > 0 ? e.Alarms : e.AllDay || defaultMin <= 0 ? [] : [defaultMin];
            foreach (var min in triggers.Distinct())
            {
                var at = e.Start.AddMinutes(-min);
                if (now < at || now >= at + Late) continue;
                if (notified.Add($"{e.Id}@{e.Start:O}@{min}")) res.Add(new(e, min, at));
            }
        }
        return res;
    }

    /// <summary>Text der Benachrichtigung: wann der Termin ist (und wo).</summary>
    public static string Body(CalEvent e, DateTime now, CultureInfo c)
    {
        var time = e.Start.ToString("HH:mm", c);
        var mins = (int)Math.Round((e.Start - now).TotalMinutes);
        var when = e.AllDay ? e.Start.ToString(L.F("dddd, d. MMMM"), c) + L.T(" (ganztägig)")
            : mins > 90 ? e.Start.ToString(L.F("ddd, d. MMM"), c) + ", " + time
            : mins > 0 ? L.T("um {0} (in {1} min)", time, mins)
            : L.T("jetzt ({0})", time);
        return string.IsNullOrWhiteSpace(e.Location) ? when : when + "\n📍 " + e.Location.Trim();
    }
}

/// <summary>Liste für das Desktop-Widget: die nächsten Termine, nach Tagen gruppiert (wie src/Widget.tsx).</summary>
public static class Agenda
{
    public sealed record Group(DateTime Day, string Label, List<CalEvent> Events);

    public static List<Group> Build(IEnumerable<CalEvent> events, DateTime now, ISet<string> hidden, CultureInfo c, int max = 12)
    {
        var today = now.Date;
        DateTime DayOf(CalEvent e) => (e.Start > now ? e.Start : now).Date;
        var list = events
            .Where(e => !hidden.Contains(e.CalendarUrl) && e.End > now && e.Start < today.AddDays(7))
            .DistinctBy(e => e.Id)
            .OrderBy(DayOf).ThenByDescending(e => e.AllDay).ThenBy(e => e.Start).ThenBy(e => e.Title, StringComparer.CurrentCulture)
            .Take(max);
        var groups = new List<Group>();
        foreach (var e in list)
        {
            var d = DayOf(e);
            if (groups.Count == 0 || groups[^1].Day != d)
                groups.Add(new(d, d == today ? L.T("Heute") : d == today.AddDays(1) ? L.T("Morgen") : d.ToString(L.F("dddd, d. MMM"), c), []));
            groups[^1].Events.Add(e);
        }
        return groups;
    }

    /// <summary>„jetzt“, „in 25 min“, „in 1 h 30 min“ – nur für die nächsten 3 Stunden, sonst leer.</summary>
    public static string Now => L.T("jetzt");

    public static string Relative(CalEvent e, DateTime now)
    {
        if (e.AllDay) return "";
        if (e.Start <= now && e.End > now) return Now;
        var m = (int)Math.Round((e.Start - now).TotalMinutes);
        if (m < 0) return "";
        if (m < 60) return $"in {m} min";
        if (m < 180) return $"in {m / 60} h" + (m % 60 > 0 ? $" {m % 60} min" : "");
        return "";
    }
}
