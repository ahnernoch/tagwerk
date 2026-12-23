using System.Globalization;

namespace Tagwerk.Core;

public static class Dates
{
    /// <summary>Montag der Woche (lokales Datum, 0:00).</summary>
    public static DateTime StartOfWeek(DateTime d)
    {
        var day = d.Date;
        int wd = ((int)day.DayOfWeek + 6) % 7; // Montag = 0
        return day.AddDays(-wd);
    }

    /// <summary>Die 42 Tage (6 Wochen) der Monatsansicht.</summary>
    public static DateTime[] MonthGrid(DateTime cursor)
    {
        var start = StartOfWeek(new DateTime(cursor.Year, cursor.Month, 1));
        return Enumerable.Range(0, 42).Select(i => start.AddDays(i)).ToArray();
    }

    public static int IsoWeek(DateTime d) => ISOWeek.GetWeekOfYear(d);
}
