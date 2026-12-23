using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;

namespace Tagwerk.Core;

/// <summary>iCal-Daten in einzelne Termine (inkl. Serien) zerlegen.</summary>
public static class Ics
{
    const int MaxOccurrences = 3000;

    /// <summary>Zeitpunkt in lokale Zeit wandeln (ganztägig: lokale Mitternacht dieses Datums).</summary>
    public static DateTime ToLocal(CalDateTime t, TimeZoneInfo tz)
    {
        if (!t.HasTime) return t.Date.ToDateTime(TimeOnly.MinValue);
        if (t.IsFloating) return DateTime.SpecifyKind(t.Value, DateTimeKind.Unspecified);
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(t.AsUtc, tz), DateTimeKind.Unspecified);
    }

    /// <summary>
    /// Zerlegt ein Kalenderobjekt (ein .ics, ggf. mit mehreren UIDs wie bei Abos) in Termine,
    /// die den Zeitraum [from, to) berühren. Zeiten lokal in <paramref name="tz"/>.
    /// </summary>
    public static List<CalEvent> Expand(string data, string url, string etag, string calendarUrl, DateTime from, DateTime to, TimeZoneInfo? tz = null)
    {
        tz ??= TimeZoneInfo.Local;
        var outList = new List<CalEvent>();
        Calendar? cal;
        try { cal = Calendar.Load(data); }
        catch { return outList; }
        if (cal == null) return outList;

        // pro UID einzeln, damit ein fehlerhafter Termin nicht alle anderen mitreißt
        var multi = cal.Events.Select(e => e.Uid).Distinct().Count() > 1;
        foreach (var group in cal.Events.GroupBy(e => e.Uid ?? ""))
        {
            var master = group.FirstOrDefault(e => e.RecurrenceId == null) ?? group.First();
            var objUrl = multi ? url + "/" + group.Key : url;
            var recurring = master.RecurrenceRules.Count > 0 || master.Properties.Any(p => p.Name.Equals("RDATE", StringComparison.OrdinalIgnoreCase));
            try
            {
                var (repeat, until) = ReadRepeat(master, tz);
                if (!recurring)
                {
                    var ev = Single(master, objUrl, etag, calendarUrl, tz);
                    if (ev != null && ev.End > from && ev.Start < to) outList.Add(ev);
                    continue;
                }
                var sub = new Calendar();
                foreach (var e in group) sub.Events.Add(e.Copy<CalendarEvent>()!);
                // etwas früher anfangen, damit lange Termine, die vor dem Zeitraum beginnen, dabei sind
                var startFrom = new CalDateTime(DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeToUtc(from.AddDays(-60), tz), DateTimeKind.Utc), "UTC");
                int n = 0;
                foreach (var occ in sub.GetOccurrences(startFrom, new EvaluationOptions { MaxUnmatchedIncrementsLimit = 5000 }))
                {
                    if (++n > MaxOccurrences) break;
                    var src = (CalendarEvent)occ.Source;
                    var s = ToLocal(occ.Period.StartTime, tz);
                    if (s >= to) break;
                    var endCal = occ.Period.EffectiveEndTime;
                    var e = endCal != null ? ToLocal(endCal, tz) : s;
                    if (!occ.Period.StartTime.HasTime && e <= s) e = s.AddDays(1);
                    if (e < s) e = s;
                    if (!(e > from || (e == s && s >= from))) continue;
                    var rid = src.RecurrenceId != null ? ToLocal(src.RecurrenceId, tz) : s;
                    outList.Add(Make(src, objUrl, etag, calendarUrl, s, e) with
                    {
                        Id = objUrl + "#" + (src.RecurrenceId ?? occ.Period.StartTime).AsUtc.ToString("yyyyMMdd'T'HHmmss"),
                        Recurring = true,
                        OccurrenceStart = rid,
                        Repeat = repeat,
                        RepeatUntil = until,
                    });
                }
            }
            catch
            {
                // fehlerhaften Termin überspringen
            }
        }
        return outList;
    }

    /// <summary>Wiederholung als Vorlage wie im Termin-Panel (sonst „benutzerdefiniert“, bleibt dann unverändert).</summary>
    public static (Repeat, DateOnly?) ReadRepeat(CalendarEvent master, TimeZoneInfo tz)
    {
        var r = master.RecurrenceRules.FirstOrDefault();
        if (r == null)
            return (master.Properties.Any(p => p.Name.Equals("RDATE", StringComparison.OrdinalIgnoreCase)) ? Repeat.Custom : Repeat.None, null);
        if (master.RecurrenceRules.Count > 1 || r.Count != null) return (Repeat.Custom, null);
        DateOnly? until = r.Until is { } u ? DateOnly.FromDateTime(ToLocal(u, tz)) : null;
        int iv = r.Interval <= 0 ? 1 : r.Interval;
        var days = r.ByDay.Select(d => d.DayOfWeek).ToList();
        bool others = r.ByMonthDay.Count + r.ByMonth.Count + r.ByYearDay.Count + r.ByWeekNo.Count + r.ByHour.Count + r.ByMinute.Count
            + r.BySecond.Count + r.BySetPosition.Count > 0 || r.ByDay.Any(d => d.Offset is not null and not 0);
        if (others) return (Repeat.Custom, null);
        if (r.Frequency == FrequencyType.Weekly && iv == 1 && days.Count == 5 &&
            new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }.All(days.Contains))
            return (Repeat.Weekdays, until);
        if (days.Count > 1) return (Repeat.Custom, null);
        var rep = (r.Frequency, iv, days.Count) switch
        {
            (FrequencyType.Daily, 1, 0) => Repeat.Daily,
            (FrequencyType.Weekly, 1, _) => Repeat.Weekly,
            (FrequencyType.Weekly, 2, _) => Repeat.Biweekly,
            (FrequencyType.Monthly, 1, 0) => Repeat.Monthly,
            (FrequencyType.Yearly, 1, 0) => Repeat.Yearly,
            _ => Repeat.Custom,
        };
        return (rep, rep == Repeat.Custom ? null : until);
    }

    static CalEvent? Single(CalendarEvent ev, string url, string etag, string calendarUrl, TimeZoneInfo tz)
    {
        if (ev.DtStart == null) return null;
        var s = ToLocal(ev.DtStart, tz);
        DateTime e;
        if (ev.DtEnd != null) e = ToLocal(ev.DtEnd, tz);
        else if (ev.Duration is { } d) e = ToLocal(ev.DtStart.Add(d), tz);
        else e = ev.DtStart.HasTime ? s : s.AddDays(1);
        if (!ev.DtStart.HasTime && e <= s) e = s.AddDays(1);
        if (e < s) e = s;
        return Make(ev, url, etag, calendarUrl, s, e) with { Id = url, OccurrenceStart = s };
    }

    public static string Mailto(string v) => System.Text.RegularExpressions.Regex.Replace(v.Trim(), "^mailto:", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();

    static CalEvent Make(CalendarEvent ev, string url, string etag, string calendarUrl, DateTime s, DateTime e)
    {
        var alarms = new List<int>();
        foreach (var a in ev.Alarms)
            if (a.Action?.Equals("NONE", StringComparison.OrdinalIgnoreCase) != true && a.Trigger is { IsRelative: true, Duration: { } d })
                alarms.Add((int)Math.Round(-d.ToTimeSpanUnspecified().TotalMinutes));
        int travel = 0;
        var tp = ev.Properties.FirstOrDefault(p => p.Name.Equals("X-APPLE-TRAVEL-DURATION", StringComparison.OrdinalIgnoreCase));
        if (tp?.Value?.ToString() is { } ts && Duration.Parse(ts) is { } td)
            travel = (int)Math.Round(td.ToTimeSpanUnspecified().TotalMinutes);
        static string? N(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;
        return new CalEvent
        {
            Id = url,
            Url = url,
            Etag = etag,
            CalendarUrl = calendarUrl,
            Title = string.IsNullOrWhiteSpace(ev.Summary) ? L.T("(ohne Titel)") : ev.Summary.Trim(),
            Start = s,
            End = e,
            AllDay = ev.DtStart is { HasTime: false },
            Location = N(ev.Location),
            Link = N(ev.Url?.ToString()),
            Notes = N(ev.Description),
            Alarms = alarms.Distinct().ToList(),
            TravelMin = travel,
            Attendees = ev.Attendees.Where(a => a.Value != null).Select(a => new Attendee(
                Mailto(a.Value!.OriginalString), N(a.CommonName), (a.ParticipationStatus ?? "NEEDS-ACTION").ToLowerInvariant())).ToList(),
            Organizer = ev.Organizer?.Value is { } o ? Mailto(o.OriginalString) : null,
        };
    }
}
