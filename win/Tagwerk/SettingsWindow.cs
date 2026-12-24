using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>Einstellungen (wie src/Settings.tsx): Konten und Allgemein. Kalenderfarben/-namen gibt es per Rechtsklick in der Seitenleiste.</summary>
public sealed class SettingsWindow : Window
{
    readonly SyncService sync = App.Sync;
    readonly UiPrefs prefs = App.Prefs;
    readonly StackPanel body = new() { Margin = new Thickness(22, 18, 22, 24) };
    readonly StackPanel nav = new() { Margin = new Thickness(8, 14, 8, 10) };
    string tab;

    public SettingsWindow(string tab)
    {
        this.tab = tab;
        Title = L.T("Einstellungen");
        Width = 720; Height = 620; MinWidth = 560; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/icon.ico"));
        SetResourceReference(BackgroundProperty, "Bg");
        SetResourceReference(FontFamilyProperty, "UiFont");
        FontSize = 14;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Child = nav };
        left.SetResourceReference(Border.BackgroundProperty, "Panel");
        left.SetResourceReference(Border.BorderBrushProperty, "Line");
        grid.Children.Add(left);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };
        Grid.SetColumn(scroll, 1);
        grid.Children.Add(scroll);
        Content = grid;
        Theme.DarkTitleBar(this);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Render();
    }

    public void Show(string t) { tab = t; Render(); }

    void Render()
    {
        nav.Children.Clear();
        var head = new TextBlock { Text = L.T("Einstellungen"), FontWeight = FontWeights.Bold, FontSize = 15, Margin = new Thickness(10, 4, 0, 12) };
        nav.Children.Add(head);
        foreach (var (k, label) in new[] { ("konten", "👤  " + L.T("Konten")), ("kalender", "🎨  " + L.T("Kalender")), ("allgemein", "⚙  " + L.T("Allgemein")) })
        {
            bool on = k == tab;
            var t = new TextBlock { Text = label, FontSize = 14, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal };
            t.SetResourceReference(TextBlock.ForegroundProperty, on ? "Accent" : "Text");
            var b = new Border { Child = t, Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand };
            if (on) b.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            else
            {
                b.Background = Brushes.Transparent;
                b.MouseEnter += (_, _) => b.SetResourceReference(Border.BackgroundProperty, "Line2");
                b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
            }
            b.MouseLeftButtonUp += (_, _) => { tab = k; Render(); };
            nav.Children.Add(b);
        }
        var ver = new TextBlock { Margin = new Thickness(10, 20, 0, 0), FontSize = 11 };
        var link = new Hyperlink(new Run("Tagwerk " + (typeof(App).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0] ?? "2")))
        { NavigateUri = new Uri("https://github.com/ahnernoch/tagwerk/releases") };
        link.RequestNavigate += (_, e) => Open(e.Uri.AbsoluteUri);
        link.SetResourceReference(TextElement.ForegroundProperty, "Muted");
        ver.Inlines.Add(link);
        nav.Children.Add(ver);

        body.Children.Clear();
        if (tab == "allgemein") General(); else if (tab == "kalender") Calendars(); else Accounts();
    }

    // ---------- Bausteine ----------

    static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    void H(string text) => body.Children.Add(new TextBlock { Text = text, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });

    void Sub(string text)
    {
        var t = new TextBlock { Text = text.ToUpper(L.Culture), FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 14, 0, 6) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        body.Children.Add(t);
    }

    static TextBlock Hint(string text, bool error = false)
    {
        var t = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 4, 0) };
        t.SetResourceReference(TextBlock.ForegroundProperty, error ? "Danger" : "Muted");
        return t;
    }

    /// <summary>Gruppe mit Zeilen (wie iPhone-Einstellungen).</summary>
    StackPanel Group()
    {
        var inner = new StackPanel();
        var g = new Border { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Child = inner, Margin = new Thickness(0, 0, 0, 4) };
        g.SetResourceReference(Border.BackgroundProperty, "Panel");
        g.SetResourceReference(Border.BorderBrushProperty, "Line2");
        body.Children.Add(g);
        return inner;
    }

    static void Row(StackPanel group, object label, FrameworkElement? right, bool enabled = true)
    {
        if (group.Children.Count > 0)
        {
            var sep = new Border { Height = 1 };
            sep.SetResourceReference(Border.BackgroundProperty, "Line2");
            group.Children.Add(sep);
        }
        var row = new DockPanel { MinHeight = 44, Margin = new Thickness(14, 4, 14, 4), LastChildFill = true, IsEnabled = enabled, Opacity = enabled ? 1 : 0.5 };
        if (right != null)
        {
            right.VerticalAlignment = VerticalAlignment.Center;
            right.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);
        }
        row.Children.Add(label is FrameworkElement fe ? fe : new TextBlock { Text = (string)label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        group.Children.Add(row);
    }

    CheckBox Switch(bool on, Action<bool> set)
    {
        var c = new CheckBox { IsChecked = on, Style = (Style)FindResource("Switch") };
        c.Click += (_, _) => { set(c.IsChecked == true); Render(); };
        return c;
    }

    static ComboBox Combo<T>(IEnumerable<(T value, string label)> items, T current, Action<T> set, double width = 200)
    {
        var box = new ComboBox { MinWidth = width };
        foreach (var (v, l) in items)
        {
            var it = new ComboBoxItem { Content = l, Tag = v };
            box.Items.Add(it);
            if (Equals(v, current)) box.SelectedItem = it;
        }
        if (box.SelectedItem == null && box.Items.Count > 0) box.SelectedIndex = 0;
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is ComboBoxItem { Tag: T v }) set(v); else if (box.SelectedItem is ComboBoxItem { Tag: null }) set(default!); };
        return box;
    }

    Button Btn(string text, Action act, bool primary = false, bool danger = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
        if (primary) b.Style = (Style)FindResource("Primary");
        if (danger) { b.Style = (Style)FindResource("Ghost"); b.Foreground = new SolidColorBrush(Color.FromRgb(0xe5, 0x48, 0x4d)); }
        b.Click += (_, _) => act();
        return b;
    }

    // ---------- Konten ----------

    /// <summary>Kleines Kontosymbol (iCloud-Verlauf mit ☁, Google blau „G“, Abo grau ⟲).</summary>
    static Border Kind(string kind)
    {
        var b = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        b.Background = kind switch
        {
            "icloud" => new LinearGradientBrush(Color.FromRgb(0x5a, 0xc8, 0xfa), Color.FromRgb(0x3d, 0x5a, 0xfe), 45),
            "google" => new SolidColorBrush(Color.FromRgb(0x1a, 0x73, 0xe8)),
            _ => new SolidColorBrush(Color.FromRgb(0x8a, 0x8f, 0x98)),
        };
        b.Child = new TextBlock
        {
            Text = kind switch { "icloud" => "☁", "google" => "G", _ => "⟲" }, Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        return b;
    }

    FrameworkElement AccLine(string kind, string title, string label, string? error, string? tip = null)
    {
        var line = new DockPanel { ToolTip = tip };
        var k = Kind(kind);
        line.Children.Add(k);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var t = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        t.Inlines.Add(new Run(title) { FontWeight = FontWeights.SemiBold });
        var l = new Run(" · " + label);
        l.SetResourceReference(TextElement.ForegroundProperty, "Muted");
        t.Inlines.Add(l);
        text.Children.Add(t);
        if (error != null) text.Children.Add(Hint(error, true));
        line.Children.Add(text);
        return line;
    }

    Button Link(string text, Action act, bool danger = false)
    {
        var b = new Button { Content = text, Style = (Style)FindResource("Ghost"), Padding = new Thickness(6, 2, 6, 2), FontSize = 13 };
        if (danger) b.Foreground = new SolidColorBrush(Color.FromRgb(0xe5, 0x48, 0x4d));
        else b.SetResourceReference(ForegroundProperty, "Accent");
        b.Click += (_, _) => act();
        return b;
    }

    Button Pill(string text, Action act)
    {
        var b = new Button { Content = text, FontSize = 12, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 4, 4) };
        b.Click += (_, _) => act();
        return b;
    }

    void Accounts()
    {
        H(L.T("Konten"));
        if (sync.Accounts.Count == 0 && sync.Subscriptions.Count == 0) body.Children.Add(Hint(L.T("Noch kein Kalender verbunden.")));
        else
        {
            var g = Group();
            foreach (var a in sync.Accounts)
            {
                var btns = new StackPanel { Orientation = Orientation.Horizontal };
                if (a.IsGoogle && sync.Relogin.Contains(a.Id)) btns.Children.Add(Link(L.T("Neu anmelden"), () => Google()));
                btns.Children.Add(Link(L.T("Entfernen"), () => Remove(a), danger: true));
                Row(g, AccLine(a.Kind, a.IsGoogle ? "Google" : "iCloud", a.Label, sync.Errors.TryGetValue(a.Id, out var err) ? L.Err(err) : null), btns);
            }
            foreach (var x in sync.Subscriptions)
                Row(g, AccLine("sub", L.T("Abo"), x.Name, sync.SubErrors.TryGetValue(x.Id, out var e) ? L.Err(e) : null, x.Url), Link(L.T("Entfernen"), () => RemoveSub(x), danger: true));
        }
        var add = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        add.Children.Add(Pill("＋ iCloud", AddICloud));
        add.Children.Add(Pill("＋ Google", () => Google()));
        add.Children.Add(Pill(L.T("＋ Abo (Link)"), AddSub));
        body.Children.Add(add);
        if (sync.GoogleApp != null)
        {
            var b = Link(L.T("Google-Zugangsschlüssel ändern …"), () => Google(setup: true));
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.FontSize = 12;
            b.Margin = new Thickness(-6, 4, 0, 0);
            body.Children.Add(b);
        }
        body.Children.Add(Hint(L.T("Zugangsdaten werden verschlüsselt nur auf diesem PC gespeichert.")));
    }

    // ---------- Kalender (wie 1.x: anzeigen, umbenennen, Farbe) ----------

    static readonly string[] Palette = ["#e5484d", "#f76b15", "#ffb224", "#30a46c", "#12a594", "#0090ff", "#3d5afe", "#8e4ec6", "#d6409f", "#a18072", "#8b8d98"];

    void CalChanged()
    {
        prefs.Save();
        App.Bg.Redraw();
        App.SettingsChanged();
    }

    void Calendars()
    {
        H(L.T("Kalender"));
        if (sync.Calendars.Count == 0) { body.Children.Add(Hint(L.T("Erst unter „Konten“ einen Kalender verbinden."))); return; }
        foreach (var grp in sync.Calendars.GroupBy(c => c.AccountLabel))
        {
            var acc = sync.Accounts.FirstOrDefault(a => a.Label == grp.Key);
            string head = acc == null ? grp.Key
                : sync.Accounts.Count(a => a.Kind == acc.Kind) > 1 ? $"{(acc.IsGoogle ? "Google" : "iCloud")} · {acc.Label}" : acc.IsGoogle ? "Google" : "iCloud";
            Sub(head);
            var g = Group();
            foreach (var c in grp) Row(g, CalName(c), Swatches(c));
        }
        body.Children.Add(Hint(L.T("Auf den Namen klicken zum Umbenennen. Namen und Farben gelten nur in Tagwerk, am iPhone bleibt alles wie es ist.")));
    }

    FrameworkElement CalName(CalendarInfo c)
    {
        var color = prefs.CalColors.GetValueOrDefault(c.Url, c.Color);
        var name = prefs.CalNames.GetValueOrDefault(c.Url, c.Name);
        var panel = new DockPanel { MinWidth = 160 };
        // runder Punkt in Kalenderfarbe statt Kästchen
        var dot = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, StrokeThickness = 2, Stroke = new SolidColorBrush(Theme.Parse(color)), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = L.T("Anzeigen") };
        dot.Fill = prefs.Hidden.Contains(c.Url) ? Brushes.Transparent : dot.Stroke;
        dot.MouseLeftButtonUp += (_, _) =>
        {
            if (!prefs.Hidden.Remove(c.Url)) prefs.Hidden.Add(c.Url);
            CalChanged();
            Render();
        };
        panel.Children.Add(dot);
        if (prefs.CalNames.ContainsKey(c.Url))
        {
            var reset = Link("↺", () => { prefs.CalNames.Remove(c.Url); CalChanged(); Render(); });
            reset.ToolTip = L.T("Originalname „{0}“", c.Name);
            DockPanel.SetDock(reset, Dock.Right);
            panel.Children.Add(reset);
        }
        var box = new TextBox { Text = name, BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Padding = new Thickness(4, 3, 4, 3), VerticalAlignment = VerticalAlignment.Center, ToolTip = L.T("Umbenennen") };
        void Commit()
        {
            var n = box.Text.Trim();
            if (n.Length == 0 || n == c.Name) { if (!prefs.CalNames.Remove(c.Url)) { box.Text = name; return; } }
            else if (n == name) return;
            else prefs.CalNames[c.Url] = n;
            CalChanged();
        }
        box.GotKeyboardFocus += (_, _) => box.SetResourceReference(Control.BorderBrushProperty, "Accent");
        box.LostKeyboardFocus += (_, _) => { box.BorderBrush = Brushes.Transparent; Commit(); };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); Keyboard.ClearFocus(); e.Handled = true; }
            else if (e.Key == Key.Escape) { box.Text = name; Keyboard.ClearFocus(); e.Handled = true; }
        };
        panel.Children.Add(box);
        return panel;
    }

    FrameworkElement Swatches(CalendarInfo c)
    {
        var current = prefs.CalColors.GetValueOrDefault(c.Url, c.Color);
        var wrap = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var hex in Palette)
        {
            bool on = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase);
            var sw = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 5, 0), Cursor = Cursors.Hand, ToolTip = hex };
            sw.Child = new Border { CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Theme.Parse(hex)), Margin = new Thickness(on ? 3 : 0) };
            if (on) { sw.BorderThickness = new Thickness(2); sw.SetResourceReference(Border.BorderBrushProperty, "Text"); }
            sw.MouseLeftButtonUp += (_, _) => { prefs.CalColors[c.Url] = hex; CalChanged(); Render(); };
            wrap.Children.Add(sw);
        }
        var reset = Link("↺", () => { prefs.CalColors.Remove(c.Url); CalChanged(); Render(); });
        reset.ToolTip = L.T("Originalfarbe");
        reset.Visibility = prefs.CalColors.ContainsKey(c.Url) ? Visibility.Visible : Visibility.Hidden;
        wrap.Children.Add(reset);
        return wrap;
    }

    void AddICloud()
    {
        if (new LoginWindow(sync) { Owner = this }.ShowDialog() != true) return;
        App.SettingsChanged(reload: true);
        Render();
    }

    void AddSub()
    {
        if (new SubWindow(sync) { Owner = this }.ShowDialog() != true) return;
        App.SettingsChanged(reload: true);
        Render();
    }

    void Google(bool setup = false)
    {
        if (new GoogleWindow(sync, setup) { Owner = this }.ShowDialog() != true) return;
        App.SettingsChanged(reload: true);
        Render();
    }

    void Remove(Account a)
    {
        if (MessageBox.Show(this, L.T("Konto {0} von diesem PC entfernen?\nDie Termine bleiben im Konto, sie werden hier nur nicht mehr angezeigt.", a.Label),
                "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        sync.RemoveAccount(a.Id);
        App.SettingsChanged(reload: true);
        Render();
    }

    void RemoveSub(Subscription s)
    {
        if (MessageBox.Show(this, L.T("Abo „{0}“ entfernen?", s.Name), "Tagwerk", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        sync.RemoveSubscription(s.Id);
        prefs.Hidden.Remove(SyncService.SubPrefix + s.Id);
        prefs.Save();
        App.SettingsChanged(reload: true);
        Render();
    }

    // ---------- Allgemein ----------

    void Save(bool reload = false)
    {
        prefs.Save();
        App.SettingsChanged(reload);
    }

    void General()
    {
        H(L.T("Allgemein"));
        var g = Group();
        Row(g, L.T("Sprache"), Combo([("auto", L.T("Automatisch (wie Windows)")), ("de", "Deutsch"), ("en", "English")], prefs.Lang, v =>
        {
            prefs.Lang = v;
            prefs.Save();
            if (MessageBox.Show(this, L.T("Die Sprache gilt nach einem Neustart. Tagwerk jetzt neu starten?"), "Tagwerk",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                App.Restart();
        }));
        Row(g, L.T("Design"), Combo([("system", L.T("wie Windows")), ("light", L.T("Hell")), ("dark", L.T("Dunkel"))], prefs.Theme, v =>
        {
            prefs.Theme = v;
            prefs.Save();
            App.ApplyTheme();
            Theme.DarkTitleBar(this);
        }));

        Sub(L.T("Neue Termine"));
        g = Group();
        var writable = sync.Calendars.Where(c => !c.ReadOnly).ToList();
        if (writable.Count == 0) Row(g, L.T("Kalender"), new TextBlock { Text = L.T("– noch kein Konto –"), Foreground = (Brush)FindResource("Muted") });
        else
            Row(g, L.T("Kalender"), Combo(writable.Select(c => (c.Url, $"{prefs.CalNames.GetValueOrDefault(c.Url, c.Name)} · {c.AccountLabel}")),
                writable.FirstOrDefault(c => c.Url == prefs.DefaultCalendar)?.Url ?? writable[0].Url, v => { prefs.DefaultCalendar = v; Save(); }, 240));
        Row(g, L.T("Erinnerung"), Combo(new (int?, string)[] { (null, L.T("Ohne")) }.Concat(EventPanel.AlarmsTimed.Select(a => ((int?)a.min, a.label))),
            prefs.DefaultAlarm, v => { prefs.DefaultAlarm = v; Save(); }));

        Sub(L.T("Ansicht"));
        g = Group();
        Row(g, L.T("Kalenderwoche in der Monatsansicht"), Switch(prefs.WeekNumbers, v => { prefs.WeekNumbers = v; Save(); }));
        var hours = new StackPanel { Orientation = Orientation.Horizontal };
        hours.Children.Add(Combo(Enumerable.Range(0, 24).Select(h => (h, $"{h}:00")), prefs.WorkStart, v =>
        {
            prefs.WorkStart = v;
            if (prefs.WorkEnd <= v) prefs.WorkEnd = Math.Min(24, v + 1);
            Save();
            Render();
        }, 70));
        hours.Children.Add(new TextBlock { Text = L.T("bis"), Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        hours.Children.Add(Combo(Enumerable.Range(1, 24).Select(h => (h, $"{h}:00")), prefs.WorkEnd, v =>
        {
            prefs.WorkEnd = v;
            if (prefs.WorkStart >= v) prefs.WorkStart = Math.Max(0, v - 1);
            Save();
            Render();
        }, 70));
        Row(g, L.T("Tageszeit hervorheben"), hours);

        Sub("Windows");
        g = Group();
        bool auto = Autostart.Enabled;
        Row(g, L.T("Mit Windows starten"), Switch(auto, App.SetAutostart));
        Row(g, L.T("Minimiert starten (nur Widget)"), Switch(prefs.StartHidden, App.SetStartHidden), auto);
        g = Group();
        Row(g, L.T("Desktop-Widget anzeigen"), Switch(prefs.Widget, App.SetWidget));
        Row(g, L.T("Widget immer im Vordergrund"), Switch(prefs.WidgetOnTop, App.SetWidgetOnTop), prefs.Widget);
        Row(g, L.T("Erinnerung für Termine ohne eigene Erinnerung"), Combo(App.RemindChoices.Select(m => (m, App.RemindLabel(m))), prefs.RemindMin,
            v => { prefs.RemindMin = v; prefs.Save(); }));
        body.Children.Add(Hint(L.T("Schließen (✕) beendet Tagwerk nicht: es läuft unten rechts im Infobereich weiter, damit Erinnerungen und Widget funktionieren. Beenden per Rechtsklick auf das Symbol.")));
    }
}
