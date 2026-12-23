using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>Desktop-Widget: die nächsten Termine (wie src/Widget.tsx).</summary>
public partial class WidgetWindow : Window
{
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(30) };
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    DateTime shownDay = DateTime.Today;
    readonly List<FrameworkElement> stops = []; // Mausrad springt von Termin zu Termin

    public WidgetWindow()
    {
        InitializeComponent();
        var p = App.Prefs;
        var wa = SystemParameters.WorkArea;
        double w = p.WidgetWidth ?? 300, h = p.WidgetHeight ?? 380;
        double l = p.WidgetLeft ?? wa.Right - w - 16, t = p.WidgetTop ?? wa.Bottom - h - 16;
        var vs = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!vs.IntersectsWith(new Rect(l, t, w, h))) { l = wa.Right - w - 16; t = wa.Bottom - h - 16; }
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = l; Top = t; Width = w; Height = h;
        Topmost = p.WidgetOnTop;

        saveTimer.Tick += (_, _) =>
        {
            saveTimer.Stop();
            if (WindowState != WindowState.Normal) return;
            p.WidgetLeft = Left; p.WidgetTop = Top; p.WidgetWidth = Width; p.WidgetHeight = Height;
            p.Save();
        };
        LocationChanged += (_, _) => { saveTimer.Stop(); saveTimer.Start(); };
        SizeChanged += (_, _) => { saveTimer.Stop(); saveTimer.Start(); };
        tick.Tick += (_, _) =>
        {
            if (DateTime.Today != shownDay) { shownDay = DateTime.Today; _ = App.Bg.Refresh(); }
            Render();
        };
        App.Bg.Changed += Render;
        Closed += (_, _) => { App.Bg.Changed -= Render; tick.Stop(); };
        Scroll.PreviewMouseWheel += OnWheel;
        StateChanged += (_, _) => { if (WindowState != WindowState.Normal) WindowState = WindowState.Normal; };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            // nicht in Alt+Tab
            const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80;
            SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
            HwndSource.FromHwnd(hwnd)?.AddHook(Hook);
        };
        Loaded += (_, _) => { Render(); tick.Start(); };
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

    static IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        // Doppelklick auf den Kopf würde das Widget maximieren
        if (msg == 0xA3) handled = true; // WM_NCLBUTTONDBLCLK
        return IntPtr.Zero;
    }

    void OnOpen(object s, RoutedEventArgs e) => App.ShowMain();
    void OnHide(object s, RoutedEventArgs e) => App.SetWidget(false);

    public void Render()
    {
        var now = DateTime.Now;
        DayName.Text = now.ToString("dddd", L.Culture).ToUpper(L.Culture);
        DateText.Text = now.ToString(L.F("d. MMMM"), L.Culture);
        List.Children.Clear();
        stops.Clear();

        string? msg = !App.Sync.HasSources ? L.T("Im Kalender ein Konto verbinden")
            : !App.Bg.Loaded ? L.T("Lädt …")
            : App.Bg.Failed && App.Bg.Upcoming.Count == 0 ? L.T("Keine Verbindung") : null;
        var groups = msg == null ? Agenda.Build(App.Bg.Upcoming, now, App.Prefs.Hidden.ToHashSet(), L.Culture) : [];
        if (msg == null && groups.Count == 0) msg = L.T("Keine Termine in den nächsten 7 Tagen");
        if (msg != null)
        {
            List.Children.Add(Muted(new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 14, 4, 0) }));
            return;
        }

        var colors = App.Sync.Calendars.ToDictionary(c => c.Url, c => App.Prefs.CalColors.GetValueOrDefault(c.Url, c.Color));
        var panel = Theme.Brush("Panel");
        foreach (var g in groups)
        {
            var head = Muted(new TextBlock
            {
                Text = g.Label.ToUpper(L.Culture), FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 10, 4, 4),
            });
            List.Children.Add(head);
            stops.Add(head);
            bool first = true;
            foreach (var ev in g.Events)
            {
                var c = Theme.Parse(colors.GetValueOrDefault(ev.CalendarUrl, "#3d5afe"));
                var rel = Agenda.Relative(ev, now);
                var row = Row(ev, c, rel, rel == Agenda.Now ? new SolidColorBrush(Theme.Mix(c, panel, 0.14)) : null);
                List.Children.Add(row);
                if (!first) stops.Add(row);
                first = false;
            }
        }
    }

    static TextBlock Muted(TextBlock t) { t.SetResourceReference(TextBlock.ForegroundProperty, "Muted"); return t; }

    Border Row(CalEvent ev, Color c, string rel, Brush? nowBg)
    {
        var title = new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.Title(ev.Title);
        var time = new TextBlock { FontSize = 12 };
        time.Inlines.Add(new System.Windows.Documents.Run(ev.AllDay ? L.T("ganztägig") : $"{ev.Start:HH:mm} – {ev.End:HH:mm}"));
        if (rel != "")
        {
            var r = new System.Windows.Documents.Run("   " + rel) { FontWeight = FontWeights.SemiBold };
            r.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Accent");
            time.Inlines.Add(r);
        }
        Muted(time);
        var body = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        body.Children.Add(title);
        body.Children.Add(time);
        var dock = new DockPanel();
        var bar = new Rectangle { Width = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = new SolidColorBrush(c) };
        DockPanel.SetDock(bar, Dock.Left);
        dock.Children.Add(bar);
        dock.Children.Add(body);
        var b = new Border { Child = dock, CornerRadius = new CornerRadius(8), Padding = new Thickness(4, 6, 4, 6), Cursor = Cursors.Hand, Background = nowBg ?? Brushes.Transparent };
        b.MouseEnter += (_, _) => { if (nowBg == null) b.SetResourceReference(Border.BackgroundProperty, "Line2"); };
        b.MouseLeave += (_, _) => { if (nowBg == null) b.Background = Brushes.Transparent; };
        b.MouseLeftButtonUp += (_, _) => App.ShowMain(ev);
        b.ToolTip = ev.Location is { Length: > 0 } loc ? loc : null;
        return b;
    }

    void OnWheel(object s, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (stops.Count == 0) return;
        double top0 = stops[0].TranslatePoint(new Point(0, 0), List).Y;
        var pos = stops.Select(x => x.TranslatePoint(new Point(0, 0), List).Y - top0).ToList();
        double cur = Scroll.VerticalOffset;
        double? next = e.Delta < 0 ? pos.Cast<double?>().FirstOrDefault(p => p > cur + 2) : pos.Cast<double?>().LastOrDefault(p => p < cur - 2);
        Scroll.ScrollToVerticalOffset(next ?? (e.Delta < 0 ? Scroll.ScrollableHeight : 0));
    }
}
