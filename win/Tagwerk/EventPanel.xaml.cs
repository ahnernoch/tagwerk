using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>Termin-Spalte rechts: ansehen, anlegen, ändern, löschen (wie src/Dialogs.tsx).</summary>
public partial class EventPanel : UserControl
{
    static readonly (Repeat r, string label)[] Repeats =
    [
        (Repeat.None, "Nie"), (Repeat.Daily, "Täglich"), (Repeat.Weekdays, "An Wochentagen (Mo–Fr)"), (Repeat.Weekly, "Wöchentlich"),
        (Repeat.Biweekly, "Alle 2 Wochen"), (Repeat.Monthly, "Monatlich"), (Repeat.Yearly, "Jährlich"),
    ];
    static readonly (int min, string label)[] Travel =
        [(0, "Ohne"), (5, "5 Minuten"), (15, "15 Minuten"), (30, "30 Minuten"), (60, "1 Stunde"), (90, "1,5 Stunden"), (120, "2 Stunden")];
    /// <summary>Feste Auswahl wie am iPhone (Minuten vor Beginn). Ganztägig: um 9:00.</summary>
    static readonly (int min, string label)[] AlarmsTimed =
    [
        (0, "Zum Ereigniszeitpunkt"), (5, "5 Minuten vorher"), (10, "10 Minuten vorher"), (15, "15 Minuten vorher"), (30, "30 Minuten vorher"),
        (60, "1 Stunde vorher"), (120, "2 Stunden vorher"), (1440, "1 Tag vorher"), (2880, "2 Tage vorher"), (10080, "1 Woche vorher"),
    ];
    static readonly (int min, string label)[] AlarmsAllDay =
        [(-540, "Am Tag des Ereignisses (9:00)"), (900, "1 Tag vorher (9:00)"), (2340, "2 Tage vorher (9:00)"), (9540, "1 Woche vorher (9:00)")];

    /// <summary>Speichern: Felder, Ziel-Kalender.</summary>
    public event Action<EventFields, string>? Saved;
    public event Action<CalEvent>? Deleted;
    public event Action? Closed;

    public CalEvent? Event { get; private set; }
    public bool IsNew { get; private set; }

    DateTime start, end;
    bool allDay, readOnly, busy;
    EventFields orig = new();
    List<CalendarInfo> writable = [];

    public EventPanel()
    {
        InitializeComponent();
        foreach (var (m, l) in Travel) TravelBox.Items.Add(new ComboBoxItem { Content = l, Tag = m });
        foreach (var t in new[] { StartTime, EndTime })
        {
            t.LostKeyboardFocus += (_, _) => TimeChanged(t);
            t.PreviewKeyDown += (_, e) => TimeKey(t, e);
            t.GotKeyboardFocus += (_, _) => t.SelectAll();
        }
        TitleBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { OnSave(this, new RoutedEventArgs()); e.Handled = true; } };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Closed?.Invoke(); e.Handled = true; }
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { OnSave(this, new RoutedEventArgs()); e.Handled = true; }
        };
        LinkBox.TextChanged += (_, _) => OpenLink.Visibility = IsHttp(LinkBox.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    static bool IsHttp(string s) => s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Panel füllen. ev = null bei neuem Termin.</summary>
    public void Open(CalEvent? ev, EventFields f, string calendarUrl, IEnumerable<CalendarInfo> calendars)
    {
        Event = ev;
        IsNew = ev == null;
        orig = f;
        var all = calendars.ToList();
        var cal = all.FirstOrDefault(c => c.Url == calendarUrl);
        readOnly = cal?.ReadOnly ?? false;
        writable = all.Where(c => !c.ReadOnly).ToList();
        bool series = !IsNew && ev!.Recurring;
        busy = true;

        Head.Text = IsNew ? "Neuer Termin" : readOnly ? "Ereignis" : "Bearbeiten";
        Hint.Text = readOnly
            ? (cal?.Kind == "birthdays" ? "Aus deinen iCloud-Kontakten – Geburtstage änderst du in den Kontakten." : "Abonnierter Kalender – nur zum Ansehen.")
            : series ? "Wiederkehrendes Ereignis: Änderungen gelten für alle Termine der Serie." : "";
        Hint.Visibility = Hint.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        Fields.IsEnabled = !readOnly;
        SaveBtn.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        SaveBtn.Content = IsNew ? "Hinzufügen" : "Speichern";
        CancelBtn.Content = readOnly ? "Schließen" : "Abbrechen";
        DeleteBtn.Visibility = IsNew || readOnly ? Visibility.Collapsed : Visibility.Visible;
        DeleteBtn.Content = series ? "Serie löschen" : "Ereignis löschen";
        Error.Visibility = Visibility.Collapsed;
        AttendeeHint.Text = ev?.AttendeeCount > 0 ? $"{ev.AttendeeCount} Teilnehmer – Einladungen bearbeiten kommt später, sie bleiben beim Speichern erhalten." : "";
        AttendeeHint.Visibility = AttendeeHint.Text == "" ? Visibility.Collapsed : Visibility.Visible;

        TitleBox.Text = f.Title;
        LocationBox.Text = f.Location ?? "";
        LinkBox.Text = f.Link ?? "";
        NotesBox.Text = f.Notes ?? "";
        start = f.Start; end = f.End; allDay = f.AllDay;
        AllDayBox.IsChecked = allDay;
        Select(TravelBox, f.TravelMin, Travel.Any(t => t.min == f.TravelMin) ? null : $"{f.TravelMin} Minuten");

        RepeatBox.Items.Clear();
        if (f.Repeat == Repeat.Custom) RepeatBox.Items.Add(new ComboBoxItem { Content = "Benutzerdefiniert (unverändert)", Tag = Repeat.Custom });
        foreach (var (r, l) in Repeats) RepeatBox.Items.Add(new ComboBoxItem { Content = l, Tag = r });
        Select(RepeatBox, f.Repeat);
        UntilMode.SelectedIndex = f.RepeatUntil != null ? 1 : 0;
        UntilDate.SelectedDate = f.RepeatUntil?.ToDateTime(TimeOnly.MinValue) ?? start.Date.AddDays(30);

        CalBox.Items.Clear();
        foreach (var c in writable)
        {
            var dup = writable.Count(x => x.Name == c.Name) > 1;
            CalBox.Items.Add(new ComboBoxItem { Content = dup ? $"{c.Name} · {c.AccountLabel}" : c.Name, Tag = c.Url });
        }
        CalBox.IsEnabled = !series;
        CalBox.ToolTip = series ? "Serien können nicht in einen anderen Kalender verschoben werden" : null;
        CalBox.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        CalName.Visibility = readOnly ? Visibility.Visible : Visibility.Collapsed;
        CalName.Text = cal?.Name ?? "";
        Select(CalBox, calendarUrl);
        CalDot.Fill = new SolidColorBrush(Theme.Parse(cal?.Color ?? "#a259d9"));

        FillAlarms(f.Alarms);
        busy = false;
        ShowTimes();
        UpdateRows();
        if (IsNew) Dispatcher.BeginInvoke(() => { TitleBox.Focus(); TitleBox.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    static void Select(ComboBox box, object value, string? customLabel = null)
    {
        foreach (ComboBoxItem i in box.Items)
            if (Equals(i.Tag, value)) { box.SelectedItem = i; return; }
        if (customLabel != null)
        {
            var it = new ComboBoxItem { Content = customLabel, Tag = value };
            box.Items.Add(it);
            box.SelectedItem = it;
        }
        else if (box.Items.Count > 0) box.SelectedIndex = 0;
    }

    static string CustomAlarm(int v) =>
        v < 0 ? $"{-v} Minuten danach" : v % 1440 == 0 ? $"{v / 1440} Tage vorher" : v % 60 == 0 ? $"{v / 60} Stunden vorher" : $"{v} Minuten vorher";

    void FillAlarms(IReadOnlyList<int> alarms)
    {
        busy = true;
        var list = allDay ? AlarmsAllDay : AlarmsTimed;
        foreach (var (box, idx) in new[] { (Alarm1, 0), (Alarm2, 1) })
        {
            box.Items.Clear();
            box.Items.Add(new ComboBoxItem { Content = "Ohne", Tag = null });
            foreach (var (m, l) in list) box.Items.Add(new ComboBoxItem { Content = l, Tag = m });
            if (idx < alarms.Count)
            {
                var v = alarms[idx];
                Select(box, v, list.Any(x => x.min == v) ? null : CustomAlarm(v));
            }
            else box.SelectedIndex = 0;
        }
        busy = false;
        UpdateRows();
    }

    List<int> Alarms() =>
        new[] { Alarm1, Alarm2 }.Select(b => (b.SelectedItem as ComboBoxItem)?.Tag).OfType<int>().Distinct().ToList();

    void UpdateRows()
    {
        TravelRow.Visibility = allDay ? Visibility.Collapsed : Visibility.Visible;
        StartTime.Visibility = EndTime.Visibility = allDay ? Visibility.Collapsed : Visibility.Visible;
        var rep = (RepeatBox.SelectedItem as ComboBoxItem)?.Tag as Repeat? ?? Repeat.None;
        UntilRow.Visibility = rep is Repeat.None or Repeat.Custom ? Visibility.Collapsed : Visibility.Visible;
        UntilDate.Visibility = UntilMode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        Alarm2Row.Visibility = (Alarm1.SelectedItem as ComboBoxItem)?.Tag is int || (Alarm2.SelectedItem as ComboBoxItem)?.Tag is int
            ? Visibility.Visible : Visibility.Collapsed;
        if (readOnly)
        {
            AlarmGroup.Visibility = Alarms().Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            LinkBox.Visibility = LinkBox.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
        else
        {
            AlarmGroup.Visibility = Visibility.Visible;
            LinkBox.Visibility = Visibility.Visible;
        }
    }

    // ---------- Zeiten ----------

    void ShowTimes()
    {
        busy = true;
        StartDate.SelectedDate = start.Date;
        EndDate.SelectedDate = allDay ? end.Date.AddDays(-1) : end.Date;
        StartTime.Text = start.ToString("HH:mm");
        EndTime.Text = end.ToString("HH:mm");
        busy = false;
    }

    /// <summary>„9“, „930“, „9:30“, „9.30“, „21 30“ → Uhrzeit.</summary>
    internal static TimeSpan? ParseTime(string s)
    {
        s = s.Trim().Replace('.', ':').Replace(' ', ':').Replace(',', ':');
        if (s.Length == 0) return null;
        int h, m = 0;
        if (s.Contains(':'))
        {
            var p = s.Split(':');
            if (!int.TryParse(p[0], out h) || (p[1].Length > 0 && !int.TryParse(p[1], out m))) return null;
        }
        else
        {
            if (!int.TryParse(s, out var n)) return null;
            if (s.Length <= 2) h = n; else { h = n / 100; m = n % 100; }
        }
        if (h is < 0 or > 24 || m is < 0 or > 59 || (h == 24 && m > 0)) return null;
        return new TimeSpan(h, m, 0);
    }

    void TimeChanged(TextBox t)
    {
        if (busy) return;
        var v = ParseTime(t.Text);
        if (v == null) { ShowTimes(); return; }
        if (t == StartTime)
        {
            var len = end - start;
            start = start.Date + v.Value;
            end = start + len;
        }
        else
        {
            end = end.Date + v.Value;
            if (end <= start && end.Date == start.Date && v.Value < start.TimeOfDay) end = end.AddDays(1); // über Mitternacht
        }
        ShowTimes();
    }

    void TimeKey(TextBox t, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { TimeChanged(t); e.Handled = true; return; }
        if (e.Key is not (Key.Up or Key.Down)) return;
        e.Handled = true;
        TimeChanged(t);
        var step = TimeSpan.FromMinutes(e.Key == Key.Up ? 15 : -15);
        if (t == StartTime) { start += step; end += step; }
        else if (end + step > start) end += step;
        ShowTimes();
        t.SelectAll();
    }

    void OnAllDay(object sender, RoutedEventArgs e)
    {
        allDay = AllDayBox.IsChecked == true;
        if (allDay)
        {
            var s = start.Date;
            var last = end.AddTicks(-1).Date;
            start = s;
            end = last >= s ? last.AddDays(1) : s.AddDays(1);
        }
        else
        {
            start = start.Date.AddHours(9);
            end = start.AddHours(1);
        }
        FillAlarms([]);
        ShowTimes();
        UpdateRows();
    }

    void OnStartDate(object? sender, SelectionChangedEventArgs e)
    {
        if (busy || StartDate.SelectedDate is not { } d) return;
        if (allDay)
        {
            var days = Math.Max(1, (int)Math.Round((end - start).TotalDays));
            start = d.Date;
            end = start.AddDays(days);
        }
        else
        {
            var len = end - start;
            start = d.Date + start.TimeOfDay;
            end = start + len;
        }
        ShowTimes();
    }

    void OnEndDate(object? sender, SelectionChangedEventArgs e)
    {
        if (busy || EndDate.SelectedDate is not { } d) return;
        end = allDay ? d.Date.AddDays(1) : d.Date + end.TimeOfDay;
        ShowTimes();
    }

    void OnRepeat(object sender, SelectionChangedEventArgs e) { if (!busy) UpdateRows(); }
    void OnUntilMode(object sender, SelectionChangedEventArgs e) { if (!busy) UpdateRows(); }
    void OnAlarm(object sender, SelectionChangedEventArgs e) { if (!busy) UpdateRows(); }

    void OnCalendar(object sender, SelectionChangedEventArgs e)
    {
        if ((CalBox.SelectedItem as ComboBoxItem)?.Tag is string url && writable.FirstOrDefault(c => c.Url == url) is { } c)
            CalDot.Fill = new SolidColorBrush(Theme.Parse(c.Color));
    }

    // ---------- Aktionen ----------

    void ShowError(string msg)
    {
        Error.Text = msg;
        Error.Visibility = Visibility.Visible;
    }

    void OnSave(object sender, RoutedEventArgs e)
    {
        if (readOnly) { Closed?.Invoke(); return; }
        // Uhrzeit-Feld mit Fokus noch übernehmen
        if (Keyboard.FocusedElement is TextBox t && (t == StartTime || t == EndTime)) TimeChanged(t);
        if (end <= start) { ShowError("Das Ende muss nach dem Beginn liegen."); return; }
        if ((CalBox.SelectedItem as ComboBoxItem)?.Tag is not string calUrl) { ShowError("Kein Kalender zum Speichern – bitte iCloud verbinden."); return; }
        var rep = (RepeatBox.SelectedItem as ComboBoxItem)?.Tag as Repeat? ?? Repeat.None;
        DateOnly? until = rep is not (Repeat.None or Repeat.Custom) && UntilMode.SelectedIndex == 1 && UntilDate.SelectedDate is { } u
            ? DateOnly.FromDateTime(u) : rep == Repeat.Custom ? orig.RepeatUntil : null;
        if (until != null && until < DateOnly.FromDateTime(start)) { ShowError("Die Wiederholung endet vor dem Beginn."); return; }
        var f = new EventFields
        {
            Title = string.IsNullOrWhiteSpace(TitleBox.Text) ? "Neues Ereignis" : TitleBox.Text.Trim(),
            Location = N(LocationBox.Text),
            Link = N(LinkBox.Text),
            Notes = N(NotesBox.Text),
            AllDay = allDay,
            Start = start,
            End = end,
            Repeat = rep,
            RepeatUntil = until,
            Alarms = Alarms(),
            TravelMin = allDay ? 0 : (TravelBox.SelectedItem as ComboBoxItem)?.Tag as int? ?? 0,
        };
        Saved?.Invoke(f, calUrl);
    }

    static string? N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Event == null) return;
        var q = Event.Recurring ? $"Alle Termine der Serie „{Event.Title}“ löschen?" : $"„{Event.Title}“ löschen?";
        if (MessageBox.Show(Window.GetWindow(this), q, "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Deleted?.Invoke(Event);
    }

    void OnClose(object sender, RoutedEventArgs e) => Closed?.Invoke();

    void OnOpenLink(object sender, RoutedEventArgs e)
    {
        if (IsHttp(LinkBox.Text)) Process.Start(new ProcessStartInfo(LinkBox.Text.Trim()) { UseShellExecute = true });
    }
}
