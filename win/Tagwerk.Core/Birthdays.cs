using System.Text.RegularExpressions;

namespace Tagwerk.Core;

public sealed record Birthday(string Uid, string Name, int Month, int Day, int? Year);

/// <summary>
/// Geburtstage aus den iCloud-Kontakten (wie server/birthdays.ts). iCloud gibt seinen Geburtstagskalender
/// nicht per CalDAV heraus – darum wie am iPhone aus BDAY der Kontakte erzeugen.
/// </summary>
public static partial class Birthdays
{
    [GeneratedRegex(@"^(\d{4}|--)-?(\d{2})-?(\d{2})")]
    private static partial Regex BdayRx();

    static string Unesc(string s) => Regex.Replace(Regex.Replace(s, @"\\n", " ", RegexOptions.IgnoreCase), @"\\([,;\\])", "$1").Trim();

    /// <summary>BDAY-Werte: 1985-03-14, 19850314, 1985-03-14T00:00:00Z, --0314, --03-14, 1604-03-14 (Apple: Jahr unbekannt).</summary>
    public static (int month, int day, int? year)? ParseBday(string v, int? omitYear = null)
    {
        var m = BdayRx().Match(v.Trim());
        if (!m.Success) return null;
        int month = int.Parse(m.Groups[2].Value), day = int.Parse(m.Groups[3].Value);
        if (month is < 1 or > 12 || day is < 1 or > 31) return null;
        int? year = m.Groups[1].Value == "--" ? null : int.Parse(m.Groups[1].Value);
        if (year == omitYear || year <= 1604) year = null;
        return (month, day, year);
    }

    static List<string> Lines(string raw) =>
        Regex.Replace(raw, @"\r?\n[ \t]", "").Split('\n').Select(l => l.TrimEnd('\r')).ToList();

    static string Val(string? l)
    {
        if (l == null) return "";
        int p = l.IndexOfAny([';', ':']);
        int c = l.IndexOf(':', Math.Max(0, p));
        return c < 0 ? "" : l[(c + 1)..];
    }

    static string? Prop(List<string> lines, string name) =>
        lines.FirstOrDefault(l => Regex.IsMatch(l, $@"^(?:[\w-]+\.)?{name}[;:]", RegexOptions.IgnoreCase));

    public static List<Birthday> Parse(IEnumerable<string> cards)
    {
        var list = new List<Birthday>();
        foreach (var raw in cards)
        {
            var lines = Lines(raw);
            var bl = Prop(lines, "BDAY");
            if (bl == null) continue;
            var omit = Regex.Match(bl, @"X-APPLE-OMIT-YEAR=(\d{4})", RegexOptions.IgnoreCase);
            if (ParseBday(Val(bl), omit.Success ? int.Parse(omit.Groups[1].Value) : null) is not { } b) continue;
            var name = Unesc(Val(Prop(lines, "FN")));
            if (name == "")
            {
                var n = Val(Prop(lines, "N")).Split(';').Select(Unesc).ToArray();
                name = string.Join(" ", new[] { n.ElementAtOrDefault(1), n.ElementAtOrDefault(0) }.Where(x => !string.IsNullOrEmpty(x)));
            }
            if (name == "") name = Unesc(Val(Prop(lines, "ORG")).Split(';')[0]);
            if (name == "") name = L.T("Unbekannt");
            var uid = Unesc(Val(Prop(lines, "UID")));
            if (uid == "") uid = $"{name}{b.month}{b.day}";
            list.Add(new Birthday(uid, name, b.month, b.day, b.year));
        }
        return list;
    }

    /// <summary>Name + E-Mail-Adressen aller Kontakte (Vorschläge beim Einladen).</summary>
    public static List<Contact> ParseEmails(IEnumerable<string> cards)
    {
        var list = new List<Contact>();
        foreach (var raw in cards)
        {
            var lines = Lines(raw);
            var name = Unesc(Val(Prop(lines, "FN")));
            if (name == "")
            {
                var n = Val(Prop(lines, "N")).Split(';').Select(Unesc).ToArray();
                name = string.Join(" ", new[] { n.ElementAtOrDefault(1), n.ElementAtOrDefault(0) }.Where(x => !string.IsNullOrEmpty(x)));
            }
            foreach (var l in lines.Where(l => Regex.IsMatch(l, @"^(?:[\w-]+\.)?EMAIL[;:]", RegexOptions.IgnoreCase)))
            {
                var email = Regex.Replace(Unesc(Val(l)), "^mailto:", "", RegexOptions.IgnoreCase).Trim();
                if (IcsWriter.IsMail(email)) list.Add(new Contact(name, email));
            }
        }
        return list;
    }

    /// <summary>Ganztägige Termine im Zeitraum.</summary>
    public static List<CalEvent> Events(IEnumerable<Birthday> list, string calendarUrl, DateTime from, DateTime to)
    {
        var res = new List<CalEvent>();
        foreach (var b in list)
            for (int y = from.Year; y <= to.Year; y++)
            {
                int day = b.Month == 2 && b.Day == 29 && !DateTime.IsLeapYear(y) ? 28 : Math.Min(b.Day, DateTime.DaysInMonth(y, b.Month));
                var s = new DateTime(y, b.Month, day);
                var e = s.AddDays(1);
                if (e <= from || s >= to) continue;
                int? age = b.Year is { } by ? y - by : null;
                res.Add(new CalEvent
                {
                    Id = $"{calendarUrl}:{b.Uid}:{y}",
                    Url = "",
                    CalendarUrl = calendarUrl,
                    Title = "🎁 " + b.Name,
                    Start = s,
                    End = e,
                    AllDay = true,
                    OccurrenceStart = s,
                    Repeat = Repeat.Yearly,
                    Notes = age > 0 ? L.T("wird {0} (geboren {1})", age, L.English ? $"{b.Day}/{b.Month}/{b.Year}" : $"{b.Day}.{b.Month}.{b.Year}") : null,
                });
            }
        return res;
    }
}
