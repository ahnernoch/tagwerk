using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Tagwerk.Core;

namespace Tagwerk;

/// <summary>
/// Google verbinden: einmal den eigenen „Schlüssel“ (OAuth-Client) eintragen, dann im Browser anmelden.
/// Auch für „Neu anmelden“, wenn Google die Anmeldung beendet hat.
/// </summary>
public sealed class GoogleWindow : Window
{
    readonly SyncService sync;
    readonly StackPanel body = new() { Margin = new Thickness(22) };
    CancellationTokenSource? cts;
    bool setup;

    public GoogleWindow(SyncService sync, bool setup = false)
    {
        this.sync = sync;
        this.setup = setup || sync.GoogleApp == null;
        Title = L.T("Google verbinden");
        Width = 520; SizeToContent = SizeToContent.Height; MaxHeight = 760; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/icon.ico"));
        SetResourceReference(BackgroundProperty, "Panel");
        SetResourceReference(FontFamilyProperty, "UiFont");
        FontSize = 14;
        UseLayoutRounding = true;
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };
        Theme.DarkTitleBar(this);
        Closed += (_, _) => cts?.Cancel();
        Render();
    }

    static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    TextBlock Text(string s, double size = 13, bool muted = false, bool bold = false)
    {
        var t = new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        if (muted) t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        return t;
    }

    static Hyperlink Link(string text, string url)
    {
        var h = new Hyperlink(new Run(text)) { NavigateUri = new Uri(url) };
        h.RequestNavigate += (_, e) => Open(e.Uri.AbsoluteUri);
        return h;
    }

    TextBlock Error()
    {
        var t = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        return t;
    }

    void Render()
    {
        body.Children.Clear();
        body.Children.Add(Text(L.T("Google-Kalender verbinden"), 17, bold: true));
        if (setup) Setup(); else SignIn();
    }

    // ---------- Schritt 1: eigener Schlüssel ----------

    void Setup()
    {
        body.Children.Add(Text(L.T("Google lässt Kalender-Zugriff nur über einen eigenen „Schlüssel“ zu. Große Apps bringen ihren mit (von Google geprüft) – für Tagwerk legst du ihn einmal selbst an (kostenlos, ca. 5 Minuten). Danach reicht immer „Mit Google anmelden“."), muted: true));

        var steps = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
        void Step(int n, params Inline[] parts)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6), FontSize = 13 };
            t.Inlines.Add(new Run($"{n}.  ") { FontWeight = FontWeights.SemiBold });
            foreach (var p in parts) t.Inlines.Add(p);
            steps.Children.Add(t);
        }
        Run R(string s, bool bold = false) => new(s) { FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        Run Code(string s)
        {
            var r = new Run(s) { FontFamily = new FontFamily("Consolas") };
            r.SetResourceReference(TextElement.ForegroundProperty, "Accent");
            return r;
        }
        Step(1, Link(L.T("Projekt anlegen"), "https://console.cloud.google.com/projectcreate"), R(L.T(" (Name z. B. „Tagwerk“)")));
        Step(2, Link(L.T("CalDAV API aktivieren"), "https://console.cloud.google.com/apis/library/caldav.googleapis.com"));
        Step(3, Link(L.T("Branding"), "https://console.cloud.google.com/auth/branding"), R(L.T(": App-Name, Nutzersupport-E-Mail, dann") + "\n"),
            R(L.T("Startseite: ")), Code("https://ahnernoch.github.io/tagwerk/"), R("\n" + L.T("Datenschutzerklärung: ")), Code("https://ahnernoch.github.io/tagwerk/datenschutz.html"),
            R("\n" + L.T("Autorisierte Domain: ")), Code("ahnernoch.github.io"), R("\n" + L.T("ganz unten ")), R(L.T("Kontaktdaten des Entwicklers"), true), R(" → "), R(L.T("Speichern"), true));
        Step(4, Link(L.T("Zielgruppe"), "https://console.cloud.google.com/auth/audience"), R(" → "), R(L.T("App veröffentlichen"), true), R(L.T(" → Bestätigen") + "\n"),
            R(L.T("Sonst meldet Google im Testmodus alle 7 Tage ab. Eine Prüfung durch Google ist nicht nötig.")));
        Step(5, Link(L.T("Client erstellen"), "https://console.cloud.google.com/auth/clients/create"), R(L.T(": Typ ")), R(L.T("Desktop-App"), true), R(" → "), R(L.T("JSON herunterladen"), true));
        Step(6, R(L.T("Die Datei hier auswählen:")));
        body.Children.Add(steps);

        var err = Error();
        var pick = new Button { Content = L.T("client_secret_….json auswählen"), Style = (Style)FindResource("Primary"), Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left };
        pick.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Google-Client-Datei") + " (*.json)|*.json", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads" };
            if (dlg.ShowDialog(this) != true) return;
            try { Saved(GoogleAuth.ParseClientJson(File.ReadAllText(dlg.FileName))); }
            catch (Exception ex) { err.Text = L.Err(ex.Message); err.Visibility = Visibility.Visible; }
        };
        body.Children.Add(pick);

        var manual = new Expander { Header = L.T("oder Client-ID und Schlüssel von Hand eingeben"), Margin = new Thickness(0, 12, 0, 0), FontSize = 12 };
        manual.SetResourceReference(ForegroundProperty, "Muted");
        var mp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var id = new TextBox { Tag = L.T("Client-ID (…apps.googleusercontent.com)"), Margin = new Thickness(0, 0, 0, 6), Text = sync.GoogleApp?.ClientId ?? "" };
        var secret = new PasswordBox { Margin = new Thickness(0, 0, 0, 6) };
        mp.Children.Add(id);
        mp.Children.Add(Text(L.T("Clientschlüssel"), 12, muted: true));
        mp.Children.Add(secret);
        var save = new Button { Content = L.T("Speichern"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 4, 12, 4) };
        save.Click += (_, _) =>
        {
            try { Saved(GoogleAuth.Check(id.Text, secret.Password)); }
            catch (Exception ex) { err.Text = L.Err(ex.Message); err.Visibility = Visibility.Visible; }
        };
        mp.Children.Add(save);
        manual.Content = mp;
        body.Children.Add(manual);
        body.Children.Add(err);
        body.Children.Add(Text(L.T("Bei der Anmeldung warnt Google „App nicht überprüft“ – das ist deine eigene App: Erweitert → Weiter zu Tagwerk."), 12, muted: true));
        body.Children[^1].SetValue(MarginProperty, new Thickness(0, 12, 0, 0));
        body.Children.Add(Buttons(null));
    }

    void Saved(GoogleApp app)
    {
        sync.GoogleApp = app;
        setup = false;
        Render();
    }

    // ---------- Schritt 2: anmelden ----------

    void SignIn()
    {
        body.Children.Add(Text(L.T("Der Browser öffnet sich – dort anmelden und Zugriff auf den Kalender erlauben."), muted: true));
        var err = Error();
        var go = new Button { Content = L.T("Mit Google anmelden"), Style = (Style)FindResource("Primary"), Padding = new Thickness(16, 7, 16, 7), HorizontalAlignment = HorizontalAlignment.Left };
        var cancel = new Button { Content = L.T("Abbrechen"), Padding = new Thickness(14, 6, 14, 6), IsCancel = true };
        go.Click += async (_, _) =>
        {
            err.Visibility = Visibility.Collapsed;
            go.IsEnabled = false;
            go.Content = L.T("Im Browser anmelden …");
            cts = new CancellationTokenSource();
            try
            {
                await sync.AddGoogleAsync(Open, cts.Token);
                DialogResult = true;
            }
            catch (OperationCanceledException) { /* Fenster zu */ }
            catch (Exception ex)
            {
                err.Text = L.Err(ex is DavException ? ex.Message : "Google-Anmeldung fehlgeschlagen: " + ex.Message);
                err.Visibility = Visibility.Visible;
            }
            finally
            {
                if (IsLoaded) { go.IsEnabled = true; go.Content = L.T("Mit Google anmelden"); }
            }
        };
        body.Children.Add(go);
        body.Children.Add(err);
        var change = new Button { Content = L.T("Google-Zugangsschlüssel ändern …"), Style = (Style)FindResource("Ghost"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        change.Click += (_, _) => { cts?.Cancel(); setup = true; Render(); };
        body.Children.Add(change);
        body.Children.Add(Buttons(cancel));
    }

    FrameworkElement Buttons(Button? cancel)
    {
        cancel ??= new Button { Content = L.T("Abbrechen"), Padding = new Thickness(14, 6, 14, 6), IsCancel = true };
        return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Children = { cancel } };
    }
}
