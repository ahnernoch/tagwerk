using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>Monatsansicht: 6 Wochenzeilen, Termine als Streifen in Spuren (wie src/MonthView.tsx).</summary>
public sealed class MonthView : UserControl
{
    const double Lane = 21; // Höhe einer Spur (19 + 2 Abstand)
    const double Head = 26; // Platz für die Tageszahl

    public event Action<int>? Step;
    /// <summary>Klick auf einen Termin.</summary>
    public event Action<CalEvent>? Open;
    /// <summary>Doppelklick auf einen Tag.</summary>
    public event Action<DateTime>? NewOn;
    /// <summary>Termin um n Tage verschoben (Ziehen).</summary>
    public event Action<CalEvent, int>? Move;
    public event Action<CalEvent>? ContextEvent;
    public event Action<DateTime>? ContextDay;
    /// <summary>Klick auf die Tageszahl (→ Tagesansicht).</summary>
    public event Action<DateTime>? DayClick;

    /// <summary>Gerade im Panel geöffneter Termin (wird hervorgehoben).</summary>
    public string? SelectedId { get; set; }

    DateTime cursor = DateTime.Today;
    List<CalEvent> events = [];
    Dictionary<string, CalendarInfo> cals = new();
    HashSet<string> hidden = [];
    int lanes = 4;

    readonly Grid head = new();
    readonly Grid body = new();

    public MonthView()
    {
        Focusable = true;
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var headBorder = new Border { Child = head, BorderThickness = new Thickness(0, 0, 0, 1) };
        headBorder.SetResourceReference(Border.BorderBrushProperty, "Line");
        root.Children.Add(headBorder);
        Grid.SetRow(body, 1);
        root.Children.Add(body);
        SetResourceReference(BackgroundProperty, "Panel");
        Content = root;

        for (int i = 0; i < 7; i++)
        {
            head.ColumnDefinitions.Add(new ColumnDefinition());
            var t = new TextBlock
            {
                Text = L.Culture.DateTimeFormat.AbbreviatedDayNames[(i + 1) % 7].TrimEnd('.'),
                FontSize = 12, Padding = new Thickness(8), TextAlignment = TextAlignment.Right,
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            Grid.SetColumn(t, i);
            head.Children.Add(t);
        }
        for (int w = 0; w < 6; w++) body.RowDefinitions.Add(new RowDefinition());

        body.SizeChanged += (_, _) =>
        {
            var rowH = body.ActualHeight / 6;
            var n = Math.Max(1, (int)Math.Floor((rowH - Head - 4) / Lane));
            if (n != lanes) { lanes = n; Render(); }
        };
        MouseWheel += OnWheel;
        MouseMove += OnDragMove;
        MouseLeftButtonUp += OnDragUp;
        LostMouseCapture += (_, _) => { if (drag != null) { drag = null; Render(); } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape && drag != null) { ReleaseMouseCapture(); e.Handled = true; } };
    }

    // ---------- Ziehen ----------
    sealed class Drag
    {
        public required CalEvent Ev;
        public required DateTime From;
        public required Point At;
        public bool Fixed, Moved;
        public DateTime? Over;
    }
    Drag? drag;

    DateTime? DayAt(Point p)
    {
        if (body.ActualWidth <= 0 || body.ActualHeight <= 0) return null;
        if (p.X < 0 || p.Y < 0 || p.X >= body.ActualWidth || p.Y >= body.ActualHeight) return null;
        int col = Math.Clamp((int)(p.X / (body.ActualWidth / 7)), 0, 6);
        int row = Math.Clamp((int)(p.Y / (body.ActualHeight / 6)), 0, 5);
        return Dates.MonthGrid(cursor)[row * 7 + col];
    }

    void StartDrag(CalEvent e, MouseButtonEventArgs args, bool isFixed)
    {
        var p = args.GetPosition(body);
        var from = DayAt(p) ?? e.Start.Date;
        // Ausgangstag nicht vor dem Beginn (bei Streifen, die in die Zeile hineinlaufen, zählt die Position)
        drag = new Drag { Ev = e, From = from, At = p, Fixed = isFixed };
        Focus();
        CaptureMouse();
        args.Handled = true;
    }

    void OnDragMove(object sender, MouseEventArgs e)
    {
        if (drag == null || drag.Fixed) return;
        var p = e.GetPosition(body);
        if (!drag.Moved && (p - drag.At).Length < 5) return;
        drag.Moved = true;
        Cursor = Cursors.SizeAll;
        var over = DayAt(p);
        if (over == drag.Over) return;
        drag.Over = over;
        Render();
    }

    void OnDragUp(object sender, MouseButtonEventArgs e)
    {
        var d = drag;
        if (d == null) return;
        drag = null;
        Cursor = null;
        ReleaseMouseCapture();
        if (!d.Moved) { Open?.Invoke(d.Ev); return; }
        Render();
        if (d.Over is { } over && over != d.From) Move?.Invoke(d.Ev, (int)Math.Round((over - d.From).TotalDays));
    }

    public void Show(DateTime cursor, List<CalEvent> events, IEnumerable<CalendarInfo> calendars, HashSet<string> hidden)
    {
        this.cursor = cursor;
        this.events = events;
        cals = calendars.GroupBy(c => c.Url).ToDictionary(g => g.Key, g => g.First());
        this.hidden = hidden;
        Render();
    }

    // Mausrad: Monat vor/zurück (Touchpad: erst ab einer gewissen Strecke, dann kurz sperren)
    double wheelAcc;
    DateTime wheelLock;
    void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (drag != null || DateTime.Now < wheelLock) return;
        wheelAcc += e.Delta;
        if (Math.Abs(wheelAcc) < 50) return;
        Step?.Invoke(wheelAcc < 0 ? 1 : -1);
        wheelAcc = 0;
        wheelLock = DateTime.Now.AddMilliseconds(280);
    }

    /// <summary>Kalenderwochen am Montag anzeigen.</summary>
    public bool WeekNumbers { get; set; }

    static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    void Render()
    {
        body.Children.Clear();
        var days = Dates.MonthGrid(cursor);
        var shown = events.Where(e => cals.ContainsKey(e.CalendarUrl) && !hidden.Contains(e.CalendarUrl)).ToList();
        var now = DateTime.Now;
        var panel = Theme.Brush("Panel");
        var today = DateTime.Today;
        // Vorschau beim Ziehen: Termin um die Tagesdifferenz verschoben, nimmt eine eigene Spur ein
        CalEvent? ghost = null;
        if (drag is { Moved: true, Over: { } ov } && ov != drag.From)
        {
            var shift = ov - drag.From;
            ghost = drag.Ev with { Id = drag.Ev.Id + "#ghost", Start = drag.Ev.Start + shift, End = drag.Ev.End + shift };
        }

        for (int w = 0; w < 6; w++)
        {
            var wk = days.Skip(w * 7).Take(7).ToArray();
            var week = new Grid();
            Grid.SetRow(week, w);
            for (int i = 0; i < 7; i++) week.ColumnDefinitions.Add(new ColumnDefinition());

            // Tageszellen
            for (int i = 0; i < 7; i++)
            {
                var day = wk[i];
                var cell = new Border { BorderThickness = new Thickness(0, 0, 1, 1) };
                cell.SetResourceReference(Border.BorderBrushProperty, "Line2");
                if (day.Month != cursor.Month) cell.SetResourceReference(Border.BackgroundProperty, "Off");
                else cell.Background = Brushes.Transparent;
                var num = new TextBlock
                {
                    Text = day.Day == 1 ? day.ToString(L.F("d. MMM"), L.Culture) : day.Day.ToString(),
                    FontSize = 12, FontWeight = FontWeights.SemiBold,
                };
                var pill = new Border { Child = num, CornerRadius = new CornerRadius(99), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
                if (day == today) { pill.Background = B(Color.FromRgb(0xe5, 0x48, 0x4d)); num.Foreground = Brushes.White; }
                else if (day.Month != cursor.Month) num.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                if (WeekNumbers && i == 0)
                {
                    var kw = new TextBlock { Text = L.T("KW {0}", Dates.IsoWeek(day)), FontSize = 10, Margin = new Thickness(7, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, ToolTip = L.T("Kalenderwoche") };
                    kw.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                    var g = new Grid();
                    g.Children.Add(kw);
                    g.Children.Add(pill);
                    cell.Child = g;
                }
                else cell.Child = pill;
                pill.Cursor = Cursors.Hand;
                pill.ToolTip = L.T("Tagesansicht");
                if (pill.Background == null) pill.Background = Brushes.Transparent;
                pill.MouseLeftButtonUp += (_, a) => { DayClick?.Invoke(day); a.Handled = true; };
                cell.MouseLeftButtonDown += (_, a) => { if (a.ClickCount == 2) { NewOn?.Invoke(day); a.Handled = true; } };
                cell.MouseRightButtonUp += (_, a) => { ContextDay?.Invoke(day); a.Handled = true; };
                Grid.SetColumn(cell, i);
                week.Children.Add(cell);
            }

            // Termine in Spuren
            var layer = new Grid { Margin = new Thickness(0, Head, 0, 2), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top };
            for (int i = 0; i < 7; i++) layer.ColumnDefinitions.Add(new ColumnDefinition());
            for (int l = 0; l < lanes; l++) layer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Lane) });

            var items = ghost != null ? shown.Append(ghost) : shown;
            var all = Lanes.Layout(items, wk, e => e.Start, e => e.End, e => e.AllDay, e => ReferenceEquals(e, ghost));
            var ghostBar = all.FirstOrDefault(b => ReferenceEquals(b.Item, ghost));
            all = all.Where(b => !ReferenceEquals(b.Item, ghost)).ToList();
            bool over = all.Any(b => b.Lane >= lanes);
            int maxLane = over ? lanes - 1 : lanes; // letzte Spur für „+n weitere“
            foreach (var b in all.Where(b => b.Lane < maxLane))
                layer.Children.Add(BarElement(b, now, panel));
            if (ghostBar != null)
            {
                var g = BarElement(ghostBar with { Lane = Math.Min(ghostBar.Lane, Math.Max(0, maxLane - 1)) }, now, panel, true);
                layer.Children.Add(g);
            }
            if (over)
                for (int i = 0; i < 7; i++)
                {
                    int n = all.Count(b => b.Lane >= maxLane && b.Col <= i && b.Col + b.Span > i);
                    if (n == 0) continue;
                    var more = new TextBlock { Text = L.T("+{0} weitere", n), FontSize = 11, Margin = new Thickness(8, 2, 4, 0) };
                    more.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                    more.ToolTip = string.Join("\n", all.Where(b => b.Lane >= maxLane && b.Col <= i && b.Col + b.Span > i).Select(b => Describe(b.Item)));
                    Grid.SetColumn(more, i);
                    Grid.SetRow(more, maxLane);
                    layer.Children.Add(more);
                }
            week.Children.Add(layer);
            Grid.SetColumnSpan(layer, 7);
            body.Children.Add(week);
        }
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

    FrameworkElement BarElement(Bar<CalEvent> b, DateTime now, Color panel, bool isGhost = false)
    {
        var e = b.Item;
        var color = Theme.Parse(cals.TryGetValue(e.CalendarUrl, out var c) ? c.Color : "#a259d9");
        bool bar = e.AllDay || b.Span > 1 || b.ContL || b.ContR;
        var g = new Grid { VerticalAlignment = VerticalAlignment.Center };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (!bar)
            g.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = B(color), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
        if (!e.AllDay && !b.ContL)
        {
            var t = new TextBlock { Text = e.Start.ToString("HH:mm"), Margin = new Thickness(0, 0, 4, 0) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
        }
        var title = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = bar ? FontWeights.Medium : FontWeights.Normal }.Title(e.Title);
        Grid.SetColumn(title, 2);
        g.Children.Add(title);

        double l = b.ContL ? 0 : 4, r = b.ContR ? 0 : 4, rad = bar ? 5 : 4;
        var border = new Border
        {
            Child = g,
            Height = 19,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(l, 0, r, 0),
            Padding = new Thickness(bar ? 7 : 4, 0, 4, 0),
            CornerRadius = new CornerRadius(b.ContL ? 0 : rad, b.ContR ? 0 : rad, b.ContR ? 0 : rad, b.ContL ? 0 : rad),
            Background = bar || isGhost ? B(Theme.Mix(color, panel, isGhost ? 0.4 : 0.22)) : Brushes.Transparent,
            ToolTip = isGhost || drag != null ? null : Describe(e),
            Opacity = drag?.Moved == true && drag.Ev.Id == e.Id && !isGhost ? 0.35 : e.End < now ? 0.55 : 1,
            Cursor = Cursors.Hand,
            BorderBrush = isGhost || e.Id == SelectedId ? B(color) : null,
            BorderThickness = isGhost || e.Id == SelectedId ? new Thickness(1.5) : new Thickness(0),
            IsHitTestVisible = !isGhost,
        };
        TextElement.SetFontSize(border, 12);
        if (!isGhost)
        {
            var cal = cals.TryGetValue(e.CalendarUrl, out var ci) ? ci : null;
            bool isFixed = cal == null || cal.ReadOnly || e.Recurring;
            border.MouseLeftButtonDown += (_, a) => { if (a.ClickCount == 1) StartDrag(e, a, isFixed); else a.Handled = true; };
            border.MouseRightButtonUp += (_, a) => { ContextEvent?.Invoke(e); a.Handled = true; };
        }
        if (!bar && !isGhost)
        {
            border.MouseEnter += (_, _) => border.SetResourceReference(Border.BackgroundProperty, "Line2");
            border.MouseLeave += (_, _) => border.Background = Brushes.Transparent;
        }
        Grid.SetColumn(border, b.Col);
        Grid.SetColumnSpan(border, b.Span);
        Grid.SetRow(border, b.Lane);
        return border;
    }
}
