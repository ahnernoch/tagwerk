#if SHOTS
// Nur für die Bilder in docs/bilder (Workflow bilder.yml, -p:Shots=true): Tagwerk mit erfundenen Konten und Terminen, ohne Netz.
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tagwerk.Core;

namespace Tagwerk;

static class Shots
{
    const string Me = "alex@example.com";
    static readonly string Out = Path.GetFullPath(Environment.GetEnvironmentVariable("SHOTS_DIR") ?? "bilder");

    sealed class Store : IAccountStore
    {
        public List<Account> Load() => [new("i1", "icloud", Me, "x"), new("g1", "google", Me, "x")];
        public void Save(List<Account> a) { }
        public GoogleApp? LoadGoogleApp() => new("demo", "demo");
    }

    public static SyncService Sync() => new(new Store(), http: new HttpClient(new Demo()));

    /// <summary>Vor dem Laden der Einstellungen: feste Einstellungen schreiben, Fehler ins Protokoll statt in ein Fenster.</summary>
    public static void Prepare()
    {
        Directory.CreateDirectory(Out);
        App.Current.DispatcherUnhandledException += (_, e) => Fail(e.Exception);
        new UiPrefs { Imported = true, Lang = "en", Theme = "light", View = "Week", RemindMin = 0, Widget = true, Width = 1000, Height = 700, Left = 0, Top = 0 }.Save();
    }

    static void Fail(Exception e)
    {
        File.WriteAllText(Path.Combine(Out, "fehler.txt"), e.ToString());
        Environment.Exit(1);
    }

    public static async void Run(MainWindow main, WidgetWindow widget)
    {
        try
        {
            await Task.Delay(6000);
            main.ShotWeek();
            await Snap(main, "woche", 1440, 880);
            main.ShotEvent("Lunch with Lisa");
            await Snap(main, "termin", 1820, 880);
            main.ShotMonth();
            await Snap(main, "monat", 1440, 880);
            await Snap(widget, "widget", 300, 380);
            App.Prefs.Theme = "dark";
            App.ApplyTheme();
            await Snap(main, "monat-dunkel", 1440, 880);
            Environment.Exit(0);
        }
        catch (Exception e) { Fail(e); }
    }

    /// <summary>Fensterinhalt in fester Größe und doppelter Auflösung speichern (unabhängig von der Bildschirmgröße).</summary>
    static async Task Snap(Window w, string name, double width, double height)
    {
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
        await Task.Delay(2500);
        // Inhalt aus dem Fenster nehmen: im Fenster gilt immer dessen Größe
        var c = (FrameworkElement)w.Content;
        w.Content = null;
        var host = new System.Windows.Controls.Border { Child = c, Resources = w.Resources, UseLayoutRounding = true, Width = width, Height = height };
        System.Windows.Documents.TextElement.SetFontFamily(host, w.FontFamily);
        System.Windows.Documents.TextElement.SetFontSize(host, w.FontSize);
        TextOptions.SetTextFormattingMode(host, TextFormattingMode.Ideal);
        for (int i = 0; i < 4; i++)
        {
            host.Measure(new Size(width, height));
            host.Arrange(new Rect(0, 0, width, height));
            host.UpdateLayout();
            await Task.Delay(300); // Ansichten zeichnen nach einer Größenänderung verzögert neu
        }
        var bmp = new RenderTargetBitmap((int)width * 2, (int)height * 2, 192, 192, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen()) dc.DrawRectangle(w.Background, null, new Rect(0, 0, width, height));
        bmp.Render(bg);
        bmp.Render(host);
        host.Child = null;
        w.Content = c;
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(Path.Combine(Out, name + ".png"));
        enc.Save(f);
    }

    /// <summary>Simulierter iCloud-/Google-Server.</summary>
    sealed class Demo : HttpMessageHandler
    {
        static readonly DateTime Monday = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));

        // Tag ab Montag dieser Woche, Beginn, Ende, Titel, Zusatzzeilen
        static readonly Dictionary<string, (int day, string from, string to, string title, string extra)[]> Events = new()
        {
            ["personal"] =
            [
                (1, "1230", "1330", "Lunch with Lisa", $"LOCATION:Café Central\nORGANIZER:mailto:{Me}\nATTENDEE;PARTSTAT=ACCEPTED;ROLE=CHAIR:mailto:{Me}\nATTENDEE;CN=Lisa Berg;PARTSTAT=ACCEPTED:mailto:lisa@example.com\nBEGIN:VALARM\nACTION:DISPLAY\nTRIGGER:-PT30M\nEND:VALARM"),
                (1, "1800", "1930", "Gym", ""), (3, "1200", "1300", "Dentist", "LOCATION:Main Street 12"), (5, "1100", "1230", "Walk by the lake", ""),
                (-12, "1900", "2100", "Concert", ""), (-6, "1700", "1800", "Haircut", ""), (9, "1900", "2200", "Birthday party", ""), (15, "1800", "1930", "Gym", ""), (-20, "1800", "1930", "Gym", ""), (-13, "1800", "1930", "Gym", ""),
            ],
            ["family"] =
            [
                (2, "1600", "1730", "Swimming lesson", ""), (6, "1500", "1730", "Coffee with grandparents", "LOCATION:Home"), (4, "1930", "2200", "Movie night", ""),
                (-10, "1000", "1200", "Zoo", ""), (-17, "1530", "1700", "Playdate", ""), (12, "1000", "1130", "Parents' evening", ""),
            ],
            ["work"] =
            [
                (0, "0900", "1000", "Team meeting", ""), (0, "1400", "1530", "Project review", ""), (2, "0930", "1100", "Workshop", "LOCATION:Room 2"), (3, "1500", "1600", "Call with design", ""), (4, "1000", "1100", "Planning", ""),
                (-7, "0900", "1000", "Team meeting", ""), (-14, "0900", "1000", "Team meeting", ""), (-21, "0900", "1000", "Team meeting", ""), (-28, "0900", "1000", "Team meeting", ""), (7, "0900", "1000", "Team meeting", ""), (-18, "1300", "1400", "Interview", ""), (-5, "1100", "1200", "Budget", ""),
            ],
        };

        static HttpResponseMessage Xml(string inner) => new((HttpStatusCode)207)
        { Content = new StringContent("<multistatus xmlns=\"DAV:\" xmlns:C=\"urn:ietf:params:xml:ns:caldav\" xmlns:R=\"urn:ietf:params:xml:ns:carddav\" xmlns:A=\"http://apple.com/ns/ical/\">" + inner + "</multistatus>", Encoding.UTF8, "application/xml") };

        static string Res(string href, string prop) => $"<response><href>{href}</href><propstat><prop>{prop}</prop><status>HTTP/1.1 200 OK</status></propstat></response>";
        static string Cal(string href, string name, string color) => Res(href, $"<resourcetype><collection/><C:calendar/></resourcetype><displayname>{name}</displayname><A:calendar-color>{color}</A:calendar-color>");

        static string Objects(string cal)
        {
            var sb = new StringBuilder();
            int n = 0;
            void Add(string lines) => sb.Append(Res($"/{cal}/{++n}.ics", "<getetag>\"1\"</getetag><C:calendar-data>"
                + WebUtility.HtmlEncode($"BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:demo\nBEGIN:VEVENT\nUID:{cal}{n}\n{lines}\nEND:VEVENT\nEND:VCALENDAR\n") + "</C:calendar-data>"));
            foreach (var (day, from, to, title, extra) in Events[cal])
            {
                var d = Monday.AddDays(day).ToString("yyyyMMdd");
                Add($"DTSTART:{d}T{from}00\nDTEND:{d}T{to}00\nSUMMARY:{title}" + (extra == "" ? "" : "\n" + extra));
            }
            if (cal == "family")
                Add($"DTSTART;VALUE=DATE:{Monday.AddDays(-11):yyyyMMdd}\nDTEND;VALUE=DATE:{Monday.AddDays(-4):yyyyMMdd}\nSUMMARY:Vacation");
            return sb.ToString();
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct) => Task.FromResult(Answer(req));

        static HttpResponseMessage Answer(HttpRequestMessage req)
        {
            var u = req.RequestUri!;
            var p = u.AbsolutePath;
            if (u.Host == "oauth2.googleapis.com") return new(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"t\",\"expires_in\":3600}") };
            if (req.Method.Method == "REPORT")
                return p == "/cards/" ? Xml(Res("/cards/1.vcf", "<R:address-data>" + WebUtility.HtmlEncode($"BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Toni Fonseca\r\nBDAY:1990-{Monday.AddDays(3):MM-dd}\r\nEND:VCARD\r\n") + "</R:address-data>"))
                    : Xml(Objects(p.Trim('/')));
            return p switch
            {
                "/principal/" => Xml(Res(p, "<C:calendar-home-set><href>/home/</href></C:calendar-home-set><R:addressbook-home-set><href>/books/</href></R:addressbook-home-set>")),
                "/books/" => Xml(Res("/cards/", "<resourcetype><collection/><R:addressbook/></resourcetype>")),
                "/home/" when u.Host.Contains("google") => Xml(Cal("/work/", "Work", "#3b82f6")),
                "/home/" => Xml(Cal("/personal/", "Personal", "#ff9500") + Cal("/family/", "Family", "#af52de")),
                _ => Xml(Res(p, "<current-user-principal><href>/principal/</href></current-user-principal>")),
            };
        }
    }
}

public partial class MainWindow
{
    internal void ShotWeek() => SetView(ViewKind.Week);
    internal void ShotEvent(string title) => OpenEvent(cache.Values.SelectMany(x => x).First(e => e.Title == title));
    internal void ShotMonth() { ClosePanel(); SetView(ViewKind.Month); }
}
#endif
