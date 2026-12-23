namespace Tagwerk.Core;

/// <summary>Ein Termin als Streifen in einer Wochenzeile.</summary>
public sealed record Bar<T>(T Item, int Col, int Span, int Lane, bool ContL, bool ContR);

public static class Lanes
{
    /// <summary>
    /// Termine einer Zeile (aufeinanderfolgende Tage) in Spuren legen:
    /// mehrtägige Termine werden ein durchgehender Streifen, nichts überlappt.
    /// Ghost (Zieh-Vorschau) kommt zuerst, damit sie sichtbar bleibt.
    /// </summary>
    public static List<Bar<T>> Layout<T>(IEnumerable<T> items, IReadOnlyList<DateTime> days,
        Func<T, DateTime> start, Func<T, DateTime> end, Func<T, bool> allDay, Func<T, bool>? ghost = null)
    {
        var result = new List<Bar<T>>();
        if (days.Count == 0) return result;
        DateTime first = days[0], last = days[^1].AddDays(1);
        int Idx(DateTime t)
        {
            for (int i = 0; i < days.Count; i++)
            {
                var next = i + 1 < days.Count ? days[i + 1] : last;
                if (t >= days[i] && t < next) return i;
            }
            return -1;
        }
        var bars = new List<(T item, int col, int span, bool contL, bool contR, DateTime s, int n)>();
        foreach (var item in items)
        {
            DateTime s0 = start(item), e0 = end(item);
            if (!(s0 < last && e0 > first)) continue;
            var s = s0 > first ? s0 : first;
            var e = (e0 < last ? e0 : last).AddTicks(-1); // Ende exklusiv
            int c0 = Idx(s), c1 = Idx(e > s ? e : s);
            if (c0 < 0 || c1 < 0) continue;
            bars.Add((item, c0, c1 - c0 + 1, (s0 < first), (e0 > last), s0, bars.Count));
        }
        ghost ??= _ => false;
        bars.Sort((a, b) =>
        {
            int c = a.col.CompareTo(b.col);
            if (c != 0) return c;
            c = ghost(b.item).CompareTo(ghost(a.item)); if (c != 0) return c;
            c = b.span.CompareTo(a.span); if (c != 0) return c;
            c = allDay(b.item).CompareTo(allDay(a.item)); if (c != 0) return c;
            c = a.s.CompareTo(b.s); if (c != 0) return c;
            return a.n.CompareTo(b.n); // stabil wie in JS
        });
        var used = new List<bool[]>();
        foreach (var b in bars)
        {
            int lane = 0;
            for (; ; lane++)
            {
                if (lane == used.Count) used.Add(new bool[days.Count]);
                var row = used[lane];
                bool free = true;
                for (int c = b.col; c < b.col + b.span; c++) if (row[c]) { free = false; break; }
                if (free)
                {
                    for (int c = b.col; c < b.col + b.span; c++) row[c] = true;
                    break;
                }
            }
            result.Add(new Bar<T>(b.item, b.col, b.span, lane, b.contL, b.contR));
        }
        return result;
    }
}
