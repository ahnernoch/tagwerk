using System.Globalization;
using System.Text;

namespace Tagwerk.Core;

/// <summary>
/// Schreibt Änderungen in ein vorhandenes .ics – zeilenweise, damit alles, was Tagwerk nicht kennt
/// (Apple-Zusatzfelder, Teilnehmer, Ausnahmen …), unverändert bleibt. Geändert wird nur, was sich geändert hat.
/// </summary>
public static class IcsWriter
{
    // ---------- Zeilen ----------

    static List<string> Unfold(string ics)
    {
        var raw = ics.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var lines = new List<string>();
        foreach (var l in raw)
        {
            if (l.Length > 0 && (l[0] == ' ' || l[0] == '\t') && lines.Count > 0) lines[^1] += l[1..];
            else if (l.Length > 0) lines.Add(l);
        }
        return lines;
    }

    /// <summary>Lange Zeilen nach 75 Bytes umbrechen (RFC 5545), ohne UTF-8-Zeichen zu zerteilen.</summary>
    static void Fold(StringBuilder sb, string line)
    {
        int bytes = 0, limit = 75;
        for (int i = 0; i < line.Length; i++)
        {
            int n = char.IsHighSurrogate(line[i]) && i + 1 < line.Length ? 2 : 1;
            int b = Encoding.UTF8.GetByteCount(line.AsSpan(i, n));
            if (bytes + b > limit)
            {
                sb.Append("\r\n ");
                bytes = 1;
                limit = 75;
            }
            sb.Append(line, i, n);
            bytes += b;
            i += n - 1;
        }
        sb.Append("\r\n");
    }

    static string Join(IEnumerable<string> lines)
    {
        var sb = new StringBuilder();
        foreach (var l in lines) Fold(sb, l);
        return sb.ToString();
    }

    static string NameOf(string line)
    {
        int i = line.IndexOfAny([';', ':']);
        return (i < 0 ? line : line[..i]).ToUpperInvariant();
    }

    static string ValueOf(string line)
    {
        // erster Doppelpunkt außerhalb von Anführungszeichen
        bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') q = !q;
            else if (line[i] == ':' && !q) return line[(i + 1)..];
        }
        return "";
    }

    static string? Param(string line, string name)
    {
        int colon = line.Length - ValueOf(line).Length - 1;
        if (colon < 0) return null;
        foreach (var part in line[..colon].Split(';').Skip(1))
        {
            int eq = part.IndexOf('=');
            if (eq > 0 && part[..eq].Equals(name, StringComparison.OrdinalIgnoreCase)) return part[(eq + 1)..].Trim('"');
        }
        return null;
    }

    public static string Escape(string v) => v.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");

    /// <summary>Ein Komponenten-Block (BEGIN…END) mit seinen Zeilen.</summary>
    sealed class Block(string name)
    {
        public string Name = name;
        public List<object> Items = []; // string (Eigenschaft) oder Block

        public IEnumerable<string> Props => Items.OfType<string>();
        public IEnumerable<Block> Children => Items.OfType<Block>();
        public string? Get(string n) => Props.FirstOrDefault(l => NameOf(l) == n);
        public void Remove(string n) => Items.RemoveAll(i => i is string s && NameOf(s) == n);

        /// <summary>Eigenschaft zusätzlich anhängen (vor den Unterblöcken).</summary>
        public void Add(string line)
        {
            int idx = Items.FindIndex(i => i is Block);
            if (idx < 0) Items.Add(line); else Items.Insert(idx, line);
        }

        /// <summary>Eigenschaft ersetzen (an der alten Stelle) oder vor den Unterblöcken anhängen.</summary>
        public void Set(string n, string line)
        {
            int idx = Items.FindIndex(i => i is string s && NameOf(s) == n);
            Remove(n);
            if (idx < 0 || idx > Items.Count) idx = Items.FindIndex(i => i is Block);
            if (idx < 0) Items.Add(line); else Items.Insert(idx, line);
        }

        public void Write(List<string> outLines)
        {
            outLines.Add("BEGIN:" + Name);
            foreach (var i in Items)
                if (i is Block b) b.Write(outLines); else outLines.Add((string)i);
            outLines.Add("END:" + Name);
        }
    }

    static Block Parse(string ics)
    {
        var root = new Block("");
        var stack = new Stack<Block>();
        stack.Push(root);
        foreach (var l in Unfold(ics))
        {
            var n = NameOf(l);
            if (n == "BEGIN")
            {
                var b = new Block(ValueOf(l).Trim().ToUpperInvariant());
                stack.Peek().Items.Add(b);
                stack.Push(b);
            }
            else if (n == "END") { if (stack.Count > 1) stack.Pop(); }
            else stack.Peek().Items.Add(l);
        }
        return root;
    }

    // ---------- Zeiten ----------

    /// <summary>IANA-Name der lokalen Zeitzone (Windows-Namen werden umgerechnet).</summary>
    public static string? IanaId(TimeZoneInfo tz)
    {
        if (tz.HasIanaId) return tz.Id == "UTC" || tz.Id == "Etc/UTC" ? null : tz.Id;
        return TimeZoneInfo.TryConvertWindowsIdToIanaId(tz.Id, out var id) ? id : null;
    }

    static TimeZoneInfo? FindZone(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { return null; }
    }

    /// <summary>DTSTART-Zeile → lokale Zeit.</summary>
    internal static DateTime? ReadTime(string line, TimeZoneInfo local)
    {
        var v = ValueOf(line).Trim();
        if (v.Length == 8 && DateTime.TryParseExact(v, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        bool utc = v.EndsWith('Z');
        if (!DateTime.TryParseExact(v.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return null;
        if (utc) return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t, DateTimeKind.Utc), local);
        var zone = FindZone(Param(line, "TZID"));
        if (zone == null) return t; // schwebend oder unbekannte Zone: als Ortszeit nehmen
        try { return TimeZoneInfo.ConvertTime(t, zone, local); } catch { return t; }
    }

    static string Date(DateTime d) => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
    static string Stamp(DateTime utc) => utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    static string Minutes(int m) => m switch
    {
        0 => "PT0S",
        < 0 => $"PT{-m}M",
        _ when m % 1440 == 0 => $"-P{m / 1440}D",
        _ => $"-PT{m}M",
    };

    static string? Rule(Repeat r) => r switch
    {
        Repeat.Daily => "FREQ=DAILY",
        Repeat.Weekdays => "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR",
        Repeat.Weekly => "FREQ=WEEKLY",
        Repeat.Biweekly => "FREQ=WEEKLY;INTERVAL=2",
        Repeat.Monthly => "FREQ=MONTHLY",
        Repeat.Yearly => "FREQ=YEARLY",
        _ => null,
    };

    /// <summary>VTIMEZONE für eine IANA-Zone (aus den Regeln der Zone ab heute; reicht für Kalender-Apps).</summary>
    public static List<string> VTimeZone(string ianaId, TimeZoneInfo zone)
    {
        static string Off(TimeSpan o) => (o < TimeSpan.Zero ? "-" : "+") + o.Duration().ToString("hhmm", CultureInfo.InvariantCulture);
        var lines = new List<string> { "BEGIN:VTIMEZONE", "TZID:" + ianaId };
        // Umstellungen dieses Jahres suchen (die Regel-Objekte sind je nach System unterschiedlich aufgebaut)
        var year = DateTime.Today.Year;
        var trans = new List<(DateTime local, TimeSpan from, TimeSpan to)>();
        var t = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var prev = zone.GetUtcOffset(t);
        for (var h = t.AddHours(1); h.Year == year; h = h.AddHours(1))
        {
            var o = zone.GetUtcOffset(h);
            if (o == prev) continue;
            trans.Add((DateTime.SpecifyKind(h + prev, DateTimeKind.Unspecified), prev, o));
            prev = o;
        }
        if (trans.Count != 2)
        {
            var off = zone.GetUtcOffset(DateTime.UtcNow);
            lines.AddRange(["BEGIN:STANDARD", "DTSTART:19700101T000000", "TZOFFSETFROM:" + Off(off), "TZOFFSETTO:" + Off(off), "END:STANDARD"]);
        }
        else
            foreach (var (local, from, to) in trans)
            {
                var kind = to > from ? "DAYLIGHT" : "STANDARD";
                int week = local.Day + 7 > DateTime.DaysInMonth(local.Year, local.Month) ? -1 : (local.Day - 1) / 7 + 1;
                var wd = local.DayOfWeek.ToString()[..2].ToUpperInvariant();
                var first = new DateTime(1970, local.Month, 1);
                // erstes passendes Datum 1970 als DTSTART
                var d = week == -1 ? new DateTime(1970, local.Month, DateTime.DaysInMonth(1970, local.Month)) : first;
                while (d.DayOfWeek != local.DayOfWeek) d = week == -1 ? d.AddDays(-1) : d.AddDays(1);
                if (week > 1) d = d.AddDays(7 * (week - 1));
                lines.AddRange(["BEGIN:" + kind, $"DTSTART:{d:yyyyMMdd}T{local:HHmmss}", $"RRULE:FREQ=YEARLY;BYMONTH={local.Month};BYDAY={week}{wd}",
                    "TZOFFSETFROM:" + Off(from), "TZOFFSETTO:" + Off(to), "END:" + kind]);
            }
        lines.Add("END:VTIMEZONE");
        return lines;
    }

    // ---------- Anwenden ----------

    /// <summary>Neues Kalenderobjekt mit einem Termin.</summary>
    public static string Create(string uid, EventFields f, TimeZoneInfo? local = null, DateTime? nowUtc = null, string? me = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var ics = $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Tagwerk//DE\r\nCALSCALE:GREGORIAN\r\nBEGIN:VEVENT\r\nUID:{uid}\r\nCREATED:{Stamp(now)}\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        return Apply(ics, f, null, null, local, now, me);
    }

    /// <summary>
    /// Felder auf den Haupttermin anwenden. <paramref name="orig"/>: bisheriger Stand (nur Geändertes wird geschrieben; null = alles).
    /// <paramref name="shiftFrom"/>: bei Serien der Beginn des bearbeiteten Vorkommens – die ganze Serie wird um dieselbe Differenz verschoben.
    /// </summary>
    /// <param name="me">Eigene Kalenderadresse (Organisator bei Einladungen); ohne sie bleiben die Teilnehmer unverändert.</param>
    public static string Apply(string ics, EventFields f, EventFields? orig, DateTime? shiftFrom = null, TimeZoneInfo? local = null, DateTime? nowUtc = null, string? me = null)
    {
        local ??= TimeZoneInfo.Local;
        var now = nowUtc ?? DateTime.UtcNow;
        var root = Parse(ics);
        var cal = root.Children.FirstOrDefault(b => b.Name == "VCALENDAR") ?? throw new FormatException("Kein Kalender");
        var ev = cal.Children.FirstOrDefault(b => b.Name == "VEVENT" && b.Get("RECURRENCE-ID") == null)
            ?? throw new FormatException("Termin nicht lesbar");

        void Text(string name, string? v, string? old)
        {
            if (orig != null && (v ?? "") == (old ?? "")) return;
            if (string.IsNullOrWhiteSpace(v)) ev.Remove(name);
            else ev.Set(name, name + ":" + (name == "URL" ? v.Trim() : Escape(v.Trim())));
        }
        var title = string.IsNullOrWhiteSpace(f.Title) ? "(ohne Titel)" : f.Title.Trim();
        if (orig == null || title != orig.Title) ev.Set("SUMMARY", "SUMMARY:" + Escape(title));
        if (orig != null && (f.Location ?? "") != (orig.Location ?? "")) ev.Remove("X-APPLE-STRUCTURED-LOCATION");
        Text("LOCATION", f.Location, orig?.Location);
        Text("URL", f.Link, orig?.Link);
        Text("DESCRIPTION", f.Notes, orig?.Notes);

        // ---- Zeiten ----
        bool timeChanged = orig == null || f.Start != orig.Start || f.End != orig.End || f.AllDay != orig.AllDay;
        if (timeChanged)
        {
            DateTime start = f.Start, end = f.End;
            if (shiftFrom is { } sf && ev.Get("DTSTART") is { } ds && ReadTime(ds, local) is { } masterStart)
            {
                start = masterStart + (f.Start - sf);
                end = start + (f.End - f.Start);
                // anderer Wochentag/Monatstag: einfache Regel mitziehen (sonst bliebe die Serie am alten Tag)
                if (ev.Get("RRULE") is { } rr && start.Date != masterStart.Date)
                {
                    var wd = start.DayOfWeek.ToString()[..2].ToUpperInvariant();
                    rr = System.Text.RegularExpressions.Regex.Replace(rr, @"(?<=[:;]BYDAY=)(MO|TU|WE|TH|FR|SA|SU)(?=;|$)", wd);
                    rr = System.Text.RegularExpressions.Regex.Replace(rr, @"(?<=[:;]BYMONTHDAY=)\d{1,2}(?=;|$)", start.Day.ToString(CultureInfo.InvariantCulture));
                    ev.Set("RRULE", rr);
                }
            }
            if (f.AllDay)
            {
                start = start.Date;
                end = end.Date > start ? end.Date : start.AddDays(1);
                ev.Set("DTSTART", "DTSTART;VALUE=DATE:" + Date(start));
                ev.Set("DTEND", "DTEND;VALUE=DATE:" + Date(end));
            }
            else
            {
                // vorhandene Zeitzone behalten, sonst die eigene
                var oldTz = ev.Get("DTSTART") is { } o ? Param(o, "TZID") : null;
                var zone = FindZone(oldTz);
                string? tzid = zone != null ? oldTz : IanaId(local);
                zone ??= tzid != null ? FindZone(tzid) ?? local : null;
                if (tzid != null && zone != null)
                {
                    string W(DateTime t) => TimeZoneInfo.ConvertTime(t, local, zone).ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
                    ev.Set("DTSTART", $"DTSTART;TZID={tzid}:{W(start)}");
                    ev.Set("DTEND", $"DTEND;TZID={tzid}:{W(end)}");
                    bool have = cal.Children.Any(b => b.Name == "VTIMEZONE" && (b.Get("TZID") is { } t && ValueOf(t).Trim() == tzid));
                    if (!have)
                    {
                        var tzRoot = Parse(string.Join("\r\n", VTimeZone(tzid, zone)));
                        int first = cal.Items.FindIndex(i => i is Block);
                        cal.Items.Insert(first < 0 ? cal.Items.Count : first, tzRoot.Children.First());
                    }
                }
                else
                {
                    ev.Set("DTSTART", "DTSTART:" + Stamp(TimeZoneInfo.ConvertTimeToUtc(start, local)));
                    ev.Set("DTEND", "DTEND:" + Stamp(TimeZoneInfo.ConvertTimeToUtc(end, local)));
                }
            }
            ev.Remove("DURATION");
        }

        // ---- Wiederholung ----
        bool repChanged = orig == null || f.Repeat != orig.Repeat || f.RepeatUntil != orig.RepeatUntil || f.AllDay != orig.AllDay;
        if (f.Repeat != Repeat.Custom && repChanged)
        {
            ev.Remove("RRULE");
            if (Rule(f.Repeat) is { } rule)
            {
                if (f.RepeatUntil is { } u)
                {
                    var endOfDay = u.ToDateTime(new TimeOnly(23, 59, 59));
                    rule += ";UNTIL=" + (f.AllDay ? Date(endOfDay) : Stamp(TimeZoneInfo.ConvertTimeToUtc(endOfDay, local)));
                }
                ev.Set("RRULE", "RRULE:" + rule);
            }
            else
            {
                ev.Remove("EXDATE");
                ev.Remove("RDATE");
                // geänderte Einzeltermine der früheren Serie entfernen
                cal.Items.RemoveAll(i => i is Block b && b.Name == "VEVENT" && b != ev);
            }
        }

        // ---- Wegzeit (Apple) ----
        if (orig == null || f.TravelMin != orig.TravelMin)
        {
            ev.Remove("X-APPLE-TRAVEL-DURATION");
            ev.Remove("X-APPLE-TRAVEL-ADVISORY-BEHAVIOR");
            ev.Remove("X-APPLE-TRAVEL-START");
            if (f.TravelMin > 0 && !f.AllDay) ev.Set("X-APPLE-TRAVEL-DURATION", $"X-APPLE-TRAVEL-DURATION;VALUE=DURATION:PT{f.TravelMin}M");
        }

        // ---- Hinweise ----
        if (orig == null || !f.Alarms.SequenceEqual(orig.Alarms))
        {
            ev.Items.RemoveAll(i => i is Block { Name: "VALARM" });
            foreach (var m in f.Alarms.Distinct())
            {
                var a = new Block("VALARM");
                var id = Guid.NewGuid().ToString().ToUpperInvariant();
                a.Items.AddRange(["UID:" + id, "X-WR-ALARMUID:" + id, "ACTION:DISPLAY", "DESCRIPTION:Erinnerung", "TRIGGER:" + Minutes(m)]);
                ev.Items.Add(a);
            }
            // Wie das iPhone: „keine weiteren Standard-Hinweise“ – sonst hängt iCloud seine Standard-Erinnerung zusätzlich an
            var none = new Block("VALARM");
            var nid = Guid.NewGuid().ToString().ToUpperInvariant();
            none.Items.AddRange(["UID:" + nid, "X-WR-ALARMUID:" + nid, "ACTION:NONE", "TRIGGER;VALUE=DATE-TIME:19760401T005545Z"]);
            ev.Items.Add(none);
        }

        // ---- Eingeladene (nur wenn ich Organisator bin oder es noch keinen gibt) ----
        if (f.Attendees != null && !string.IsNullOrWhiteSpace(me) && (orig?.Attendees == null || !SameGuests(f.Attendees, orig.Attendees, me)))
        {
            var org = ev.Get("ORGANIZER") is { } ol ? Ics.Mailto(ValueOf(ol)) : null;
            if (org == null || org.Equals(me, StringComparison.OrdinalIgnoreCase))
            {
                var old = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var l in ev.Props.Where(l => NameOf(l) == "ATTENDEE")) old.TryAdd(Ics.Mailto(ValueOf(l)), l);
                ev.Remove("ATTENDEE");
                ev.Remove("ORGANIZER");
                var guests = Guests(f.Attendees, me);
                if (guests.Count > 0)
                {
                    ev.Add("ORGANIZER:mailto:" + me);
                    ev.Add("ATTENDEE;CUTYPE=INDIVIDUAL;ROLE=CHAIR;PARTSTAT=ACCEPTED:mailto:" + me);
                    foreach (var g in guests)
                    {
                        if (old.TryGetValue(g.Email, out var prev)) { ev.Add(prev); continue; }
                        var cn = string.IsNullOrWhiteSpace(g.Name) ? "" : $";CN=\"{g.Name.Replace("\"", "'").Trim()}\"";
                        ev.Add($"ATTENDEE{cn};CUTYPE=INDIVIDUAL;ROLE=REQ-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:{g.Email.Trim()}");
                    }
                }
            }
        }

        ev.Set("DTSTAMP", "DTSTAMP:" + Stamp(now));
        ev.Set("LAST-MODIFIED", "LAST-MODIFIED:" + Stamp(now));
        if (orig == null) ev.Set("SEQUENCE", "SEQUENCE:0");
        else
        {
            int.TryParse(ev.Get("SEQUENCE") is { } sq ? ValueOf(sq).Trim() : "0", out var seq);
            ev.Set("SEQUENCE", "SEQUENCE:" + (seq + 1));
        }

        var outLines = new List<string>();
        foreach (var i in root.Items)
            if (i is Block b) b.Write(outLines); else outLines.Add((string)i);
        return Join(outLines);
    }

    static readonly System.Text.RegularExpressions.Regex MailRx = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$");

    public static bool IsMail(string s) => MailRx.IsMatch(s.Trim());

    /// <summary>Gäste ohne mich selbst, ohne Doppelte und ungültige Adressen.</summary>
    static List<Attendee> Guests(IEnumerable<Attendee> list, string? me) => list
        .Where(a => IsMail(a.Email) && !a.Email.Trim().Equals(me?.Trim(), StringComparison.OrdinalIgnoreCase))
        .DistinctBy(a => a.Email.Trim().ToLowerInvariant()).ToList();

    static bool SameGuests(IEnumerable<Attendee> a, IEnumerable<Attendee> b, string? me) =>
        Guests(a, me).Select(x => x.Email.Trim().ToLowerInvariant()).ToHashSet()
            .SetEquals(Guests(b, me).Select(x => x.Email.Trim().ToLowerInvariant()));
}
