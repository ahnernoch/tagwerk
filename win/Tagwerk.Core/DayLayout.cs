namespace Tagwerk.Core;

public static class DayLayout
{
    /// <summary>
    /// Überlappende Termine eines Tages nebeneinander legen (wie layoutDay in CalendarView.tsx):
    /// je Gruppe sich überschneidender Termine bekommt jeder eine Spalte, Cols = Spalten der Gruppe.
    /// </summary>
    public static Dictionary<T, (int Col, int Cols)> Columns<T>(IEnumerable<T> items, Func<T, DateTime> start, Func<T, DateTime> end)
        where T : notnull
    {
        var sorted = items.Select((x, i) => (x, i)).OrderBy(p => start(p.x)).ThenByDescending(p => end(p.x)).ThenBy(p => p.i).Select(p => p.x).ToList();
        var res = new Dictionary<T, (int, int)>();
        var group = new List<T>();
        var groupEnd = DateTime.MinValue;
        void Flush()
        {
            var colsEnd = new List<DateTime>();
            var assign = new List<(T, int)>();
            foreach (var e in group)
            {
                int c = colsEnd.FindIndex(x => x <= start(e));
                if (c < 0) { c = colsEnd.Count; colsEnd.Add(default); }
                colsEnd[c] = end(e);
                assign.Add((e, c));
            }
            foreach (var (e, c) in assign) res[e] = (c, colsEnd.Count);
            group.Clear();
        }
        foreach (var e in sorted)
        {
            if (group.Count > 0 && start(e) >= groupEnd) Flush();
            group.Add(e);
            if (end(e) > groupEnd) groupEnd = end(e);
        }
        Flush();
        return res;
    }

    /// <summary>Auf ganze Minuten-Schritte runden (Standard 15 min).</summary>
    public static DateTime Snap(DateTime t, int minutes = 15)
    {
        var step = TimeSpan.FromMinutes(minutes).Ticks;
        return new DateTime((long)Math.Round((double)t.Ticks / step, MidpointRounding.AwayFromZero) * step, t.Kind);
    }
}

public static class Search
{
    /// <summary>Alle Wörter der Anfrage kommen in Titel, Ort oder Notizen vor (Groß/klein und Akzente egal).</summary>
    public static bool Matches(CalEvent e, string query)
    {
        var words = Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return false;
        var hay = Fold($"{e.Title} {e.Location} {e.Notes}");
        return words.All(hay.Contains);
    }

    static string Fold(string s)
    {
        var d = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(d.Length);
        foreach (var ch in d)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(char.IsWhiteSpace(ch) ? ' ' : ch);
        return sb.ToString().Replace("ß", "ss");
    }

    /// <summary>Treffer sortiert: kommende zuerst (nach Beginn), dann vergangene (neueste zuerst); Serien je Vorkommen.</summary>
    public static List<CalEvent> Find(IEnumerable<CalEvent> events, string query, DateTime now, int max = 200)
    {
        var hits = events.Where(e => Matches(e, query)).DistinctBy(e => e.Id).ToList();
        var upcoming = hits.Where(e => e.End > now).OrderBy(e => e.Start);
        var past = hits.Where(e => e.End <= now).OrderByDescending(e => e.Start);
        return upcoming.Concat(past).Take(max).ToList();
    }
}
