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
        (Repeat.None, L.T("Nie")), (Repeat.Daily, L.T("Täglich")), (Repeat.Weekdays, L.T("An Wochentagen (Mo–Fr)")), (Repeat.Weekly, L.T("Wöchentlich")),
        (Repeat.Biweekly, L.T("Alle 2 Wochen")), (Repeat.Monthly, L.T("Monatlich")), (Repeat.Yearly, L.T("Jährlich")),
    ];
    static readonly (int min, string label)[] Travel =
        [(0, L.T("Ohne")), (5, L.T("5 Minuten")), (15, L.T("15 Minuten")), (30, L.T("30 Minuten")), (60, L.T("1 Stunde")), (90, L.T("1,5 Stunden")), (120, L.T("2 Stunden"))];
    /// <summary>Feste Auswahl wie am iPhone (Minuten vor Beginn). Ganztägig: um 9:00.</summary>
    internal static readonly (int min, string label)[] AlarmsTimed =
    [
        (0, L.T("Zum Ereigniszeitpunkt")), (5, L.T("5 Minuten vorher")), (10, L.T("10 Minuten vorher")), (15, L.T("15 Minuten vorher")), (30, L.T("30 Minuten vorher")),
        (60, L.T("1 Stunde vorher")), (120, L.T("2 Stunden vorher")), (1440, L.T("1 Tag vorher")), (2880, L.T("2 Tage vorher")), (10080, L.T("1 Woche vorher")),
    ];
    static readonly (int min, string label)[] AlarmsAllDay =
        [(-540, L.T("Am Tag des Ereignisses (9:00)")), (900, L.T("1 Tag vorher (9:00)")), (2340, L.T("2 Tage vorher (9:00)")), (9540, L.T("1 Woche vorher (9:00)"))];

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
            if (e.Key == Key.Escape && GuestPopup.IsOpen) { GuestPopup.IsOpen = false; e.Handled = true; }
            else if (e.Key == Key.Escape) { Closed?.Invoke(); e.Handled = true; }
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

        Head.Text = L.T(IsNew ? "Neuer Termin" : readOnly ? "Ereignis" : "Bearbeiten");
        Hint.Text = readOnly
            ? L.T(cal?.Kind == "birthdays" ? "Aus deinen iCloud-Kontakten – Geburtstage änderst du in den Kontakten." : "Abonnierter Kalender – nur zum Ansehen.")
            : series ? L.T("Wiederkehrendes Ereignis: Änderungen gelten für alle Termine der Serie.") : "";
        Hint.Visibility = Hint.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        Fields.IsEnabled = !readOnly;
        SaveBtn.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        SaveBtn.Content = L.T(IsNew ? "Hinzufügen" : "Speichern");
        CancelBtn.Content = L.T(readOnly ? "Schließen" : "Abbrechen");
        DeleteBtn.Visibility = IsNew || readOnly ? Visibility.Collapsed : Visibility.Visible;
        DeleteBtn.Content = L.T(series ? "Serie löschen" : "Ereignis löschen");
        Error.Visibility = Visibility.Collapsed;
        OpenGuests(ev, f, cal);

        TitleBox.Text = f.Title;
        LocationBox.Text = f.Location ?? "";
        LinkBox.Text = f.Link ?? "";
        NotesBox.Text = f.Notes ?? "";
        start = f.Start; end = f.End; allDay = f.AllDay;
        AllDayBox.IsChecked = allDay;
        Select(TravelBox, f.TravelMin, Travel.Any(t => t.min == f.TravelMin) ? null : L.T("{0} Minuten", f.TravelMin));

        RepeatBox.Items.Clear();
        if (f.Repeat == Repeat.Custom) RepeatBox.Items.Add(new ComboBoxItem { Content = L.T("Benutzerdefiniert (unverändert)"), Tag = Repeat.Custom });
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
        CalBox.ToolTip = series ? L.T("Serien können nicht in einen anderen Kalender verschoben werden") : null;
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
        v < 0 ? L.T("{0} Minuten danach", -v) : v % 1440 == 0 ? L.T("{0} Tage vorher", v / 1440) : v % 60 == 0 ? L.T("{0} Stunden vorher", v / 60) : L.T("{0} Minuten vorher", v);

    void FillAlarms(IReadOnlyList<int> alarms)
    {
        busy = true;
        var list = allDay ? AlarmsAllDay : AlarmsTimed;
        foreach (var (box, idx) in new[] { (Alarm1, 0), (Alarm2, 1) })
        {
            box.Items.Clear();
            box.Items.Add(new ComboBoxItem { Content = L.T("Ohne"), Tag = null });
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
        TakePendingGuest();
        if (end <= start) { ShowError(L.T("Das Ende muss nach dem Beginn liegen.")); return; }
        if ((CalBox.SelectedItem as ComboBoxItem)?.Tag is not string calUrl) { ShowError(L.T("Kein Kalender zum Speichern – bitte ein Konto verbinden.")); return; }
        var rep = (RepeatBox.SelectedItem as ComboBoxItem)?.Tag as Repeat? ?? Repeat.None;
        DateOnly? until = rep is not (Repeat.None or Repeat.Custom) && UntilMode.SelectedIndex == 1 && UntilDate.SelectedDate is { } u
            ? DateOnly.FromDateTime(u) : rep == Repeat.Custom ? orig.RepeatUntil : null;
        if (until != null && until < DateOnly.FromDateTime(start)) { ShowError(L.T("Die Wiederholung endet vor dem Beginn.")); return; }
        var f = new EventFields
        {
            Title = string.IsNullOrWhiteSpace(TitleBox.Text) ? L.T("Neues Ereignis") : TitleBox.Text.Trim(),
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
            Attendees = guestsEditable ? [.. guests] : null,
        };
        Saved?.Invoke(f, calUrl);
    }

    static string? N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Event == null) return;
        var q = Event.Recurring ? L.T("Alle Termine der Serie „{0}“ löschen?", Event.Title) : L.T("„{0}“ löschen?", Event.Title);
        if (MessageBox.Show(Window.GetWindow(this), q, "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Deleted?.Invoke(Event);
    }

    void OnClose(object sender, RoutedEventArgs e) => Closed?.Invoke();

    void OnOpenLink(object sender, RoutedEventArgs e)
    {
        if (IsHttp(LinkBox.Text)) Process.Start(new ProcessStartInfo(LinkBox.Text.Trim()) { UseShellExecute = true });
    }

    // ---------- Eingeladene ----------

    /// <summary>Eigene Adressen (Organisator = ich?).</summary>
    public Func<HashSet<string>>? MyAddresses { get; set; }
    /// <summary>Vorschläge: zuletzt eingeladen + Kontakte.</summary>
    public Func<List<Contact>>? Remembered { get; set; }
    public Func<Task<List<Contact>>>? Contacts { get; set; }

    List<Attendee> guests = [];
    bool guestsEditable;
    List<Contact> people = [];
    List<Contact> sugg = [];
    int hi;

    static string Status(string s) => s switch
    {
        "accepted" => L.T("✓ zugesagt"),
        "declined" => L.T("✕ abgesagt"),
        "tentative" => L.T("? vielleicht"),
        "delegated" => L.T("weitergeleitet"),
        _ => L.T("… offen"),
    };

    void OpenGuests(CalEvent? ev, EventFields f, CalendarInfo? cal)
    {
        var mine = MyAddresses?.Invoke() ?? [];
        var org = ev?.Organizer;
        bool orgIsMe = org == null || mine.Contains(org);
        guestsEditable = !readOnly && orgIsMe;
        guests = (f.Attendees ?? []).Where(a => !mine.Contains(a.Email) && !a.Email.Equals(org, StringComparison.OrdinalIgnoreCase)).ToList();
        GuestGroup.Visibility = guestsEditable || guests.Count > 0 || !orgIsMe ? Visibility.Visible : Visibility.Collapsed;
        OrganizerText.Text = orgIsMe ? "" : L.T("Organisiert von {0} – nur der Organisator kann Gäste ändern.", org);
        OrganizerText.Visibility = orgIsMe ? Visibility.Collapsed : Visibility.Visible;
        GuestAdd.Visibility = guestsEditable ? Visibility.Visible : Visibility.Collapsed;
        GuestHint.Text = guestsEditable ? L.T("Die Einladungen verschickt {0} beim Speichern per E-Mail.", cal?.Kind == "google" ? "Google" : "iCloud") : "";
        GuestHint.Visibility = guestsEditable && guests.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        GuestBox.Text = "";
        GuestPopup.IsOpen = false;
        people = Remembered?.Invoke() ?? [];
        RenderGuests();
        if (guestsEditable && Contacts != null) _ = LoadContacts();
    }

    async Task LoadContacts()
    {
        try
        {
            var c = await Contacts!();
            var have = people.Select(p => p.Email.ToLowerInvariant()).ToHashSet();
            people = [.. people, .. c.Where(x => have.Add(x.Email.ToLowerInvariant()))];
        }
        catch { /* ohne Kontakte */ }
    }

    void RenderGuests()
    {
        GuestList.Children.Clear();
        foreach (var a in guests)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var av = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 8, 0) };
            av.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            av.Child = new TextBlock { Text = (a.Name ?? a.Email)[..1].ToUpper(L.Culture), FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(av);
            if (guestsEditable)
            {
                var del = new Button { Content = "✕", Style = (Style)FindResource("Ghost"), Padding = new Thickness(6, 0, 6, 0), ToolTip = L.T("Ausladen") };
                var email = a.Email;
                del.Click += (_, _) => { guests.RemoveAll(x => x.Email == email); RenderGuests(); };
                DockPanel.SetDock(del, Dock.Right);
                row.Children.Add(del);
            }
            var st = new TextBlock { Text = Status(a.Status), FontSize = 11, Margin = new Thickness(6, 0, 0, 0) };
            st.Foreground = a.Status switch
            {
                "accepted" => new SolidColorBrush(Theme.Parse(Theme.Dark ? "#6fd3a3" : "#30a46c")),
                "declined" => new SolidColorBrush(Theme.Parse(Theme.Dark ? "#ff8b98" : "#e5484d")),
                _ => (Brush)FindResource("Muted"),
            };
            DockPanel.SetDock(st, Dock.Right);
            row.Children.Add(st);
            row.Children.Add(new TextBlock { Text = a.Name != null ? $"{a.Name} <{a.Email}>" : a.Email, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = a.Email });
            GuestList.Children.Add(row);
        }
        GuestHint.Visibility = guestsEditable && guests.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        InviteBtn.IsEnabled = GuestBox.Text.Trim().Length > 0;
    }

    static string Plain(string s) => new string(s.Normalize(System.Text.NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();

    void OnGuestText(object sender, TextChangedEventArgs e)
    {
        InviteBtn.IsEnabled = GuestBox.Text.Trim().Length > 0;
        var q = Plain(GuestBox.Text.Trim());
        var taken = guests.Select(g => g.Email.ToLowerInvariant()).ToHashSet();
        sugg = q.Length == 0 ? [] : people
            .Where(p => !taken.Contains(p.Email.ToLowerInvariant()) && (Plain(p.Name).Contains(q) || p.Email.ToLowerInvariant().Contains(q)))
            .Take(6).ToList();
        hi = 0;
        ShowSugg();
    }

    void ShowSugg()
    {
        GuestSugg.Children.Clear();
        for (int i = 0; i < sugg.Count; i++)
        {
            var p = sugg[i];
            var row = new StackPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 1, 0, 1) };
            if (i == hi) row.SetResourceReference(BackgroundProperty, "Line2");
            row.Children.Add(new TextBlock { Text = p.Name.Length > 0 ? p.Name : p.Email, FontSize = 13, Margin = new Thickness(8, 4, 8, 0) });
            var mail = new TextBlock { Text = p.Email, FontSize = 11, Margin = new Thickness(8, 0, 8, 4) };
            mail.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            row.Children.Add(mail);
            row.MouseLeftButtonUp += (_, _) => Pick(p);
            GuestSugg.Children.Add(row);
        }
        GuestPopup.IsOpen = sugg.Count > 0;
    }

    void Pick(Contact p)
    {
        if (!guests.Any(g => g.Email.Equals(p.Email, StringComparison.OrdinalIgnoreCase)))
            guests.Add(new Attendee(p.Email, p.Name.Length > 0 ? p.Name : null));
        GuestBox.Text = "";
        GuestPopup.IsOpen = false;
        RenderGuests();
        GuestBox.Focus();
    }

    void AddTyped()
    {
        var mails = System.Text.RegularExpressions.Regex.Split(GuestBox.Text, @"[\s,;<>]+").Where(IcsWriter.IsMail).ToList();
        if (mails.Count == 0)
        {
            if (sugg.Count > 0) Pick(sugg[Math.Clamp(hi, 0, sugg.Count - 1)]);
            else ShowError(L.T("Bitte eine E-Mail-Adresse eingeben."));
            return;
        }
        foreach (var m in mails)
            if (!guests.Any(g => g.Email.Equals(m, StringComparison.OrdinalIgnoreCase)))
                guests.Add(new Attendee(m, people.FirstOrDefault(p => p.Email.Equals(m, StringComparison.OrdinalIgnoreCase))?.Name is { Length: > 0 } n ? n : null));
        GuestBox.Text = "";
        GuestPopup.IsOpen = false;
        Error.Visibility = Visibility.Collapsed;
        RenderGuests();
    }

    void OnInvite(object sender, RoutedEventArgs e) => AddTyped();

    void OnGuestKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { if (GuestPopup.IsOpen && sugg.Count > 0) Pick(sugg[hi]); else AddTyped(); e.Handled = true; }
        else if (e.Key == Key.Escape && GuestPopup.IsOpen) { GuestPopup.IsOpen = false; e.Handled = true; }
        else if (e.Key == Key.Down && sugg.Count > 0) { hi = (hi + 1) % sugg.Count; ShowSugg(); e.Handled = true; }
        else if (e.Key == Key.Up && sugg.Count > 0) { hi = (hi - 1 + sugg.Count) % sugg.Count; ShowSugg(); e.Handled = true; }
    }

    /// <summary>Text im Gäste-Feld noch nicht übernommen? Dann beim Speichern mitnehmen.</summary>
    void TakePendingGuest()
    {
        if (guestsEditable && GuestBox.Text.Trim().Length > 0 && System.Text.RegularExpressions.Regex.Split(GuestBox.Text, @"[\s,;<>]+").Any(IcsWriter.IsMail)) AddTyped();
    }
}
