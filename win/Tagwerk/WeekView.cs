using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>Woche / 3 Tage / Tag: Zeitraster mit Ganztägig-Zeile (wie src/CalendarView.tsx).</summary>
public sealed class WeekView : UserControl
{
    public const double HourPx = 48;
    const double Gutter = 52;
    const double AllDayLane = 22;

    /// <summary>Klick auf einen Termin.</summary>
    public event Action<CalEvent>? Open;
    /// <summary>Termin verschoben oder in der Länge geändert (neuer Beginn, neues Ende).</summary>
    public event Action<CalEvent, DateTime, DateTime>? Change;
    /// <summary>Zeitraum im Raster aufgezogen (oder angeklickt = 1 h).</summary>
    public event Action<DateTime, DateTime>? Create;
    public event Action<DateTime>? CreateAllDay;
    public event Action<CalEvent>? ContextEvent;
    public event Action<DateTime>? ContextTime;
    public event Action<DateTime>? ContextDay;
    /// <summary>Klick auf den Tagesnamen im Kopf.</summary>
    public event Action<DateTime>? DayClick;

    public string? SelectedId { get; set; }
    public int WorkStart { get; set; } = 8;
    public int WorkEnd { get; set; } = 18;

    DateTime[] days = [DateTime.Today];
    List<CalEvent> events = [];
    Dictionary<string, CalendarInfo> cals = new();
    HashSet<string> hidden = [];

    readonly Grid head = new(), allDay = new(), cols = new() { Height = 24 * HourPx };
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMinutes(1) };
    bool scrolled;

    public WeekView()
    {
        Focusable = true;
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var hb = new Border { Child = head, BorderThickness = new Thickness(0, 0, 0, 1) };
        hb.SetResourceReference(Border.BorderBrushProperty, "Line");
        var ab = new Border { Child = allDay, BorderThickness = new Thickness(0, 0, 0, 1) };
        ab.SetResourceReference(Border.BorderBrushProperty, "Line");
        Grid.SetRow(ab, 1);
        scroll.Content = cols;
        Grid.SetRow(scroll, 2);
        root.Children.Add(hb);
        root.Children.Add(ab);
        root.Children.Add(scroll);
        SetResourceReference(BackgroundProperty, "Panel");
        Content = root;

        cols.MouseMove += OnDragMove;
        cols.MouseLeftButtonUp += OnDragUp;
        cols.LostMouseCapture += (_, _) => { if (drag != null) { drag = null; Cursor = null; Render(); } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape && drag != null) { cols.ReleaseMouseCapture(); e.Handled = true; } };
        clock.Tick += (_, _) => { if (drag == null) Render(); };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { clock.Start(); Dispatcher.BeginInvoke(ScrollToNow, DispatcherPriority.Loaded); }
            else clock.Stop();
        };
        Loaded += (_, _) => ScrollToNow();
    }

    public void Show(DateTime[] days, List<CalEvent> events, IEnumerable<CalendarInfo> calendars, HashSet<string> hidden)
    {
        this.days = days;
        this.events = events;
        cals = calendars.GroupBy(c => c.Url).ToDictionary(g => g.Key, g => g.First());
        this.hidden = hidden;
        Render();
    }

    /// <summary>Beim ersten Anzeigen zur aktuellen Uhrzeit (1,5 h davor) scrollen.</summary>
    void ScrollToNow()
    {
        if (scrolled || !IsVisible) return;
        scrolled = true;
        scroll.ScrollToVerticalOffset(Math.Max(0, (DateTime.Now.TimeOfDay.TotalHours - 1.5) * HourPx));
    }

    // ---------- Ziehen ----------
    enum Mode { Create, Move, Resize }
    sealed class Drag
    {
        public Mode Mode;
        public CalEvent? Ev;
        public DateTime Anchor, Cur, Start, End;
        public TimeSpan Grab;
        public Point At;
        public bool Moved, Fixed;
    }
    Drag? drag;

    DateTime TimeAt(Point p)
    {
        double w = Math.Max(1, cols.ActualWidth - Gutter) / days.Length;
        int i = Math.Clamp((int)Math.Floor((p.X - Gutter) / w), 0, days.Length - 1);
        double h = Math.Clamp(p.Y, 0, 24 * HourPx - 1) / HourPx;
        return days[i].AddHours(h);
    }

    void BeginDrag(Drag d, MouseButtonEventArgs a)
    {
        d.At = a.GetPosition(cols);
        drag = d;
        Focus();
        cols.CaptureMouse();
        a.Handled = true;
    }

    void OnDragMove(object sender, MouseEventArgs e)
    {
        var d = drag;
        if (d == null) return;
        var p = e.GetPosition(cols);
        if (!d.Moved && (p - d.At).Length < 5) return;
        if (d.Fixed) return;
        var t = TimeAt(p);
        bool changed = !d.Moved;
        d.Moved = true;
        switch (d.Mode)
        {
            case Mode.Create:
                var cur = DayLayout.Snap(t);
                changed |= cur != d.Cur;
                d.Cur = cur;
                Cursor = Cursors.SizeNS;
                break;
            case Mode.Move:
                var s = DayLayout.Snap(t - d.Grab);
                changed |= s != d.Start;
                d.End = s + (d.Ev!.End - d.Ev.Start);
                d.Start = s;
                Cursor = Cursors.SizeAll;
                break;
            case Mode.Resize:
                var en = DayLayout.Snap(t);
                if (en < d.Start.AddMinutes(15)) en = d.Start.AddMinutes(15);
                changed |= en != d.End;
                d.End = en;
                Cursor = Cursors.SizeNS;
                break;
        }
        if (changed) Render();
    }

    void OnDragUp(object sender, MouseButtonEventArgs e)
    {
        var d = drag;
        if (d == null) return;
        drag = null;
        Cursor = null;
        cols.ReleaseMouseCapture();
        if (d.Mode == Mode.Create)
        {
            DateTime s = d.Anchor < d.Cur ? d.Anchor : d.Cur, en = d.Anchor < d.Cur ? d.Cur : d.Anchor;
            if (!d.Moved || en - s < TimeSpan.FromMinutes(15)) { s = d.Anchor; en = d.Anchor.AddHours(1); }
            Render();
            Create?.Invoke(s, en);
            return;
        }
        if (!d.Moved || d.Fixed) { Open?.Invoke(d.Ev!); return; }
        Render();
        if (d.Start != d.Ev!.Start || d.End != d.Ev.End) Change?.Invoke(d.Ev, d.Start, d.End);
    }

    // ---------- Zeichnen ----------
    static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static readonly SolidColorBrush Red = B(Color.FromRgb(0xe5, 0x48, 0x4d));

    Color ColorOf(CalEvent e) => Theme.Parse(cals.TryGetValue(e.CalendarUrl, out var c) ? c.Color : "#a259d9");
    bool IsFixed(CalEvent e) => !cals.TryGetValue(e.CalendarUrl, out var c) || c.ReadOnly || e.Recurring;

    void SetColumns(Grid g, bool scrollbarGap)
    {
        g.ColumnDefinitions.Clear();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gutter) });
        foreach (var _ in days) g.ColumnDefinitions.Add(new ColumnDefinition());
        if (scrollbarGap) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SystemParameters.VerticalScrollBarWidth) });
    }

    void Render()
    {
        var now = DateTime.Now;
        var panel = Theme.Brush("Panel");
        var shown = events.Where(e => cals.ContainsKey(e.CalendarUrl) && !hidden.Contains(e.CalendarUrl)).ToList();
        RenderHead(now);
        RenderAllDay(shown.Where(e => e.AllDay).ToList(), now, panel);
        RenderGrid(shown.Where(e => !e.AllDay).ToList(), now, panel);
    }

    void RenderHead(DateTime now)
    {
        head.Children.Clear();
        SetColumns(head, true);
        var kw = new TextBlock { Text = L.T("KW {0}", Dates.IsoWeek(days[0])), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        kw.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        head.Children.Add(kw);
        for (int i = 0; i < days.Length; i++)
        {
            var day = days[i];
            bool today = day == now.Date;
            var t = new TextBlock
            {
                Text = days.Length == 1 ? day.ToString(L.F("dddd, d. MMMM"), L.Culture) : day.ToString(L.F("ddd d."), L.Culture).Replace("..", "."),
                FontSize = 13, Padding = new Thickness(0, 8, 0, 8), TextAlignment = TextAlignment.Center,
                FontWeight = today ? FontWeights.Bold : FontWeights.Normal, Background = Brushes.Transparent, Cursor = days.Length > 1 ? Cursors.Hand : null,
                ToolTip = days.Length > 1 ? L.T("Tagesansicht") : null,
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, today ? "Accent" : "Muted");
            if (days.Length > 1) t.MouseLeftButtonUp += (_, _) => DayClick?.Invoke(day);
            Grid.SetColumn(t, i + 1);
            head.Children.Add(t);
        }
    }

    void RenderAllDay(List<CalEvent> list, DateTime now, Color panel)
    {
        allDay.Children.Clear();
        allDay.RowDefinitions.Clear();
        SetColumns(allDay, true);
        var bars = Lanes.Layout(list, days, e => e.Start, e => e.End, e => e.AllDay);
        int lanes = Math.Max(1, bars.Count == 0 ? 1 : bars.Max(b => b.Lane) + 1);
        for (int l = 0; l < lanes; l++) allDay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AllDayLane) });

        var label = new TextBlock { Text = L.T("ganzt."), FontSize = 10, Margin = new Thickness(0, 4, 6, 0), HorizontalAlignment = HorizontalAlignment.Right };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        Grid.SetRowSpan(label, lanes);
        allDay.Children.Add(label);
        for (int i = 0; i < days.Length; i++)
        {
            var day = days[i];
            var cell = new Border { BorderThickness = new Thickness(1, 0, 0, 0), Background = Brushes.Transparent, ToolTip = L.T("Doppelklick: ganztägiger Termin") };
            cell.SetResourceReference(Border.BorderBrushProperty, "Line2");
            cell.MouseLeftButtonDown += (_, a) => { if (a.ClickCount == 2) { CreateAllDay?.Invoke(day); a.Handled = true; } };
            cell.MouseRightButtonUp += (_, a) => { ContextDay?.Invoke(day); a.Handled = true; };
            Grid.SetColumn(cell, i + 1);
            Grid.SetRowSpan(cell, lanes);
            allDay.Children.Add(cell);
        }
        foreach (var b in bars)
        {
            var e = b.Item;
            var color = ColorOf(e);
            var t = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }.Title(e.Title);
            var el = new Border
            {
                Child = t, Height = 20, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand,
                Margin = new Thickness(b.ContL ? 0 : 2, 1, b.ContR ? 0 : 2, 0), Padding = new Thickness(6, 0, 4, 0),
                CornerRadius = new CornerRadius(b.ContL ? 0 : 4, b.ContR ? 0 : 4, b.ContR ? 0 : 4, b.ContL ? 0 : 4),
                Background = B(Theme.Mix(color, panel, 0.22)), BorderBrush = B(color),
                BorderThickness = e.Id == SelectedId ? new Thickness(1.5) : new Thickness(b.ContL ? 0 : 3, 0, 0, 0),
                Opacity = e.End < now ? 0.6 : 1, ToolTip = Describe(e),
            };
            el.MouseLeftButtonUp += (_, a) => { Open?.Invoke(e); a.Handled = true; };
            el.MouseLeftButtonDown += (_, a) => a.Handled = true; // kein Doppelklick-Neuanlegen darunter
            el.MouseRightButtonUp += (_, a) => { ContextEvent?.Invoke(e); a.Handled = true; };
            Grid.SetColumn(el, b.Col + 1);
            Grid.SetColumnSpan(el, b.Span);
            Grid.SetRow(el, b.Lane);
            allDay.Children.Add(el);
        }
    }

    void RenderGrid(List<CalEvent> timed, DateTime now, Color panel)
    {
        cols.Children.Clear();
        SetColumns(cols, false);

        // Stunden links
        var hours = new Canvas();
        for (int h = 1; h < 24; h++)
        {
            var l = new TextBlock { Text = $"{h:00}:00", FontSize = 11, Width = Gutter - 8, TextAlignment = TextAlignment.Right };
            l.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            Canvas.SetTop(l, h * HourPx - 8);
            hours.Children.Add(l);
        }
        cols.Children.Add(hours);

        for (int i = 0; i < days.Length; i++)
        {
            var day = days[i];
            var dayEnd = day.AddDays(1);
            var col = new TimePanel { Background = Brushes.Transparent, ClipToBounds = true };
            var border = new Border { Child = col, BorderThickness = new Thickness(1, 0, 0, 0) };
            border.SetResourceReference(Border.BorderBrushProperty, "Line2");
            Grid.SetColumn(border, i + 1);
            cols.Children.Add(border);

            // Hintergrund: außerhalb der Arbeitszeit, Stundenlinien
            Add(col, Fill("Off"), new Slot(0, WorkStart * HourPx));
            Add(col, Fill("Off"), new Slot(WorkEnd * HourPx, (24 - WorkEnd) * HourPx));
            for (int h = 1; h < 24; h++) Add(col, Fill("Line2"), new Slot(h * HourPx, 1));

            col.MouseLeftButtonDown += (_, a) =>
            {
                var t = DayLayout.Snap(TimeAt(a.GetPosition(cols)).AddMinutes(-7));
                BeginDrag(new Drag { Mode = Mode.Create, Anchor = t, Cur = t }, a);
            };
            col.MouseRightButtonUp += (_, a) =>
            {
                var t = TimeAt(a.GetPosition(cols));
                ContextTime?.Invoke(t.Date.AddMinutes(Math.Floor(t.TimeOfDay.TotalMinutes / 15) * 15));
                a.Handled = true;
            };

            var evs = timed.Where(e => e.End > day && e.Start < dayEnd).ToList();
            if (drag is { Moved: true, Ev: { } dragged } && drag.Mode != Mode.Create) evs = evs.Where(e => e.Id != dragged.Id).ToList();
            var lay = DayLayout.Columns(evs, e => e.Start, e => e.End);
            foreach (var e in evs)
            {
                var (c, n) = lay[e];
                col.Children.Add(EventElement(e, day, c, n, now, panel));
            }

            // Vorschau beim Ziehen
            (DateTime s, DateTime en, CalEvent? ev)? ghost = drag switch
            {
                { Mode: Mode.Create, Moved: true } d when d.Anchor.Date == day => (d.Anchor < d.Cur ? d.Anchor : d.Cur, d.Anchor < d.Cur ? d.Cur : d.Anchor, null),
                { Mode: not Mode.Create, Moved: true, Fixed: false } d when d.End > day && d.Start < dayEnd => (d.Start, d.End, d.Ev),
                _ => null,
            };
            if (ghost is { } g) col.Children.Add(GhostElement(g.s, g.en, g.ev, day, panel));

            if (day == now.Date)
            {
                double y = (now - day).TotalHours * HourPx;
                Add(col, new Rectangle { Fill = Red, IsHitTestVisible = false }, new Slot(y - 1, 2), 10);
                Add(col, new Ellipse { Fill = Red, IsHitTestVisible = false, Width = 8, Height = 8, HorizontalAlignment = HorizontalAlignment.Left }, new Slot(y - 4, 8, W: 0, MinW: 8), 10);
            }
        }
    }

    static Rectangle Fill(string key)
    {
        var r = new Rectangle { IsHitTestVisible = false };
        r.SetResourceReference(Shape.FillProperty, key);
        return r;
    }

    static void Add(TimePanel p, FrameworkElement el, Slot s, int z = 0)
    {
        el.Tag = s;
        if (z != 0) Panel.SetZIndex(el, z);
        p.Children.Add(el);
    }

    FrameworkElement EventElement(CalEvent e, DateTime day, int col, int ncols, DateTime now, Color panel)
    {
        var color = ColorOf(e);
        DateTime s = e.Start > day ? e.Start : day, en = e.End < day.AddDays(1) ? e.End : day.AddDays(1);
        double h = (en - s).TotalHours * HourPx;
        var content = new StackPanel();
        content.Children.Add(new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.Title(e.Title));
        if (h > 30)
        {
            var t = new TextBlock { Text = $"{e.Start:HH:mm} – {e.End:HH:mm}", FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            content.Children.Add(t);
        }
        if (h > 48 && e.Location != null)
        {
            var t = new TextBlock { Text = "📍 " + e.Location, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            content.Children.Add(t);
        }
        var bg = B(Theme.Mix(color, panel, 0.18));
        var hover = B(Theme.Mix(color, panel, 0.26));
        bool sel = e.Id == SelectedId;
        var grid = new Grid();
        grid.Children.Add(content);
        var el = new Border
        {
            Child = grid, Background = bg, BorderBrush = B(color), CornerRadius = new CornerRadius(6),
            BorderThickness = sel ? new Thickness(3, 1.5, 1.5, 1.5) : new Thickness(3, 0, 0, 0),
            Padding = new Thickness(6, 2, 5, 2), ClipToBounds = true, Cursor = Cursors.Hand,
            Opacity = e.End < now ? 0.65 : 1, ToolTip = drag == null ? Describe(e) : null,
        };
        TextElement.SetFontSize(el, 12);
        el.MouseEnter += (_, _) => el.Background = hover;
        el.MouseLeave += (_, _) => el.Background = bg;
        bool isFixed = IsFixed(e);
        el.MouseLeftButtonDown += (_, a) =>
        {
            if (a.ClickCount > 1) { a.Handled = true; return; }
            var t = TimeAt(a.GetPosition(cols));
            BeginDrag(new Drag { Mode = Mode.Move, Ev = e, Grab = t - e.Start, Start = e.Start, End = e.End, Fixed = isFixed }, a);
        };
        el.MouseRightButtonUp += (_, a) => { ContextEvent?.Invoke(e); a.Handled = true; };
        if (!isFixed && e.End <= day.AddDays(1))
        {
            var grip = new Border { Height = 7, VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent, Cursor = Cursors.SizeNS, Margin = new Thickness(-6, 0, -5, -2) };
            grip.MouseLeftButtonDown += (_, a) =>
                BeginDrag(new Drag { Mode = Mode.Resize, Ev = e, Start = e.Start, End = e.End }, a);
            grid.Children.Add(grip);
        }
        el.Tag = new Slot((s - day).TotalHours * HourPx, Math.Max(h - 2, 14), (double)col / ncols, 1.0 / ncols, Inset: 2);
        Panel.SetZIndex(el, sel ? 3 : 2);
        return el;
    }

    FrameworkElement GhostElement(DateTime s0, DateTime e0, CalEvent? ev, DateTime day, Color panel)
    {
        var color = ev != null ? ColorOf(ev) : Theme.Parse("#4f6bed");
        DateTime s = s0 > day ? s0 : day, en = e0 < day.AddDays(1) ? e0 : day.AddDays(1);
        var content = new StackPanel();
        content.Children.Add(new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.Title(ev?.Title ?? L.T("Neu")));
        var t = new TextBlock { Text = $"{s0:HH:mm} – {e0:HH:mm}", FontSize = 11 };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        content.Children.Add(t);
        var el = new Border
        {
            Child = content, Background = B(Theme.Mix(color, panel, 0.3)), BorderBrush = B(color), CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(3, 1, 1, 1), Padding = new Thickness(6, 2, 5, 2), IsHitTestVisible = false, ClipToBounds = true,
            Tag = new Slot((s - day).TotalHours * HourPx, Math.Max((en - s).TotalHours * HourPx - 2, 14), Inset: 2),
        };
        TextElement.SetFontSize(el, 12);
        Panel.SetZIndex(el, 4);
        return el;
    }

    string Describe(CalEvent e)
    {
        string when;
        if (e.AllDay)
        {
            var last = e.End.AddDays(-1);
            when = last.Date > e.Start.Date ? $"{e.Start.ToString(L.F("ddd d. MMM"))} – {last.ToString(L.F("ddd d. MMM"))}" : L.T("ganztägig");
        }
        else when = e.End.Date > e.Start.Date && e.End > e.Start.Date.AddDays(1)
            ? $"{e.Start.ToString(L.F("ddd d. MMM HH:mm"))} – {e.End.ToString(L.F("ddd d. MMM HH:mm"))}"
            : $"{e.Start:HH:mm} – {e.End:HH:mm}";
        var s = e.Title + "\n" + when;
        if (e.Location != null) s += "\n" + e.Location;
        if (cals.TryGetValue(e.CalendarUrl, out var c)) s += "\n" + c.Name;
        return s;
    }
}

/// <summary>Lage eines Elements in einer Tagesspalte: oben/Höhe in Pixeln, links/Breite als Anteil der Spaltenbreite.</summary>
public sealed record Slot(double Top, double Height, double X = 0, double W = 1, double Inset = 0, double MinW = 0);

/// <summary>Ordnet die Kinder nach ihrem <see cref="Slot"/> (in Tag) an.</summary>
public sealed class TimePanel : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? 1000 : available.Width;
        foreach (UIElement c in InternalChildren)
            if (c is FrameworkElement { Tag: Slot s }) c.Measure(new Size(Math.Max(s.MinW, s.W * w - 2 * s.Inset), s.Height));
            else c.Measure(available);
        return new Size(0, 24 * WeekView.HourPx);
    }

    protected override Size ArrangeOverride(Size size)
    {
        foreach (UIElement c in InternalChildren)
            if (c is FrameworkElement { Tag: Slot s })
                c.Arrange(new Rect(s.X * size.Width + s.Inset, s.Top, Math.Max(s.MinW, s.W * size.Width - 2 * s.Inset), Math.Max(0, s.Height)));
            else c.Arrange(new Rect(size));
        return size;
    }
}
