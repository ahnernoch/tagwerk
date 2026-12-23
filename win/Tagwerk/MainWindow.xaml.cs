using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Tagwerk.Core;

namespace Tagwerk;

public partial class MainWindow : Window
{
    const double PanelWidth = 380;
    readonly SyncService sync = new(new DpapiAccountStore(), new JsonSubStore());
    readonly UiPrefs prefs = UiPrefs.Load();
    readonly HashSet<string> hidden;
    readonly Dictionary<DateTime, List<CalEvent>> cache = new();
    readonly HashSet<DateTime> stale = []; // veraltet: wird beim nächsten Anzeigen neu geladen, bis dahin alter Stand
    readonly DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    double? panelShiftLeft; // um so viel wurde das Fenster für die Termin-Spalte nach links geschoben
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(5) };
    DateTime cursor = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    int version; // verwirft Antworten auf veraltete Anfragen
    bool syncing;

    public MainWindow()
    {
        InitializeComponent();
        hidden = [.. prefs.Hidden];
        RestorePlacement();
        Theme.DarkTitleBar(this);
        Month.Step += d => Go(cursor.AddMonths(d));
        Month.Open += ev => OpenEvent(ev);
        Month.NewOn += day => NewEvent(day.AddHours(9), day.AddHours(10), false);
        Month.Move += (ev, days) => MoveEvent(ev, days);
        Month.ContextEvent += ShowEventMenu;
        Month.ContextDay += ShowDayMenu;
        Panel.Closed += ClosePanel;
        Panel.Saved += SavePanel;
        Panel.Deleted += ev => { ClosePanel(); _ = DeleteEvent(ev); };
        toastTimer.Tick += (_, _) => { Toast.Visibility = Visibility.Collapsed; toastTimer.Stop(); };
        timer.Tick += async (_, _) => await RefreshAll(quiet: true);
        Loaded += async (_, _) =>
        {
            Render();
            UpdateSidebar();
            if (sync.HasSources) await RefreshAll();
            timer.Start();
        };
        PreviewKeyDown += OnKey;
        // Hell/Dunkel von Windows live übernehmen
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
            Dispatcher.Invoke(() =>
            {
                var dark = Theme.SystemIsDark();
                if (dark == Theme.Dark) return;
                Theme.Apply(dark);
                Render();
                UpdateSidebar();
            });
        };
    }

    // ---------- Navigation ----------
    void Go(DateTime month)
    {
        cursor = new DateTime(month.Year, month.Month, 1);
        _ = LoadRange();
    }
    void OnToday(object s, RoutedEventArgs e) => Go(DateTime.Today);
    void OnPrev(object s, RoutedEventArgs e) => Go(cursor.AddMonths(-1));
    void OnNext(object s, RoutedEventArgs e) => Go(cursor.AddMonths(1));
    async void OnRefresh(object s, RoutedEventArgs e) => await RefreshAll();

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { OnNew(this, e); e.Handled = true; return; }
        if (e.OriginalSource is TextBox or PasswordBox or ComboBox or ComboBoxItem || Panel.IsKeyboardFocusWithin) return;
        switch (e.Key)
        {
            case Key.Left or Key.PageUp: Go(cursor.AddMonths(-1)); break;
            case Key.Right or Key.PageDown: Go(cursor.AddMonths(1)); break;
            case Key.T or Key.Home: Go(DateTime.Today); break;
            case Key.F5: _ = RefreshAll(); break;
            default: return;
        }
        e.Handled = true;
    }

    // ---------- Laden ----------
    static (DateTime from, DateTime to) RangeOf(DateTime month)
    {
        var days = Dates.MonthGrid(month);
        return (days[0], days[^1].AddDays(1));
    }

    async Task RefreshAll(bool quiet = false)
    {
        if (syncing || !sync.HasSources) { UpdateSidebar(); return; }
        syncing = true;
        if (!quiet) Badge("syncing", "Abgleich …");
        try
        {
            await sync.LoadCalendarsAsync(force: !quiet);
            Invalidate();
            await LoadRange(quiet);
        }
        finally { syncing = false; UpdateSidebar(); }
    }

    async Task LoadRange(bool quiet = false)
    {
        var my = ++version;
        var month = cursor;
        var (from, to) = RangeOf(month);
        Render();
        if (!sync.HasSources) return;
        if (!cache.ContainsKey(from) || stale.Contains(from))
        {
            if (!quiet) Badge("syncing", "Abgleich …");
            try
            {
                cache[from] = await sync.LoadEventsAsync(from, to);
                stale.Remove(from);
                Badge("ok", "aktuell");
            }
            catch (Exception)
            {
                Badge("error", "Fehler");
            }
            ShowErrors();
            if (my != version) return; // inzwischen weitergeblättert
            Render();
        }
        _ = Prefetch(month.AddMonths(1));
        _ = Prefetch(month.AddMonths(-1));
    }

    async Task Prefetch(DateTime month)
    {
        var (from, to) = RangeOf(month);
        if (cache.ContainsKey(from) && !stale.Contains(from)) return;
        try { cache[from] = await sync.LoadEventsAsync(from, to); stale.Remove(from); }
        catch { /* beim Anzeigen erneut versuchen */ }
    }

    void Render()
    {
        MonthTitle.Text = cursor.ToString("MMMM yyyy", App.De);
        var (from, _) = RangeOf(cursor);
        Month.SelectedId = Panel.Visibility == Visibility.Visible ? Panel.Event?.Id : null;
        Month.Show(cursor, cache.TryGetValue(from, out var l) ? l : [], sync.Calendars, hidden);
        Welcome.Visibility = sync.HasSources ? Visibility.Collapsed : Visibility.Visible;
    }

    void Badge(string kind, string text)
    {
        SyncText.Text = text;
        (string bg, string fg) = kind switch
        {
            "ok" => (Theme.Dark ? "#1d3a2c" : "#dff5ea", Theme.Dark ? "#6fd3a3" : "#1d7a52"),
            "error" => (Theme.Dark ? "#4a2328" : "#fde3e6", Theme.Dark ? "#ff8b98" : "#c22f40"),
            _ => ("", ""),
        };
        if (kind == "syncing")
        {
            SyncBadge.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            SyncText.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        }
        else
        {
            SyncBadge.Background = new SolidColorBrush(Theme.Parse(bg));
            SyncText.Foreground = new SolidColorBrush(Theme.Parse(fg));
        }
    }

    void ShowErrors()
    {
        var msgs = sync.Accounts.Where(a => sync.Errors.ContainsKey(a.Id)).Select(a => $"{a.Label}: {sync.Errors[a.Id]}")
            .Concat(sync.Subscriptions.Where(x => sync.SubErrors.ContainsKey(x.Id)).Select(x => $"Abo „{x.Name}“: {sync.SubErrors[x.Id]}")).ToList();
        ErrorText.Text = string.Join("\n", msgs);
        ErrorBar.Visibility = msgs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- Seitenleiste ----------
    void UpdateSidebar()
    {
        CalList.Children.Clear();
        foreach (var group in sync.Calendars.GroupBy(c => c.AccountLabel))
        {
            if (sync.Accounts.Count > 1)
            {
                var h = new TextBlock { Text = group.Key, FontSize = 11, Margin = new Thickness(0, 4, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis };
                h.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                CalList.Children.Add(h);
            }
            foreach (var c in group) CalList.Children.Add(CalRow(c));
        }
        if (sync.Calendars.Count == 0)
        {
            var t = new TextBlock { Text = !sync.HasSources ? "Noch kein Konto verbunden." : "Keine Kalender geladen.", FontSize = 12, TextWrapping = TextWrapping.Wrap };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            CalList.Children.Add(t);
        }

        AccountList.Children.Clear();
        foreach (var a in sync.Accounts)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var del = new Button { Content = "Abmelden", FontSize = 11, Padding = new Thickness(6, 1, 6, 1), Style = (Style)FindResource("Ghost") };
            del.Click += (_, _) => Logout(a);
            DockPanel.SetDock(del, Dock.Right);
            row.Children.Add(del);
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = a.Label, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = "iCloud: " + a.Label });
            if (sync.Errors.TryGetValue(a.Id, out var err))
            {
                var t = new TextBlock { Text = err, FontSize = 11, TextWrapping = TextWrapping.Wrap };
                t.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
                info.Children.Add(t);
            }
            row.Children.Add(info);
            AccountList.Children.Add(row);
        }
        SyncBadge.Visibility = sync.HasSources ? Visibility.Visible : Visibility.Collapsed;
    }

    FrameworkElement CalRow(CalendarInfo c)
    {
        var color = new SolidColorBrush(Theme.Parse(c.Color));
        bool on = !hidden.Contains(c.Url);
        var dot = new Ellipse { Width = 11, Height = 11, Stroke = color, StrokeThickness = 2, Fill = on ? color : Brushes.Transparent, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = c.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (!on) name.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 3, 0, 3), ToolTip = on ? "Ausblenden" : "Einblenden" };
        row.Children.Add(dot);
        row.Children.Add(name);
        if (c.Kind == "sub" && sync.Subscriptions.FirstOrDefault(x => SyncService.SubPrefix + x.Id == c.Url) is { } sub)
        {
            var menu = new ContextMenu();
            menu.Items.Add(Item("Abo entfernen", () => RemoveSub(sub)));
            row.ContextMenu = menu;
            row.ToolTip = (on ? "Ausblenden" : "Einblenden") + "\n" + sub.Url + "\nRechtsklick: Abo entfernen";
        }
        row.MouseLeftButtonUp += (_, _) =>
        {
            if (!hidden.Remove(c.Url)) hidden.Add(c.Url);
            prefs.Hidden = [.. hidden];
            prefs.Save();
            UpdateSidebar();
            Render();
        };
        return row;
    }

    // ---------- Konten ----------
    async void OnLogin(object s, RoutedEventArgs e)
    {
        var w = new LoginWindow(sync) { Owner = this };
        if (w.ShowDialog() != true) return;
        await RefreshAll();
    }

    void Logout(Account a)
    {
        if (MessageBox.Show(this, $"{a.Label} abmelden?\nDie Termine bleiben in iCloud, sie werden hier nur nicht mehr angezeigt.",
                "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        sync.RemoveAccount(a.Id);
        cache.Clear();
        ClosePanel();
        _ = RefreshAll();
        if (!sync.HasSources) { UpdateSidebar(); Render(); ShowErrors(); }
    }

    // ---------- Termine bearbeiten ----------

    void Invalidate() { foreach (var k in cache.Keys) stale.Add(k); }

    List<CalendarInfo> Writable => sync.Calendars.Where(c => !c.ReadOnly).ToList();

    string? DefaultCalendar()
    {
        var w = Writable;
        return w.FirstOrDefault(c => c.Url == prefs.DefaultCalendar)?.Url ?? w.FirstOrDefault(c => !hidden.Contains(c.Url))?.Url ?? w.FirstOrDefault()?.Url;
    }

    void ShowToast(string text)
    {
        ToastText.Text = text;
        Toast.Visibility = Visibility.Visible;
        toastTimer.Stop();
        toastTimer.Start();
    }

    void OnNew(object s, RoutedEventArgs e)
    {
        // nächste halbe Stunde (im angezeigten Monat sonst 9:00 am Ersten)
        var inMonth = DateTime.Today.Year == cursor.Year && DateTime.Today.Month == cursor.Month;
        var b = inMonth ? DateTime.Now.AddMinutes(30) : cursor.AddHours(9);
        var st = b.Date.AddMinutes(Math.Ceiling(b.TimeOfDay.TotalMinutes / 30) * 30);
        NewEvent(st, st.AddHours(1), false);
    }

    void NewEvent(DateTime start, DateTime end, bool allDay, EventFields? copy = null)
    {
        var cal = DefaultCalendar();
        if (cal == null) { ShowToast("Zum Anlegen zuerst iCloud verbinden (Abos sind nur zum Ansehen)."); return; }
        var f = copy ?? new EventFields { Start = start, End = end, AllDay = allDay };
        ShowPanel(null, f, cal);
    }

    void OpenEvent(CalEvent ev) => ShowPanel(ev, ev.ToFields(), ev.CalendarUrl);

    void ShowPanel(CalEvent? ev, EventFields f, string calUrl)
    {
        if (Panel.Visibility != Visibility.Visible)
        {
            // Fenster wird breiter, der Kalender behält seine Breite
            if (WindowState == WindowState.Normal)
            {
                var wa = SystemParameters.WorkArea;
                Width += PanelWidth;
                var over = Left + Width - wa.Right;
                panelShiftLeft = over > 0 ? Math.Min(over, Left - wa.Left) : 0;
                Left -= panelShiftLeft.Value;
            }
            else panelShiftLeft = null;
            PanelCol.Width = new GridLength(PanelWidth);
            Panel.Visibility = Visibility.Visible;
        }
        Panel.Open(ev, f, calUrl, sync.Calendars);
        Render();
    }

    void ClosePanel()
    {
        if (Panel.Visibility != Visibility.Visible) return;
        Panel.Visibility = Visibility.Collapsed;
        PanelCol.Width = new GridLength(0);
        if (WindowState == WindowState.Normal && panelShiftLeft != null)
        {
            Width = Math.Max(MinWidth, Width - PanelWidth);
            Left += panelShiftLeft.Value;
        }
        panelShiftLeft = null;
        Render();
        Month.Focus();
    }

    /// <summary>Änderung schreiben: sofort anzeigen (optimistisch), dann zum Server, danach neu laden.</summary>
    async Task Write(Func<Task> op, string fail, Func<CalEvent, CalEvent?>? optimistic = null)
    {
        if (optimistic != null)
        {
            foreach (var k in cache.Keys.ToList())
                cache[k] = cache[k].Select(optimistic).OfType<CalEvent>().ToList();
            Render();
        }
        try { await op(); }
        catch (Exception ex) { ShowToast(fail + ex.Message); }
        Invalidate();
        await LoadRange(quiet: true);
    }

    void SavePanel(EventFields f, string calUrl)
    {
        var ev = Panel.Event;
        ClosePanel();
        prefs.DefaultCalendar = calUrl;
        prefs.Save();
        if (ev == null)
        {
            var tmp = new CalEvent { Id = "neu:" + Guid.NewGuid(), Url = "", CalendarUrl = calUrl, Title = f.Title, Start = f.Start, End = f.End, AllDay = f.AllDay };
            var (from, _) = RangeOf(cursor);
            if (cache.TryGetValue(from, out var l)) { cache[from] = [.. l, tmp]; Render(); }
            _ = Write(() => sync.CreateAsync(calUrl, f), "Nicht gespeichert: ");
            return;
        }
        // Serie: nur das Vorkommen sofort anzeigen, der Rest kommt mit dem Neuladen
        _ = Write(() => sync.UpdateAsync(ev, f, calUrl), "Nicht gespeichert: ",
            e => e.Id == ev.Id ? e with { Title = f.Title, Start = f.Start, End = f.End, AllDay = f.AllDay, CalendarUrl = calUrl, Location = f.Location } : e);
    }

    void MoveEvent(CalEvent ev, int days)
    {
        if (ev.Recurring) return;
        var f = ev.ToFields() with { Start = ev.Start.AddDays(days), End = ev.End.AddDays(days) };
        _ = Write(() => sync.UpdateAsync(ev, f), "Nicht verschoben: ",
            e => e.Url == ev.Url ? e with { Start = f.Start, End = f.End } : e);
    }

    Task DeleteEvent(CalEvent ev) =>
        Write(() => sync.DeleteAsync(ev), "Nicht gelöscht: ", e => e.Url == ev.Url ? null : e);

    bool ConfirmDelete(CalEvent ev) =>
        MessageBox.Show(this, ev.Recurring ? $"Alle Termine der Serie „{ev.Title}“ löschen?" : $"„{ev.Title}“ löschen?",
            "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;

    static MenuItem Item(string text, Action act, bool danger = false)
    {
        var m = new MenuItem { Header = text };
        if (danger) m.Foreground = new SolidColorBrush(Color.FromRgb(0xe5, 0x48, 0x4d));
        m.Click += (_, _) => act();
        return m;
    }

    void ShowMenu(params MenuItem[] items)
    {
        var menu = new ContextMenu { PlacementTarget = this, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        foreach (var i in items) menu.Items.Add(i);
        menu.IsOpen = true;
    }

    void ShowEventMenu(CalEvent ev)
    {
        bool ro = sync.Calendars.FirstOrDefault(c => c.Url == ev.CalendarUrl)?.ReadOnly ?? true;
        var items = new List<MenuItem> { Item("Öffnen", () => OpenEvent(ev)) };
        if (!ro)
        {
            items.Add(Item("Duplizieren", () => NewEvent(ev.Start, ev.End, ev.AllDay,
                ev.ToFields() with { Title = ev.Title + " (Kopie)", Repeat = Repeat.None, RepeatUntil = null })));
            items.Add(Item(ev.Recurring ? "Serie löschen" : "Löschen", () =>
            {
                if (!ConfirmDelete(ev)) return;
                if (Panel.Event?.Url == ev.Url) ClosePanel();
                _ = DeleteEvent(ev);
            }, true));
        }
        ShowMenu([.. items]);
    }

    void ShowDayMenu(DateTime day) => ShowMenu(
        Item("Neuer Termin um 9:00", () => NewEvent(day.AddHours(9), day.AddHours(10), false)),
        Item("Ganztägiger Termin", () => NewEvent(day, day.AddDays(1), true)));

    // ---------- Abos ----------

    async void OnAddSub(object s, RoutedEventArgs e)
    {
        var w = new SubWindow(sync) { Owner = this };
        if (w.ShowDialog() != true) return;
        await RefreshAll();
    }

    void RemoveSub(Subscription sub)
    {
        if (MessageBox.Show(this, $"Abo „{sub.Name}“ entfernen?", "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        sync.RemoveSubscription(sub.Id);
        hidden.Remove(SyncService.SubPrefix + sub.Id);
        foreach (var k in cache.Keys.ToList()) cache[k] = cache[k].Where(x => x.CalendarUrl != SyncService.SubPrefix + sub.Id).ToList();
        UpdateSidebar();
        Render();
        ShowErrors();
    }

    // ---------- Fenster ----------
    void RestorePlacement()
    {
        if (prefs.Width is { } w && prefs.Height is { } h && prefs.Left is { } l && prefs.Top is { } t)
        {
            // nur übernehmen, wenn das Fenster auf dem Bildschirm liegt
            var vs = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (vs.IntersectsWith(new Rect(l, t, w, h)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l; Top = t; Width = w; Height = h;
            }
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (prefs.Maximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (Panel.Visibility == Visibility.Visible) ClosePanel();
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        prefs.Left = r.Left; prefs.Top = r.Top; prefs.Width = r.Width; prefs.Height = r.Height;
        prefs.Maximized = WindowState == WindowState.Maximized;
        prefs.Save();
        base.OnClosing(e);
    }
}
