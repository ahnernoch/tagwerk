using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Tagwerk.Core;

namespace Tagwerk;

public partial class SubWindow : Window
{
    static readonly string[] Palette = ["#1aa3b8", "#30a46c", "#f5a524", "#e5484d", "#d6409f", "#8e4ec6", "#3d5afe", "#7d828c"];
    readonly SyncService sync;
    string color = Palette[0];

    public SubWindow(SyncService sync)
    {
        InitializeComponent();
        this.sync = sync;
        Theme.DarkTitleBar(this);
        ShowColors();
        Loaded += (_, _) =>
        {
            // Link aus der Zwischenablage vorschlagen
            try
            {
                var t = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
                if (System.Text.RegularExpressions.Regex.IsMatch(t, "^(webcals?|https?)://\\S+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) &&
                    (t.StartsWith("webcal", StringComparison.OrdinalIgnoreCase) || t.Contains(".ics", StringComparison.OrdinalIgnoreCase)))
                    Url.Text = t;
            }
            catch { /* Zwischenablage belegt */ }
            Url.Focus();
            Url.SelectAll();
        };
    }

    void ShowColors()
    {
        Colors.Children.Clear();
        foreach (var c in Palette)
        {
            var brush = new SolidColorBrush(Theme.Parse(c));
            var dot = new Ellipse { Width = 22, Height = 22, Fill = brush, Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, StrokeThickness = 3 };
            if (c == color) dot.SetResourceReference(Shape.StrokeProperty, "Text");
            dot.MouseLeftButtonUp += (_, _) => { color = c; ShowColors(); };
            Colors.Children.Add(dot);
        }
    }

    async void OnOk(object sender, RoutedEventArgs e)
    {
        Error.Visibility = Visibility.Collapsed;
        Ok.IsEnabled = false;
        Ok.Content = L.T("Prüfe …");
        try
        {
            await sync.AddSubscriptionAsync(Url.Text, SubName.Text, color);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Error.Text = L.Err(ex is DavException ? ex.Message : "Abo nicht erreichbar: " + ex.Message);
            Error.Visibility = Visibility.Visible;
        }
        finally
        {
            Ok.IsEnabled = true;
            Ok.Content = L.T("Abonnieren");
        }
    }
}
