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
    readonly StackPanel body = new() { Margin = new Thickness(24, 18, 24, 24) };
    readonly StackPanel nav = new() { Margin = new Thickness(10, 14, 10, 10) };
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
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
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
        var head = new TextBlock { Text = L.T("Einstellungen"), FontWeight = FontWeights.Bold, FontSize = 16, Margin = new Thickness(8, 0, 0, 12) };
        nav.Children.Add(head);
        foreach (var (k, label) in new[] { ("konten", "👤  " + L.T("Konten")), ("allgemein", "⚙  " + L.T("Allgemein")) })
        {
            var b = new Button { Content = label, Style = (Style)FindResource("Ghost"), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 1, 0, 1) };
            if (k == tab) { b.SetResourceReference(BackgroundProperty, "AccentSoft"); b.FontWeight = FontWeights.SemiBold; }
            b.Click += (_, _) => { tab = k; Render(); };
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
        if (tab == "allgemein") General(); else Accounts();
    }

    // ---------- Bausteine ----------

    static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    void H(string text) => body.Children.Add(new TextBlock { Text = text, FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });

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

    void Accounts()
    {
        H(L.T("Konten"));
        if (sync.Accounts.Count == 0 && sync.Subscriptions.Count == 0) body.Children.Add(Hint(L.T("Noch kein Kalender verbunden.")));
        if (sync.Accounts.Count > 0 || sync.Subscriptions.Count > 0)
        {
            var g = Group();
            foreach (var a in sync.Accounts)
            {
                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var line = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
                line.Inlines.Add(new Run(a.IsGoogle ? "Google" : "iCloud") { FontWeight = FontWeights.SemiBold });
                var mail = new Run(" · " + a.Label);
                mail.SetResourceReference(TextElement.ForegroundProperty, "Muted");
                line.Inlines.Add(mail);
                info.Children.Add(line);
                if (sync.Errors.TryGetValue(a.Id, out var err)) info.Children.Add(Hint(L.Err(err), true));
                var btns = new StackPanel { Orientation = Orientation.Horizontal };
                if (a.IsGoogle) btns.Children.Add(Btn(L.T("Neu anmelden"), () => Google(), primary: sync.Relogin.Contains(a.Id)));
                btns.Children.Add(Btn(L.T("Entfernen"), () => Remove(a), danger: true));
                Row(g, info, btns);
            }
            foreach (var s in sync.Subscriptions)
            {
                var line = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = s.Url };
                line.Inlines.Add(new Run(L.T("Abo")) { FontWeight = FontWeights.SemiBold });
                var n = new Run(" · " + s.Name);
                n.SetResourceReference(TextElement.ForegroundProperty, "Muted");
                line.Inlines.Add(n);
                Row(g, line, Btn(L.T("Entfernen"), () => RemoveSub(s), danger: true));
            }
        }
        var add = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        add.Children.Add(Btn("＋ iCloud", AddICloud));
        add.Children.Add(Btn("＋ Google", () => Google()));
        add.Children.Add(Btn(L.T("＋ Abo (Link)"), AddSub));
        body.Children.Add(add);
        if (sync.GoogleApp != null)
        {
            var b = Btn(L.T("Google-Zugangsschlüssel ändern …"), () => Google(setup: true));
            b.Style = (Style)FindResource("Ghost");
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.FontSize = 12;
            b.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(b);
        }
        body.Children.Add(Hint(L.T("Zugangsdaten werden verschlüsselt nur auf diesem PC gespeichert. Farben und Namen der Kalender änderst du per Rechtsklick in der Seitenleiste.")));

        if (Migration.Available)
        {
            Sub(L.T("Tagwerk 1.x"));
            var g = Group();
            Row(g, new TextBlock { Text = L.T("Abos, Kalenderfarben und -namen, gemerkte Gäste und Einstellungen aus der bisherigen Version übernehmen. Konten bitte neu anmelden."), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center },
                Btn(L.T("Übernehmen"), () =>
                {
                    var done = Migration.Run(prefs, sync, fresh: true);
                    App.ApplyTheme();
                    App.SettingsChanged(reload: true);
                    MessageBox.Show(this, done.Count == 0 ? L.T("Nichts Neues gefunden.") : L.T("Übernommen:") + "\n• " + string.Join("\n• ", done) +
                        (prefs.Lang != "auto" ? "\n\n" + L.T("Die Sprache gilt nach einem Neustart.") : ""), "Tagwerk");
                    Render();
                }));
        }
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
