using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Tagwerk.Core;

namespace Tagwerk;

public enum ViewKind { Day, ThreeDay, Week, Month }

public partial class MainWindow : Window
{
    const double PanelWidth = 380;
    readonly SyncService sync = App.Sync;
    readonly UiPrefs prefs = App.Prefs;
    DateTime lastRefresh;
    readonly HashSet<string> hidden;
    readonly Dictionary<DateTime, List<CalEvent>> cache = new();
    readonly HashSet<DateTime> stale = []; // veraltet: wird beim nächsten Anzeigen neu geladen, bis dahin alter Stand
    readonly DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    double? panelShiftLeft; // um so viel wurde das Fenster für die Termin-Spalte nach links geschoben
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(5) };
    DateTime cursor = DateTime.Today; // ausgewählter Tag (Monatsansicht: sein Monat)
    ViewKind view;
    readonly DispatcherTimer searchTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    List<CalEvent>? searchPool; // Termine ±1 Jahr für die Suche, wird bei Änderungen verworfen
    bool searchLoading;
    int version; // verwirft Antworten auf veraltete Anfragen
    bool syncing;

    public MainWindow()
    {
        InitializeComponent();
        hidden = [.. prefs.Hidden];
        ApplyPrefs();
        Panel.MyAddresses = sync.MyAddresses;
        Panel.Remembered = () => prefs.Guests;
        Panel.Contacts = () => sync.ContactsAsync();
        RestorePlacement();
        Theme.DarkTitleBar(this);
        view = Enum.TryParse<ViewKind>(prefs.View, out var v) ? v : ViewKind.Week;
        Month.Step += d => Go(MonthOf(cursor).AddMonths(d));
        Month.DayClick += day => { cursor = day; SetView(ViewKind.Day); };
        Week.Open += ev => OpenEvent(ev);
        Week.Change += ChangeTimes;
        Week.Create += (st, en) => NewEvent(st, en, false);
        Week.CreateAllDay += day => NewEvent(day, day.AddDays(1), true);
        Week.ContextEvent += ShowEventMenu;
        Week.ContextTime += ShowTimeMenu;
        Week.ContextDay += ShowDayMenu;
        Week.DayClick += day => { cursor = day; SetView(ViewKind.Day); };
        searchTimer.Tick += (_, _) => { searchTimer.Stop(); _ = RunSearch(); };
        Month.Open += ev => OpenEvent(ev);
        Month.NewOn += day => NewEvent(day.AddHours(9), day.AddHours(10), false);
        Month.Move += (ev, days) => MoveEvent(ev, days);
        Month.ContextEvent += ShowEventMenu;
        Month.ContextDay += ShowDayMenu;
        Panel.Closed += ClosePanel;
        Panel.Saved += SavePanel;
        Panel.Deleted += ev => { ClosePanel(); _ = DeleteEvent(ev); };
        toastTimer.Tick += (_, _) => { Toast.Visibility = Visibility.Collapsed; toastTimer.Stop(); };
        // im Hintergrund (Fenster zu) gleicht nur Background ab; beim Wiederöffnen nachholen
        timer.Tick += async (_, _) => { if (IsVisible) await RefreshAll(quiet: true); };
        IsVisibleChanged += async (_, _) =>
        {
            if (IsVisible && IsLoaded && DateTime.Now - lastRefresh > TimeSpan.FromMinutes(5)) await RefreshAll(quiet: true);
        };
        Loaded += async (_, _) =>
        {
            Render();
            UpdateSidebar();
            if (sync.HasSources) await RefreshAll();
            timer.Start();
        };
        PreviewKeyDown += OnKey;
    }

    void ApplyPrefs()
    {
        Week.WorkStart = prefs.WorkStart;
        Week.WorkEnd = prefs.WorkEnd;
        Month.WeekNumbers = prefs.WeekNumbers;
    }

    /// <summary>Einstellungen geändert (reload: Konten/Abos – neu abgleichen).</summary>
    public void SettingsChanged(bool reload)
    {
        ApplyPrefs();
        hidden.Clear();
        hidden.UnionWith(prefs.Hidden);
        if (reload)
        {
            cache.Clear();
            searchPool = null;
            if (Panel.Visibility == Visibility.Visible) ClosePanel();
            _ = RefreshAll();
            ShowErrors();
        }
        UpdateSidebar();
        Render();
    }

    void OnSettings(object s, RoutedEventArgs e) => App.ShowSettings("allgemein");
    void OnAccounts(object s, RoutedEventArgs e) => App.ShowSettings("konten");

    async void OnGoogle(object s, RoutedEventArgs e)
    {
        if (new GoogleWindow(sync) { Owner = this }.ShowDialog() != true) return;
        await RefreshAll();
        App.DataChanged();
    }

    /// <summary>Windows hat zwischen Hell und Dunkel gewechselt (von App gemeldet).</summary>
    public void ThemeChanged()
    {
        Theme.DarkTitleBar(this);
        Render();
        UpdateSidebar();
    }

    /// <summary>Von Widget oder Benachrichtigung: zum Tag springen und den Termin öffnen.</summary>
    public void GoTo(CalEvent ev)
    {
        if (Panel.Visibility == Visibility.Visible) ClosePanel();
        Go(ev.Start.Date);
        OpenEvent(ev);
    }

    // ---------- Navigation ----------
    static DateTime MonthOf(DateTime d) => new(d.Year, d.Month, 1);

    void Go(DateTime day)
    {
        cursor = day.Date;
        _ = LoadRange();
    }

    void Step(int dir) => Go(view switch
    {
        ViewKind.Month => MonthOf(cursor).AddMonths(dir),
        ViewKind.Week => cursor.AddDays(7 * dir),
        ViewKind.ThreeDay => cursor.AddDays(3 * dir),
        _ => cursor.AddDays(dir),
    });

    void SetView(ViewKind v)
    {
        view = v;
        prefs.View = v.ToString();
        prefs.Save();
        _ = LoadRange();
    }

    void OnView(object s, RoutedEventArgs e) => SetView(Enum.Parse<ViewKind>((string)((Button)s).Tag));

    /// <summary>Die angezeigten Tage.</summary>
    DateTime[] Days() => view switch
    {
        ViewKind.Month => Dates.MonthGrid(cursor),
        ViewKind.Week => Enumerable.Range(0, 7).Select(i => Dates.StartOfWeek(cursor).AddDays(i)).ToArray(),
        ViewKind.ThreeDay => [cursor, cursor.AddDays(1), cursor.AddDays(2)],
        _ => [cursor],
    };

    /// <summary>Monate, deren Raster (Cache-Einheit) die angezeigten Tage abdecken.</summary>
    List<DateTime> MonthsShown()
    {
        if (view == ViewKind.Month) return [MonthOf(cursor)];
        var d = Days();
        return new[] { MonthOf(d[0]), MonthOf(d[^1]) }.Distinct().ToList();
    }

    List<CalEvent> EventsShown() => MonthsShown()
        .SelectMany(m => cache.TryGetValue(RangeOf(m).from, out var l) ? l : [])
        .DistinctBy(e => e.Id).ToList();

    string ViewTitle()
    {
        if (view == ViewKind.Month) return cursor.ToString("MMMM yyyy", L.Culture);
        if (view == ViewKind.Day) return cursor.ToString(L.F("dddd, d. MMMM yyyy"), L.Culture);
        var d = Days();
        if (d[0].Month == d[^1].Month) return d[0].ToString("MMMM yyyy", L.Culture);
        return d[0].Year == d[^1].Year
            ? $"{d[0].ToString("MMM", L.Culture)} – {d[^1].ToString("MMM yyyy", L.Culture)}"
            : $"{d[0].ToString("MMM yyyy", L.Culture)} – {d[^1].ToString("MMM yyyy", L.Culture)}";
    }

    void OnToday(object s, RoutedEventArgs e) => Go(DateTime.Today);
    void OnPrev(object s, RoutedEventArgs e) => Step(-1);
    void OnNext(object s, RoutedEventArgs e) => Step(1);
    async void OnRefresh(object s, RoutedEventArgs e) => await RefreshAll();

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { OnNew(this, e); e.Handled = true; return; }
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; return; }
        if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control) { App.ShowSettings("allgemein"); e.Handled = true; return; }
        if (e.OriginalSource is TextBox or PasswordBox or ComboBox or ComboBoxItem || Panel.IsKeyboardFocusWithin) return;
        switch (e.Key)
        {
            case Key.Left or Key.PageUp: Step(-1); break;
            case Key.Right or Key.PageDown: Step(1); break;
            case Key.T or Key.Home: Go(DateTime.Today); break;
            case Key.D: SetView(ViewKind.Day); break;
            case Key.D3 or Key.NumPad3: SetView(ViewKind.ThreeDay); break;
            case Key.W: SetView(ViewKind.Week); break;
            case Key.M: SetView(ViewKind.Month); break;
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
        if (!quiet) Badge("syncing", L.T("Abgleich …"));
        try
        {
            await sync.LoadCalendarsAsync(force: !quiet);
            foreach (var a in sync.Accounts) _ = sync.MyAddressAsync(a); // für Einladungen: bin ich der Organisator?
            lastRefresh = DateTime.Now;
            Invalidate();
            await LoadRange(quiet);
        }
        finally { syncing = false; UpdateSidebar(); }
    }

    async Task LoadRange(bool quiet = false)
    {
        var my = ++version;
        var months = MonthsShown();
        Render();
        if (!sync.HasSources) return;
        var need = months.Where(m => { var f = RangeOf(m).from; return !cache.ContainsKey(f) || stale.Contains(f); }).ToList();
        if (need.Count > 0)
        {
            if (!quiet) Badge("syncing", L.T("Abgleich …"));
            try
            {
                foreach (var m in need)
                {
                    var (from, to) = RangeOf(m);
                    cache[from] = await sync.LoadEventsAsync(from, to);
                    stale.Remove(from);
                }
                Badge("ok", L.T("aktuell"));
            }
            catch (Exception)
            {
                Badge("error", L.T("Fehler"));
            }
            ShowErrors();
            if (my != version) return; // inzwischen weitergeblättert
            Render();
        }
        _ = Prefetch(months[^1].AddMonths(1));
        _ = Prefetch(months[0].AddMonths(-1));
    }

    async Task Prefetch(DateTime month)
    {
        var (from, to) = RangeOf(month);
        if (cache.ContainsKey(from) && !stale.Contains(from)) return;
        try { cache[from] = await sync.LoadEventsAsync(from, to); stale.Remove(from); }
        catch { /* beim Anzeigen erneut versuchen */ }
    }

    /// <summary>Kalender mit eigenen Namen/Farben aus den Einstellungen.</summary>
    List<CalendarInfo> Cals => sync.Calendars.Select(c => c with
    {
        Name = prefs.CalNames.GetValueOrDefault(c.Url, c.Name),
        Color = prefs.CalColors.GetValueOrDefault(c.Url, c.Color),
    }).ToList();

    void Render()
    {
        MonthTitle.Text = ViewTitle();
        var sel = Panel.Visibility == Visibility.Visible ? Panel.Event?.Id : null;
        bool month = view == ViewKind.Month;
        Month.Visibility = month ? Visibility.Visible : Visibility.Collapsed;
        Week.Visibility = month ? Visibility.Collapsed : Visibility.Visible;
        if (month)
        {
            Month.SelectedId = sel;
            Month.Show(MonthOf(cursor), EventsShown(), Cals, hidden);
        }
        else
        {
            Week.SelectedId = sel;
            Week.Show(Days(), EventsShown(), Cals, hidden);
        }
        Welcome.Visibility = sync.HasSources ? Visibility.Collapsed : Visibility.Visible;
        (PrevBtn.ToolTip, NextBtn.ToolTip) = view switch
        {
            ViewKind.Month => (L.T("Voriger Monat"), L.T("Nächster Monat")),
            ViewKind.Week => (L.T("Vorige Woche"), L.T("Nächste Woche")),
            ViewKind.Day => (L.T("Voriger Tag"), L.T("Nächster Tag")),
            _ => (L.T("3 Tage zurück"), L.T("3 Tage vor")),
        };
        foreach (var b in new[] { VDay, V3, VWeek, VMonth })
        {
            bool on = (string)b.Tag == view.ToString();
            if (on) { b.SetResourceReference(BackgroundProperty, "Panel"); b.SetResourceReference(ForegroundProperty, "Text"); }
            else { b.Background = Brushes.Transparent; b.SetResourceReference(ForegroundProperty, "Muted"); }
            b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }
        RenderMini();
    }

    // ---------- Mini-Monat ----------
    void RenderMini()
    {
        Mini.Children.Clear();
        var month = MonthOf(cursor);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        Button Nav(string t, int d)
        {
            var b = new Button { Content = t, Style = (Style)FindResource("Ghost"), Padding = new Thickness(7, 0, 7, 1), FontSize = 14 };
            b.Click += (_, _) => Go(month.AddMonths(d));
            return b;
        }
        var next = Nav("›", 1);
        DockPanel.SetDock(next, Dock.Right);
        head.Children.Add(next);
        var prev = Nav("‹", -1);
        DockPanel.SetDock(prev, Dock.Right);
        head.Children.Add(prev);
        head.Children.Add(new TextBlock { Text = month.ToString("MMMM yyyy", L.Culture), FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        Mini.Children.Add(head);

        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7 };
        for (int i = 0; i < 7; i++)
        {
            var t = new TextBlock { Text = L.Culture.DateTimeFormat.AbbreviatedDayNames[(i + 1) % 7][..2], FontSize = 10, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            grid.Children.Add(t);
        }
        var shown = view == ViewKind.Month ? [] : Days().ToHashSet();
        foreach (var day in Dates.MonthGrid(month))
        {
            var num = new TextBlock { Text = day.Day.ToString(), FontSize = 11, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var cell = new Border { Child = num, Height = 24, Width = 24, CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(0, 1, 0, 1) };
            if (day == DateTime.Today) { cell.Background = new SolidColorBrush(Color.FromRgb(0xe5, 0x48, 0x4d)); num.Foreground = Brushes.White; num.FontWeight = FontWeights.SemiBold; }
            else
            {
                if (shown.Contains(day)) cell.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
                if (day.Month != month.Month) num.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            }
            cell.MouseLeftButtonUp += (_, _) => Go(day);
            grid.Children.Add(cell);
        }
        Mini.Children.Add(grid);
    }

    void Badge(string kind, string text)
    {
        SyncBadge.Background = Brushes.Transparent;
        SyncText.Inlines.Clear();
        var dot = new System.Windows.Documents.Run("● ") { FontSize = 9 };
        dot.Foreground = new SolidColorBrush(Theme.Parse(kind switch
        {
            "ok" => Theme.Dark ? "#6fd3a3" : "#30a46c",
            "error" => Theme.Dark ? "#ff8b98" : "#e5484d",
            _ => Theme.Dark ? "#7088ff" : "#3d5afe",
        }));
        SyncText.Inlines.Add(dot);
        SyncText.Inlines.Add(new System.Windows.Documents.Run(text));
        if (kind == "error") SyncText.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        else SyncText.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
    }

    void ShowErrors()
    {
        var msgs = sync.Accounts.Where(a => sync.Errors.ContainsKey(a.Id)).Select(a => $"{a.Label}: {L.Err(sync.Errors[a.Id])}")
            .Concat(sync.Subscriptions.Where(x => sync.SubErrors.ContainsKey(x.Id)).Select(x => L.T("Abo „{0}“: {1}", x.Name, L.Err(sync.SubErrors[x.Id])))).ToList();
        ErrorText.Text = string.Join("\n", msgs);
        ErrorBar.Visibility = msgs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- Seitenleiste ----------
    void UpdateSidebar()
    {
        CalList.Children.Clear();
        foreach (var group in Cals.GroupBy(c => c.AccountLabel))
        {
            if (sync.Accounts.Count > 1)
            {
                var h = new TextBlock { Text = group.Key, FontSize = 11, Margin = new Thickness(0, 4, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis };
                h.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                CalList.Children.Add(h);
            }
            foreach (var c in group) CalList.Children.Add(CalRow(c));
        }
        ShowAllBtn.Visibility = sync.Calendars.Any(c => hidden.Contains(c.Url)) ? Visibility.Visible : Visibility.Collapsed;
        if (sync.Calendars.Count == 0)
        {
            var t = new TextBlock { Text = L.T(!sync.HasSources ? "Noch kein Konto verbunden." : "Keine Kalender geladen."), FontSize = 12, TextWrapping = TextWrapping.Wrap };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            CalList.Children.Add(t);
        }

        AccountList.Children.Clear();
        foreach (var a in sync.Accounts)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            bool relogin = sync.Relogin.Contains(a.Id);
            var del = new Button { Content = L.T(relogin ? "Neu anmelden" : "Abmelden"), FontSize = 11, Padding = new Thickness(6, 1, 6, 1), Style = (Style)FindResource(relogin ? "Primary" : "Ghost") };
            del.Click += (_, _) => { if (relogin) OnGoogle(this, new RoutedEventArgs()); else Logout(a); };
            DockPanel.SetDock(del, Dock.Right);
            row.Children.Add(del);
            var info = new StackPanel();
            var lbl = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = L.T(a.IsGoogle ? "Google-Konto: {0}" : "iCloud-Konto (Apple-ID): {0}", a.Label) };
            lbl.Inlines.Add(new System.Windows.Documents.Run(a.IsGoogle ? "Google" : "iCloud") { FontWeight = FontWeights.SemiBold });
            var mail = new System.Windows.Documents.Run(" · " + a.Label);
            mail.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Muted");
            lbl.Inlines.Add(mail);
            info.Children.Add(lbl);
            if (sync.Errors.TryGetValue(a.Id, out var err))
            {
                var t = new TextBlock { Text = L.Err(err), FontSize = 11, TextWrapping = TextWrapping.Wrap };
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
        var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 3, 0, 3) };
        row.Children.Add(dot);
        row.Children.Add(name);
        row.ToolTip = L.T(on ? "Ausblenden" : "Einblenden") + "\n" + L.T("Doppelklick: nur diesen anzeigen") + "\n" + L.T("Rechtsklick: Farbe, Name …");

        var menu = new ContextMenu();
        menu.Items.Add(Item(L.T("Nur diesen anzeigen"), () => OnlyCalendar(c.Url)));
        if (hidden.Count > 0) menu.Items.Add(Item(L.T("Alle anzeigen"), () => OnShowAll(this, new RoutedEventArgs())));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(L.T("Umbenennen …"), () => StartRename(row, name, c)));
        var colors = new MenuItem { Header = L.T("Farbe") };
        foreach (var (hex, label) in Palette)
        {
            var mi = Item(L.T(label), () => SetCalColor(c.Url, hex));
            mi.Icon = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Theme.Parse(hex)) };
            if (string.Equals(hex, c.Color, StringComparison.OrdinalIgnoreCase)) mi.FontWeight = FontWeights.SemiBold;
            colors.Items.Add(mi);
        }
        menu.Items.Add(colors);
        var orig = sync.Calendars.FirstOrDefault(x => x.Url == c.Url);
        if (prefs.CalColors.ContainsKey(c.Url))
        {
            var mi = Item(L.T("Originalfarbe"), () => SetCalColor(c.Url, null));
            if (orig != null) mi.Icon = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Theme.Parse(orig.Color)) };
            menu.Items.Add(mi);
        }
        if (prefs.CalNames.ContainsKey(c.Url) && orig != null) menu.Items.Add(Item(L.T("Originalname „{0}“", orig.Name), () => SetCalName(c.Url, null)));
        if (c.Kind == "sub" && sync.Subscriptions.FirstOrDefault(x => SyncService.SubPrefix + x.Id == c.Url) is { } sub)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(L.T("Abo entfernen"), () => RemoveSub(sub), true));
            row.ToolTip += "\n" + sub.Url;
        }
        row.ContextMenu = menu;

        row.MouseLeftButtonDown += (_, a) =>
        {
            if (a.OriginalSource is TextBox) return;
            if (a.ClickCount == 2) OnlyCalendar(c.Url);
            else if (!hidden.Remove(c.Url)) hidden.Add(c.Url);
            SaveHidden();
        };
        return row;
    }

    static readonly (string hex, string label)[] Palette =
    [
        ("#e5484d", "Rot"), ("#f76b15", "Orange"), ("#ffb224", "Gelb"), ("#30a46c", "Grün"), ("#12a594", "Türkis"),
        ("#0090ff", "Blau"), ("#3d5afe", "Indigo"), ("#8e4ec6", "Lila"), ("#d6409f", "Pink"), ("#a18072", "Braun"), ("#8b8d98", "Grau"),
    ];

    void SaveHidden()
    {
        prefs.Hidden = [.. hidden];
        prefs.Save();
        App.Bg.Redraw();
        UpdateSidebar();
        Render();
    }

    void OnlyCalendar(string url)
    {
        hidden.Clear();
        foreach (var c in sync.Calendars) if (c.Url != url) hidden.Add(c.Url);
    }

    void OnShowAll(object s, RoutedEventArgs e)
    {
        hidden.Clear();
        SaveHidden();
    }

    void SetCalColor(string url, string? hex)
    {
        if (hex == null) prefs.CalColors.Remove(url); else prefs.CalColors[url] = hex;
        prefs.Save();
        App.Bg.Redraw();
        UpdateSidebar();
        Render();
    }

    void SetCalName(string url, string? name)
    {
        if (name == null) prefs.CalNames.Remove(url); else prefs.CalNames[url] = name;
        prefs.Save();
        UpdateSidebar();
        Render();
    }

    /// <summary>Name in der Zeile direkt bearbeiten (Enter = übernehmen, Esc = abbrechen, leer = Originalname).</summary>
    void StartRename(DockPanel row, TextBlock name, CalendarInfo c)
    {
        var box = new TextBox { Text = c.Name, FontSize = 13, Padding = new Thickness(3, 1, 3, 1) };
        row.Children.Remove(name);
        row.Children.Add(box);
        bool done = false;
        void Finish(bool keep)
        {
            if (done) return;
            done = true;
            var orig = sync.Calendars.FirstOrDefault(x => x.Url == c.Url)?.Name ?? c.Name;
            var n = box.Text.Trim();
            if (!keep) { UpdateSidebar(); return; }
            SetCalName(c.Url, n.Length == 0 || n == orig ? null : n);
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Finish(true); e.Handled = true; }
            else if (e.Key == Key.Escape) { Finish(false); e.Handled = true; }
        };
        box.LostKeyboardFocus += (_, _) => Finish(true);
        Dispatcher.BeginInvoke(() => { box.Focus(); box.SelectAll(); }, DispatcherPriority.ContextIdle);
    }

    // ---------- Konten ----------
    async void OnLogin(object s, RoutedEventArgs e)
    {
        var w = new LoginWindow(sync) { Owner = this };
        if (w.ShowDialog() != true) return;
        await RefreshAll();
        App.DataChanged();
    }

    void Logout(Account a)
    {
        if (MessageBox.Show(this, L.T("{0} abmelden?\nDie Termine bleiben im Konto, sie werden hier nur nicht mehr angezeigt.", a.Label),
                "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        sync.RemoveAccount(a.Id);
        cache.Clear();
        App.DataChanged();
        ClosePanel();
        _ = RefreshAll();
        if (!sync.HasSources) { UpdateSidebar(); Render(); ShowErrors(); }
    }

    // ---------- Termine bearbeiten ----------

    void Invalidate() { foreach (var k in cache.Keys) stale.Add(k); searchPool = null; }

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
        // nächste halbe Stunde, wenn heute zu sehen ist, sonst 9:00 am ersten angezeigten Tag (Monat: am Ersten)
        var first = view == ViewKind.Month ? MonthOf(cursor) : Days()[0];
        var todayShown = view == ViewKind.Month ? MonthOf(DateTime.Today) == MonthOf(cursor) : Days().Contains(DateTime.Today);
        var b = todayShown ? DateTime.Now.AddMinutes(30) : first.AddHours(9);
        var st = b.Date.AddMinutes(Math.Ceiling(b.TimeOfDay.TotalMinutes / 30) * 30);
        NewEvent(st, st.AddHours(1), false);
    }

    void NewEvent(DateTime start, DateTime end, bool allDay, EventFields? copy = null)
    {
        var cal = DefaultCalendar();
        if (cal == null) { ShowToast(L.T("Zum Anlegen zuerst iCloud oder Google verbinden (Abos sind nur zum Ansehen).")); return; }
        var f = copy ?? new EventFields { Start = start, End = end, AllDay = allDay, Alarms = !allDay && prefs.DefaultAlarm is { } da ? [da] : [] };
        ShowPanel(null, f, cal);
    }

    void OpenEvent(CalEvent ev) => ShowPanel(ev, ev.ToFields(), ev.CalendarUrl);

    void ShowPanel(CalEvent? ev, EventFields f, string calUrl)
    {
        if (Panel.Visibility != Visibility.Visible)
        {
            // Fenster wird breiter, der Kalender behält seine Breite
            PanelCol.Width = new GridLength(PanelWidth);
            Panel.Visibility = Visibility.Visible;
            if (WindowState == WindowState.Normal)
            {
                var wa = SystemParameters.WorkArea;
                var w = Width + PanelWidth;
                var over = Left + w - wa.Right;
                panelShiftLeft = over > 0 ? Math.Min(over, Left - wa.Left) : 0;
                SetBounds(Left - panelShiftLeft.Value, Top, w, Height);
            }
            else panelShiftLeft = null;
        }
        Panel.Open(ev, f, calUrl, Cals);
        Render();
    }

    void ClosePanel()
    {
        if (Panel.Visibility != Visibility.Visible) return;
        Panel.Visibility = Visibility.Collapsed;
        PanelCol.Width = new GridLength(0);
        if (WindowState == WindowState.Normal && panelShiftLeft != null)
            SetBounds(Left + panelShiftLeft.Value, Top, Math.Max(MinWidth, Width - PanelWidth), Height);
        panelShiftLeft = null;
        Render();
        if (view == ViewKind.Month) Month.Focus(); else Week.Focus();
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
        catch (Exception ex) { ShowToast(L.Err(fail + ex.Message)); }
        Invalidate();
        App.DataChanged();
        await LoadRange(quiet: true);
    }

    void SavePanel(EventFields f, string calUrl)
    {
        var ev = Panel.Event;
        ClosePanel();
        prefs.DefaultCalendar = calUrl;
        if (f.Attendees is { Count: > 0 } guests) prefs.Remember(guests);
        prefs.Save();
        if (ev == null)
        {
            var tmp = new CalEvent { Id = "neu:" + Guid.NewGuid(), Url = "", CalendarUrl = calUrl, Title = f.Title, Start = f.Start, End = f.End, AllDay = f.AllDay };
            foreach (var m in MonthsShown())
                if (cache.TryGetValue(RangeOf(m).from, out var l)) cache[RangeOf(m).from] = [.. l, tmp];
            Render();
            _ = Write(() => sync.CreateAsync(calUrl, f), "Nicht gespeichert: ");
            return;
        }
        // Serie: nur das Vorkommen sofort anzeigen, der Rest kommt mit dem Neuladen
        _ = Write(() => sync.UpdateAsync(ev, f, calUrl), "Nicht gespeichert: ",
            e => e.Id == ev.Id ? e with { Title = f.Title, Start = f.Start, End = f.End, AllDay = f.AllDay, CalendarUrl = calUrl, Location = f.Location, Attendees = f.Attendees ?? e.Attendees } : e);
    }

    void MoveEvent(CalEvent ev, int days) => ChangeTimes(ev, ev.Start.AddDays(days), ev.End.AddDays(days));

    void ChangeTimes(CalEvent ev, DateTime start, DateTime end)
    {
        if (ev.Recurring) return;
        var f = ev.ToFields() with { Start = start, End = end };
        _ = Write(() => sync.UpdateAsync(ev, f), "Nicht verschoben: ",
            e => e.Url == ev.Url ? e with { Start = f.Start, End = f.End } : e);
    }

    Task DeleteEvent(CalEvent ev) =>
        Write(() => sync.DeleteAsync(ev), "Nicht gelöscht: ", e => e.Url == ev.Url ? null : e);

    bool ConfirmDelete(CalEvent ev) =>
        MessageBox.Show(this, ev.Recurring ? L.T("Alle Termine der Serie „{0}“ löschen?", ev.Title) : L.T("„{0}“ löschen?", ev.Title),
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
        var items = new List<MenuItem> { Item(L.T("Öffnen"), () => OpenEvent(ev)) };
        if (!ro)
        {
            items.Add(Item(L.T("Duplizieren"), () => NewEvent(ev.Start, ev.End, ev.AllDay,
                ev.ToFields() with { Title = ev.Title + L.T(" (Kopie)"), Repeat = Repeat.None, RepeatUntil = null, Attendees = [] })));
            items.Add(Item(L.T(ev.Recurring ? "Serie löschen" : "Löschen"), () =>
            {
                if (!ConfirmDelete(ev)) return;
                if (Panel.Event?.Url == ev.Url) ClosePanel();
                _ = DeleteEvent(ev);
            }, true));
        }
        ShowMenu([.. items]);
    }

    void ShowDayMenu(DateTime day) => ShowMenu(
        Item(L.T("Neuer Termin um {0}", "9:00"), () => NewEvent(day.AddHours(9), day.AddHours(10), false)),
        Item(L.T("Ganztägiger Termin"), () => NewEvent(day, day.AddDays(1), true)));

    void ShowTimeMenu(DateTime t) => ShowMenu(
        Item(L.T("Neuer Termin um {0}", t.ToString("HH:mm")), () => NewEvent(t, t.AddHours(1), false)),
        Item(L.T("Ganztägiger Termin"), () => NewEvent(t.Date, t.Date.AddDays(1), true)));

    // ---------- Suche ----------

    void OnSearchChanged(object s, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        searchTimer.Stop();
        if (SearchBox.Text.Trim().Length < 2) { SearchPopup.IsOpen = false; return; }
        searchTimer.Start();
    }

    void OnSearchKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SearchBox.Text = "";
            SearchPopup.IsOpen = false;
            if (view == ViewKind.Month) Month.Focus(); else Week.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            searchTimer.Stop();
            var hits = SearchHits(SearchBox.Text.Trim());
            if (hits.Count > 0) GoToHit(hits[0]); else _ = RunSearch();
            e.Handled = true;
        }
    }

    List<CalEvent> SearchHits(string q)
    {
        var visible = Cals.Where(c => !hidden.Contains(c.Url)).Select(c => c.Url).ToHashSet();
        var pool = (searchPool ?? []).Concat(cache.Values.SelectMany(x => x)).Where(e => visible.Contains(e.CalendarUrl));
        return Search.Find(pool, q, DateTime.Now, 100);
    }

    async Task RunSearch()
    {
        var q = SearchBox.Text.Trim();
        if (q.Length < 2) return;
        ShowResults(q);
        if (searchPool != null || searchLoading || !sync.HasSources) return;
        searchLoading = true;
        ShowResults(q);
        try { searchPool = await sync.LoadEventsAsync(DateTime.Today.AddYears(-1), DateTime.Today.AddYears(1)); }
        catch { /* dann nur, was schon geladen ist */ }
        finally { searchLoading = false; }
        var now = SearchBox.Text.Trim();
        if (now.Length >= 2) ShowResults(now);
    }

    void ShowResults(string q)
    {
        SearchList.Children.Clear();
        var cals = Cals.ToDictionary(c => c.Url);
        var hits = SearchHits(q);
        foreach (var ev in hits)
        {
            var color = new SolidColorBrush(Theme.Parse(cals.TryGetValue(ev.CalendarUrl, out var c) ? c.Color : "#a259d9"));
            var row = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 1, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 3, 0, 3) });
            var when = new StackPanel { Margin = new Thickness(8, 4, 6, 4) };
            when.Children.Add(new TextBlock { Text = ev.Start.ToString(L.F(ev.Start.Year == DateTime.Today.Year ? "ddd d. MMM" : "d. MMM yyyy"), L.Culture), FontSize = 12, FontWeight = FontWeights.SemiBold });
            var tm = new TextBlock { Text = ev.AllDay ? L.T("ganztägig") : ev.Start.ToString("HH:mm"), FontSize = 11 };
            tm.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            when.Children.Add(tm);
            Grid.SetColumn(when, 1);
            row.Children.Add(when);
            var what = new StackPanel { Margin = new Thickness(0, 4, 6, 4) };
            what.Children.Add(new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }.Title(ev.Title));
            var sub = new TextBlock { Text = string.Join(" · ", new[] { ev.Location, c?.Name }.Where(x => !string.IsNullOrEmpty(x))), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            what.Children.Add(sub);
            if (ev.End <= DateTime.Now) row.Opacity = 0.6;
            Grid.SetColumn(what, 2);
            row.Children.Add(what);
            row.MouseEnter += (_, _) => row.SetResourceReference(BackgroundProperty, "Line2");
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, _) => GoToHit(ev);
            SearchList.Children.Add(row);
        }
        if (hits.Count == 0 || searchLoading)
        {
            var t = new TextBlock { Text = L.T(searchLoading ? "Suche im ganzen Jahr …" : "Keine Treffer (gesucht wird ein Jahr zurück und voraus)."), FontSize = 12, Margin = new Thickness(8, 6, 8, 6), TextWrapping = TextWrapping.Wrap };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            SearchList.Children.Add(t);
        }
        SearchPopup.IsOpen = true;
    }

    void GoToHit(CalEvent ev)
    {
        SearchPopup.IsOpen = false;
        Go(ev.Start.Date);
        OpenEvent(ev);
    }

    // ---------- Abos ----------

    async void OnAddSub(object s, RoutedEventArgs e)
    {
        var w = new SubWindow(sync) { Owner = this };
        if (w.ShowDialog() != true) return;
        await RefreshAll();
        App.DataChanged();
    }

    void RemoveSub(Subscription sub)
    {
        if (MessageBox.Show(this, L.T("Abo „{0}“ entfernen?", sub.Name), "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        sync.RemoveSubscription(sub.Id);
        App.DataChanged();
        hidden.Remove(SyncService.SubPrefix + sub.Id);
        foreach (var k in cache.Keys.ToList()) cache[k] = cache[k].Where(x => x.CalendarUrl != SyncService.SubPrefix + sub.Id).ToList();
        UpdateSidebar();
        Render();
        ShowErrors();
    }

    // ---------- Fenster ----------
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

    /// <summary>Lage und Größe in einem Schritt setzen (Left und Width einzeln = zwei Neuzeichnungen = Flackern).</summary>
    void SetBounds(double left, double top, double width, double height)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var src = PresentationSource.FromVisual(this);
        if (h == IntPtr.Zero || src?.CompositionTarget == null) { Left = left; Top = top; Width = width; Height = height; return; }
        var m = src.CompositionTarget.TransformToDevice;
        const uint NoZOrder = 0x0004, NoActivate = 0x0010;
        SetWindowPos(h, IntPtr.Zero, (int)Math.Round(left * m.M11), (int)Math.Round(top * m.M22),
            (int)Math.Round(width * m.M11), (int)Math.Round(height * m.M22), NoZOrder | NoActivate);
    }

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
        // Schließen = in den Hintergrund (Hinweise und Widget laufen weiter); Beenden über das Infobereich-Menü
        if (!App.Quitting) { e.Cancel = true; Hide(); return; }
        base.OnClosing(e);
    }
}
