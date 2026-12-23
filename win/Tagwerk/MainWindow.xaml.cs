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
    readonly SyncService sync = new(new DpapiAccountStore());
    readonly UiPrefs prefs = UiPrefs.Load();
    readonly HashSet<string> hidden;
    readonly Dictionary<DateTime, List<CalEvent>> cache = new();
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
        timer.Tick += async (_, _) => await RefreshAll(quiet: true);
        Loaded += async (_, _) =>
        {
            Render();
            UpdateSidebar();
            if (sync.Accounts.Count > 0) await RefreshAll();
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
        if (e.OriginalSource is TextBox or PasswordBox) return;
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
        if (syncing || sync.Accounts.Count == 0) { UpdateSidebar(); return; }
        syncing = true;
        if (!quiet) Badge("syncing", "Abgleich …");
        try
        {
            await sync.LoadCalendarsAsync();
            cache.Clear();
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
        if (sync.Accounts.Count == 0) return;
        if (!cache.ContainsKey(from))
        {
            if (!quiet) Badge("syncing", "Abgleich …");
            try
            {
                cache[from] = await sync.LoadEventsAsync(from, to);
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
        if (cache.ContainsKey(from)) return;
        try { cache[from] = await sync.LoadEventsAsync(from, to); }
        catch { /* beim Anzeigen erneut versuchen */ }
    }

    void Render()
    {
        MonthTitle.Text = cursor.ToString("MMMM yyyy", App.De);
        var (from, _) = RangeOf(cursor);
        Month.Show(cursor, cache.TryGetValue(from, out var l) ? l : [], sync.Calendars, hidden);
        Welcome.Visibility = sync.Accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
        var msgs = sync.Accounts.Where(a => sync.Errors.ContainsKey(a.Id)).Select(a => $"{a.Label}: {sync.Errors[a.Id]}").ToList();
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
            var t = new TextBlock { Text = sync.Accounts.Count == 0 ? "Noch kein Konto verbunden." : "Keine Kalender geladen.", FontSize = 12, TextWrapping = TextWrapping.Wrap };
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
        SyncBadge.Visibility = sync.Accounts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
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
        _ = RefreshAll();
        if (sync.Accounts.Count == 0) { UpdateSidebar(); Render(); ShowErrors(); }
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
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        prefs.Left = r.Left; prefs.Top = r.Top; prefs.Width = r.Width; prefs.Height = r.Height;
        prefs.Maximized = WindowState == WindowState.Maximized;
        prefs.Save();
        base.OnClosing(e);
    }
}
